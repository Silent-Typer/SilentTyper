"""Wrap an osx-arm64 publish on a non-Mac build host. Requires Pillow."""
from io import BytesIO
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
from PIL import Image
import plistlib
import sys

root = Path(__file__).resolve().parents[2]
publish = Path(sys.argv[1])
assets = root / "src/Shared-UI/Assets"
plist = Path(__file__).with_name("Info.plist").read_bytes()
version = plistlib.loads(plist)["CFBundleVersion"]
assert (publish / "SilentTyper").read_bytes()[:8].hex() == "cffaedfe0c000001"
icon = BytesIO()
Image.open(assets / "SilentTyper.png").save(icon, format="ICNS")
output = publish.parent / f"SilentTyper-Glacier-Mac-arm64-{version}.zip"
with ZipFile(output, "w") as archive:
    def put(name, data, executable=False):
        info = ZipInfo(name)
        info.create_system = 3
        info.external_attr = (0o100755 if executable else 0o100644) << 16
        archive.writestr(info, data, compress_type=ZIP_DEFLATED)

    base = "SilentTyper.app/Contents/"
    put(base + "Info.plist", plist)
    put(base + "Resources/SilentTyper.icns", icon.getvalue())
    put(base + "Resources/Geist-OFL.txt", (assets / "Geist/Geist-OFL.txt").read_bytes())
    for path in sorted(publish.rglob("*")):
        if path.is_file():
            put(base + "MacOS/" + path.relative_to(publish).as_posix(), path.read_bytes(),
                path.name == "SilentTyper" or path.suffix == ".dylib")
    put("HOW-TO-USE.txt", (root / "docs/HOW-TO-USE.txt").read_bytes())
    put("Sign locally.command", b"""#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
codesign --force --deep --sign - SilentTyper.app
codesign --verify --deep SilentTyper.app
echo "Signed locally. Drag SilentTyper.app to Applications and grant Accessibility when prompted."
""", True)
    put("README.txt", b"""SilentTyper for Apple Silicon, macOS 14 or later
This cross-build needs local signing and is not notarized.
After extracting, run bash "Sign locally.command" in this directory on a Mac.
If you prefer to build from source, use Build-Mac.command in the Mac source ZIP.
""")
print(output)
