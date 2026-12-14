"""Create a bounded, flat list of regular files for the in-app updater."""
from pathlib import Path
import sys
import tarfile

root = Path(__file__).resolve().parents[1]
version = (root / "VERSION").read_text().strip()
folder = Path(sys.argv[1])
platform = sys.argv[2]
entry = {"osx-arm64": "Contents/MacOS/SilentTyper", "win-x64": "SilentTyper.exe"}[platform]
if not (folder / entry).is_file():
    raise ValueError("Missing executable")
dest = root / "artifacts" / version / "Downloads"
dest.mkdir(parents=True, exist_ok=True)
out = dest / f"SilentTyper-{version}-{platform}.tar.gz"
with tarfile.open(out, "x:gz", format=tarfile.USTAR_FORMAT) as tar:
    for path in sorted(folder.rglob("*")):
        if path.is_symlink():
            raise ValueError("Unexpected symlink")
        if path.is_file() and path.name != ".DS_Store":
            name = path.relative_to(folder).as_posix()
            info = tarfile.TarInfo(name)
            info.size = path.stat().st_size
            info.mode = 0o755 if name == entry else 0o644
            with path.open("rb") as stream:
                tar.addfile(info, stream)
print(out)
