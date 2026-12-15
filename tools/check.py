"""Lightweight repository checks. Never print matching credentials."""
import re
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

version = Path("VERSION").read_text().strip()
if not re.fullmatch(r"(0|[1-9]\d{0,4})(\.(0|[1-9]\d{0,4})){2}", version):
    raise SystemExit("Expected a stable three-part VERSION")
secret = re.compile(r"gh[pousr]_[A-Za-z0-9]{35,}|github_pat_[A-Za-z0-9_]{65,}|AKIA[A-Z0-9]{16}|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----")
for name in subprocess.check_output(["git", "ls-files", "-z"]).decode().split("\0"):
    path = Path(name)
    if re.match(r"^(?:\d+\.\d+\.\d+|artifacts|Downloads)/", name) or path.suffix.lower() in (
        ".zip", ".dmg", ".exe", ".dll", ".pdb", ".dylib", ".pkg", ".msi", ".gz"
    ) or ".app/" in name:
        raise SystemExit(f"Build output in source tree: {path}")
    if not name or not path.is_file():
        continue
    if path.suffix.lower() in (".key", ".p12", ".pfx", ".pem") or path.name == ".env":
        raise SystemExit(f"Sensitive file in index: {path}")
    if path.suffix in (".axaml", ".csproj", ".props", ".plist"):
        ET.parse(path)
    if path.suffix == ".py":
        compile(path.read_bytes(), name, "exec")
    if path.stat().st_size < 4_000_000 and secret.search(path.read_text(errors="ignore")):
        raise SystemExit(f"Possible credential in {path}")
    if path.suffix == ".yml":
        for ref in re.findall(r"uses:\s+(\S+)", path.read_text()):
            if not re.fullmatch(r"actions/[\w-]+@[0-9a-f]{40}", ref):
                raise SystemExit(f"Review action pin in {path}")
if f"## {version}\n" not in Path("CHANGELOG.md").read_text():
    raise SystemExit("Add release notes matching VERSION")
print("Version, project markup, script syntax, action pins and credential checks passed.")
