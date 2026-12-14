#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
app="$PWD/SilentTyper.app"
launcher="$app/Contents/MacOS/SilentTyper"
test -s "$app/Contents/Resources/SilentTyper.icns"
chmod +x "$launcher"
identity="-"
if security find-identity -p codesigning | grep -F '"SilentTyper Local Signing"' >/dev/null; then
  identity="SilentTyper Local Signing"
fi
codesign --force --deep --timestamp=none --sign "$identity" "$app"
codesign --verify --strict --deep "$app"
touch "$app"
echo "Signed and verified. Move SilentTyper.app to Applications before granting Accessibility."
