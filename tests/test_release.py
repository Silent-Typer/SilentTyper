"""Exercise the draft and public download checks without network access."""
from contextlib import redirect_stdout
from hashlib import sha256
from io import BytesIO, StringIO
import json
import subprocess
import sys
from pathlib import Path
import plistlib
import tarfile
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from tools import release


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        root = patch.object(release, "ROOT", self.root)
        root.start()
        self.addCleanup(root.stop)
        (self.root / "VERSION").write_text("4.1.0\n")
        (self.root / "CHANGELOG.md").write_text("## 4.1.0\nNew build\n## Older\nOld build")
        self.readme = self.root / "README.md"
        self.original = "Intro\n<!-- downloads -->old<!-- /downloads -->\nEnd"
        self.readme.write_text(self.original)
        self.source = self.root / "packages"
        self.staged = self.root / "staged"
        for platform in release.NAMES:
            self.package(platform)

    def package(self, platform, version="4.1.0", mismatch=False, identifier="com.silenttyper.app.dev"):
        folder = self.source / platform
        folder.mkdir(parents=True, exist_ok=True)
        stem = folder / f"SilentTyper-4.1.0-{platform}"
        if platform == "osx-arm64":
            prefix = "SilentTyper.app/"
            files = {"Contents/MacOS/SilentTyper": b"app",
                     "Contents/Info.plist": plistlib.dumps({
                         "CFBundleShortVersionString": version, "CFBundleVersion": version,
                         "CFBundleExecutable": "SilentTyper", "CFBundleIdentifier": identifier})}
        else:
            prefix = "SilentTyper/"
            files = {"SilentTyper.exe": b"app", "SilentTyper.version": (version + "\r\n").encode()}
        with ZipFile(str(stem) + ".zip", "w") as archive, tarfile.open(
                str(stem) + ".tar.gz", "w:gz", format=tarfile.USTAR_FORMAT) as update:
            for name, data in files.items():
                archive.writestr(prefix + name, data)
                item = tarfile.TarInfo(name)
                item.size = len(data)
                update.addfile(item, BytesIO(b"x" * len(data) if mismatch else data))

    def prepare(self):
        with redirect_stdout(StringIO()) as notes:
            release.prepare(self.source, self.staged)
        self.assertEqual(notes.getvalue().strip(), "New build")
        self.assertEqual(len(list(self.staged.iterdir())), 5)

    def test_reject_unrelated_bundle(self):
        self.package("osx-arm64", identifier="org.example.other")
        with self.assertRaises(ValueError):
            self.prepare()

    def test_stale_version_in_both_formats(self):
        for platform in release.NAMES:
            with self.subTest(platform=platform):
                self.package(platform, version="4.0.0")
                with self.assertRaisesRegex(ValueError, "version"):
                    self.prepare()
                self.assertFalse(self.staged.exists())
                self.package(platform)

    def test_mismatched_update(self):
        self.package("win-x64", mismatch=True)
        with self.assertRaisesRegex(ValueError, "Payload mismatch"):
            self.prepare()

    def verify(self, duplicate=False):
        self.prepare()
        assets = {path.name: path.read_bytes() for path in self.staged.iterdir()}
        if duplicate:
            assets["SHA256SUMS"] += assets["SHA256SUMS"].splitlines(keepends=True)[0]
        metadata = {"tag_name": "v4.1.0", "draft": False, "prerelease": False,
                    "assets": [{"name": name, "digest": "sha256:" + sha256(data).hexdigest()}
                               for name, data in assets.items()]}

        def respond(request, timeout):
            if isinstance(request, release.Request):
                return BytesIO(json.dumps(metadata).encode())
            self.assertTrue(request.startswith(release.BASE))
            return BytesIO(assets[request[len(release.BASE):]])

        with patch.object(release, "urlopen", respond), redirect_stdout(StringIO()):
            release.verify(activate=True)

    def test_duplicate_checksum_keeps_archive_links(self):
        with self.assertRaises(ValueError):
            self.verify(duplicate=True)
        self.assertEqual(self.readme.read_text(), self.original)

    def test_activate_verified_links(self):
        self.verify()
        result = self.readme.read_text()
        for name in release.NAMES.values():
            self.assertIn(release.BASE + name, result)
        self.assertTrue(result.startswith("Intro\n") and result.endswith("\nEnd"))


@unittest.skipUnless(sys.platform.startswith("linux"), "Uses Linux stand-ins for Launch Services and plutil")
class MacSwapTests(unittest.TestCase):
    def test_swap_and_recovery_in_disposable_folders(self):
        source = (Path(__file__).resolve().parents[1] / "src/Shared-UI/Services/UpdateInstaller.cs").read_text()
        script = source.split('info.ArgumentList.Add("""', 1)[1].split('""");', 1)[0]
        self.assertIn('/usr/bin/open -n', script)
        script = script.replace('/usr/bin/plutil', 'echo_version').replace('/usr/bin/open', 'open_app')
        script = """
            echo_version() { cat "$6"; }
            open_app() { test -f "$2/launchable"; }
        """ + script
        for case in ("success", "missing", "failed_launch", "newer_installed"):
            with self.subTest(case=case), tempfile.TemporaryDirectory() as root:
                current = Path(root) / "Test Applications" / "SilentTyper.app"
                (current / "Contents").mkdir(parents=True)
                version = "4.0.0" if case == "newer_installed" else "1.0.0"
                (current / "Contents/Info.plist").write_text(version)
                (current / "launchable").touch()
                stage = Path(root) / ".stage"
                stage.mkdir()
                candidate = stage / "SilentTyper.app"
                if case != "missing":
                    candidate.mkdir()
                    (candidate / "new").touch()
                    if case != "failed_launch":
                        (candidate / "launchable").touch()
                result = subprocess.run(["/bin/sh", "-c", script, "update", "99999999", current, "1.0.0"],
                                        cwd=stage, timeout=5)
                self.assertEqual(result.returncode, 0 if case == "success" else 1)
                previous = stage / "Previous" if case == "success" else current
                self.assertEqual((previous / "Contents/Info.plist").read_text(), version)
                self.assertEqual((current / "new").exists(), case == "success")
                self.assertEqual((stage / "Failed/new").exists(), case == "failed_launch")
                self.assertFalse((stage / "Previous.app").exists())
