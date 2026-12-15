"""Prepare local release assets or validate public links. Never publish."""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import plistlib
import shutil
import tarfile
from urllib.request import Request, urlopen
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
REPO = "Silent-Typer/SilentTyper"
BASE = f"https://github.com/{REPO}/releases/latest/download/"
NAMES = {"osx-arm64": "SilentTyper-macOS-arm64.zip", "win-x64": "SilentTyper-Windows-x64.zip"}


def digest(stream):
    h = sha256()
    for block in iter(lambda: stream.read(1024 * 1024), b""):
        h.update(block)
    return h.hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def check_pair(archive, update, platform, version):
    prefix = "SilentTyper.app/" if platform == "osx-arm64" else "SilentTyper/"
    expected = "Contents/MacOS/SilentTyper" if platform == "osx-arm64" else "SilentTyper.exe"
    require(0 < update.stat().st_size <= 160 * 1024**2, "Invalid update size")
    files = {}
    with ZipFile(archive) as z:
        for item in z.infolist():
            if item.is_dir():
                continue
            require(item.filename.startswith(prefix), f"Unexpected ZIP layout in {archive}")
            name = item.filename[len(prefix):]
            require(name not in files and not name.endswith((".pdb", ".DS_Store")), name)
            with z.open(item) as data:
                files[name] = digest(data)
        mac = platform == "osx-arm64"
        marker = "Contents/Info.plist" if mac else "SilentTyper.version"
        require(marker in files, f"Missing version metadata for {platform}")
        data = z.read(prefix + marker)
        if mac:
            info = plistlib.loads(data)
            require(info.get("CFBundleIdentifier") in ("com.silenttyper.app", "com.silenttyper.app.dev"),
                    "Unexpected bundle identifier")
            require(info.get("CFBundleExecutable") == "SilentTyper", "Unexpected executable")
            require(info.get("CFBundleVersion") == version, "Unexpected bundle version")
            actual = info.get("CFBundleShortVersionString")
        else:
            actual = data.decode("ascii").strip()
        require(actual == version, f"Packaged version differs from VERSION for {platform}")
    require(expected in files, f"No executable for {platform}")
    with tarfile.open(update, "r:gz") as tar:
        for item in tar:
            require(item.isfile() and item.name in files, f"Unexpected update member {item.name}")
            with tar.extractfile(item) as data:
                require(digest(data) == files.pop(item.name), f"Payload mismatch for {item.name}")
    require(not files, f"Update omitted files for {platform}")


def prepare(source, destination):
    version = (ROOT / "VERSION").read_text().strip()
    notes = (ROOT / "CHANGELOG.md").read_text().split(f"## {version}\n", 1)[1].split("\n## ", 1)[0].strip()
    require(notes, "Missing release notes")
    assets = {}
    for platform, stable in NAMES.items():
        stem = f"SilentTyper-{version}-{platform}"
        archive, = source.rglob(stem + ".zip")
        update, = source.rglob(stem + ".tar.gz")
        check_pair(archive, update, platform, version)
        assets[stable] = archive
        assets[update.name] = update
    require(not destination.exists(), "Use an empty, new output path")
    destination.mkdir(parents=True)
    lines = []
    for name, path in sorted(assets.items()):
        with path.open("rb") as data:
            lines.append(f"{digest(data)}  {name}\n")
        shutil.copyfile(path, destination / name)
    (destination / "SHA256SUMS").write_text("".join(lines), encoding="utf-8")
    print(notes)


def verify(activate):
    with urlopen(Request(f"https://api.github.com/repos/{REPO}/releases/latest",
                         headers={"User-Agent": "SilentTyper-release-check"}), timeout=30) as response:
        release = json.load(response)
    require(not release["draft"] and not release["prerelease"], "Expected a stable public release")
    tag = release["tag_name"]
    require(tag == "v" + (ROOT / "VERSION").read_text().strip(), "Latest release differs from VERSION")
    assets = {item["name"]: item for item in release["assets"]}
    with urlopen(BASE + "SHA256SUMS", timeout=30) as response:
        sums = response.read(4096)
    require("sha256:" + sha256(sums).hexdigest() == assets["SHA256SUMS"]["digest"], "Checksum file mismatch")
    expected = {}
    for line in sums.decode().splitlines():
        value, name = line.split()
        require(name not in expected, f"Duplicate checksum for {name}")
        expected[name] = value
    names = set(NAMES.values()) | {f"SilentTyper-{tag[1:]}-{p}.tar.gz" for p in NAMES}
    require(set(expected) == names, "Incomplete release")
    for name in sorted(names):
        with urlopen(BASE + name, timeout=120) as response:
            actual = digest(response)
        require(actual == expected[name] and assets[name]["digest"] == "sha256:" + actual, name)
        print(f"Verified {name}")
    if activate:
        readme = ROOT / "README.md"
        text = readme.read_text()
        start, end = "<!-- downloads -->", "<!-- /downloads -->"
        before, rest = text.split(start, 1)
        after = rest.split(end, 1)[1]
        links = [f"[![Download for {label}](docs/{icon}.svg)]({BASE}{NAMES[platform]})"
                 for platform, label, icon in (("osx-arm64", "macOS", "mac"), ("win-x64", "Windows", "windows"))]
        block = "\n\n" + "  ".join(links) + "\n\n[Latest stable release](https://github.com/" + REPO + "/releases/latest) · [SHA-256 checksums](" + BASE + "SHA256SUMS)\n\n"
        readme.write_text(before + start + block + end + after)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    pair = commands.add_parser("check")
    pair.add_argument("platform", choices=NAMES)
    package = commands.add_parser("prepare")
    package.add_argument("source", type=Path)
    package.add_argument("destination", type=Path)
    public = commands.add_parser("verify")
    public.add_argument("--activate", action="store_true", help="Switch the local README to verified stable links")
    args = parser.parse_args()
    if args.command == "check":
        version = (ROOT / "VERSION").read_text().strip()
        base = ROOT / "artifacts" / version / "Downloads"
        stem = f"SilentTyper-{version}-{args.platform}"
        check_pair(base / (stem + ".zip"), base / (stem + ".tar.gz"), args.platform, version)
    elif args.command == "prepare":
        prepare(args.source, args.destination)
    else:
        verify(args.activate)
