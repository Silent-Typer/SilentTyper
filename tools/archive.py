"""Recover historical packages by exact path and digest, without checking out old code."""
from pathlib import Path
from tempfile import TemporaryDirectory
import argparse
import subprocess
from release import ROOT, digest, require


def recover(version):
    manifest = (ROOT / "docs/archive.sha256").read_text().splitlines()
    matches = [row.split() for row in manifest if row.split()[1].split("/")[0] == version]
    require(matches and version.count(".") == 2 and all(x.isdecimal() for x in version.split(".")),
            "Unknown archived version")
    destination = ROOT / "artifacts" / "archive" / version
    require(not destination.exists(), "Refusing to replace an existing archive")
    destination.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=destination.parent) as work:
        output = Path(work) / version
        output.mkdir()
        lines = []
        for expected, name in matches:
            path = output / Path(name).name
            with path.open("xb") as file:
                subprocess.run(["git", "cat-file", "blob", "refs/tags/v3.2.3:" + name],
                               cwd=ROOT, stdout=file, check=True)
            with path.open("rb") as file:
                require(digest(file) == expected, "Archive checksum mismatch")
            lines.append(f"{expected}  {path.name}\n")
        (output / "SHA256SUMS").write_text("".join(lines))
        output.rename(destination)
    print(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("version")
    recover(parser.parse_args().version)
