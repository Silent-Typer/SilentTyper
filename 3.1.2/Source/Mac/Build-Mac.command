#!/bin/bash
# Builds the Mac (Apple Silicon: M1/M2/M3/M4...) version of SilentTyper.
#
# On the Mac: double-click this file in Finder (or run:  bash Build-Mac.command)
# Result:     SilentTyper.app packaged for Finder
#             + <version>/Downloads/SilentTyper-<version>-osx-arm64.zip
#
# Why it signs with a fixed local identity: macOS remembers the Accessibility
# permission by the app's signature. Older builds used a throwaway ("ad-hoc")
# signature that changed on every rebuild, so the switch in System Settings
# looked ON but silently stopped working. A fixed identity keeps the
# permission working across rebuilds.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
release="$(dirname "$(dirname "$here")")"
version="${1:-$(basename "$release")}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Expected a version like 3.1.2" >&2; exit 2; }
root="$(dirname "$release")"
release="$root/$version"
cd "$here"
out_dir="$release/Mac"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
app="$work/SilentTyper.app"
zip_path="$release/Downloads/SilentTyper-$version-osx-arm64.zip"
identity="SilentTyper Local Signing"
bundle_id="com.silenttyper.app"

say() { printf '\n\033[1;36m%s\033[0m\n' "$1"; }

if [[ "$(uname -s)" != "Darwin" ]]; then echo "Run this on a Mac." >&2; exit 1; fi
if [[ "$(uname -m)" != "arm64" ]]; then echo "Use an Apple Silicon Mac outside Rosetta." >&2; exit 1; fi

# ---- .NET SDK -------------------------------------------------------------
dotnet_cmd=""
if [[ -x "$root/.dotnet-mac/dotnet" ]]; then dotnet_cmd="$root/.dotnet-mac/dotnet"
elif command -v dotnet >/dev/null 2>&1 && dotnet --version 2>/dev/null | grep -q '^10\.'; then dotnet_cmd="dotnet"
else
  say "Installing the .NET 10 SDK into this folder (one time only, from Microsoft)..."
  curl -sSL https://dot.net/v1/dotnet-install.sh -o "$work/dotnet-install.sh"
  bash "$work/dotnet-install.sh" --version 10.0.302 --install-dir "$root/.dotnet-mac"
  dotnet_cmd="$root/.dotnet-mac/dotnet"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 AVALONIA_TELEMETRY_OPTOUT=1

# ---- Test + build ---------------------------------------------------------
say "1/4  Running tests..."
"$dotnet_cmd" test "$here/tests/SilentTyper.Core.Tests/SilentTyper.Core.Tests.csproj" -c Release --nologo
"$dotnet_cmd" test "$here/tests/SilentTyper.Platform.MacOS.Tests/SilentTyper.Platform.MacOS.Tests.csproj" -c Release --nologo

say "2/4  Building the app..."
"$dotnet_cmd" publish "$here/src/Shared-UI/SilentTyper.App.csproj" -c Release \
  --framework net10.0 --runtime osx-arm64 --self-contained true \
  --output "$work/publish" -p:PublishSingleFile=true -p:Version="$version" -p:DebugType=none -p:DebugSymbols=false

mkdir -p "$out_dir" "$release/Downloads"

mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$work/publish/." "$app/Contents/MacOS/"
cp "$here/src/Shared-UI/Assets/Geist/Geist-OFL.txt" "$app/Contents/Resources/"
cp "$here/packaging/mac/Info.plist" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $version" "$app/Contents/Info.plist"
chmod +x "$app/Contents/MacOS/SilentTyper"

iconset="$work/SilentTyper.iconset"; mkdir -p "$iconset"
for size in 16 32 128 256 512; do
  sips -z $size $size "$here/src/Shared-UI/Assets/SilentTyper.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
  sips -z $((size*2)) $((size*2)) "$here/src/Shared-UI/Assets/SilentTyper.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/SilentTyper.icns"

# ---- Signing (stable identity => permissions survive rebuilds) ------------
say "3/4  Signing..."
if ! security find-certificate -c "$identity" >/dev/null 2>&1; then
  echo "Creating a private signing certificate in your login keychain (one time only)."
  cat > "$work/cert.cnf" <<EOF
[req]
distinguished_name=dn
x509_extensions=ext
prompt=no
[dn]
CN=$identity
[ext]
keyUsage=critical,digitalSignature
extendedKeyUsage=critical,codeSigning
basicConstraints=critical,CA:false
EOF
  /usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 3650 \
    -keyout "$work/key.pem" -out "$work/cert.pem" -config "$work/cert.cnf" >/dev/null 2>&1
  /usr/bin/openssl pkcs12 -export -inkey "$work/key.pem" -in "$work/cert.pem" \
    -out "$work/id.p12" -passout pass:silenttyper >/dev/null 2>&1
  security import "$work/id.p12" -k "$HOME/Library/Keychains/login.keychain-db" \
    -P silenttyper -T /usr/bin/codesign >/dev/null || true
fi

signed_with="stable identity"
if ! codesign --force --deep --timestamp=none --identifier "$bundle_id" --sign "$identity" "$app" 2>"$work/sign.log"; then
  echo "Stable signing unavailable ($(head -1 "$work/sign.log")). Using a basic signature instead."
  codesign --force --deep --identifier "$bundle_id" --sign - "$app"
  signed_with="ad-hoc"
fi
codesign --verify --strict --deep "$app"

## Package ----------------------------------------------------
say "4/4  Packaging the Apple Silicon app..."
ditto -c -k --sequesterRsrc --keepParent "$app" "$work/release.zip"
# Exercise the actual archive via Launch Services before shipping it.
bash "$here/tests/Check-Mac-Launch.command" "$work/release.zip"
# Replace the bundle as a unit so old libraries cannot survive a rebuild.
if [[ -e "$out_dir/SilentTyper.app" ]]; then
  mv "$out_dir/SilentTyper.app" "$work/previous.app"
fi
if ! mv "$app" "$out_dir/SilentTyper.app"; then
  if [[ -d "$work/previous.app" ]]; then mv "$work/previous.app" "$out_dir/SilentTyper.app"; fi
  exit 1
fi
sed "1s/^SilentTyper [0-9.]* /SilentTyper $version /;s/the [0-9.]* Mac ZIP/the $version Mac ZIP/" "$here/docs/HOW-TO-USE.txt" > "$out_dir/HOW-TO-USE.txt"
mv "$work/release.zip" "$zip_path"
say "Done!"
echo "  Package: $zip_path"
echo "  Signature: $signed_with"
echo "Quit any previous copy. Extract the ZIP and drag SilentTyper.app to Applications."
echo "On first launch, click Grant access and enable SilentTyper under Accessibility."
