#!/bin/bash
# Builds the Mac (Apple Silicon: M1/M2/M3/M4...) version of SilentTyper.
#
# On the Mac: double-click this file in Finder (or run:  bash Build-Mac.command)
# Result:     SilentTyper.app packaged for Finder
#             + artifacts/<version>/Downloads/SilentTyper-<version>-osx-arm64.zip
#
# Development builds use a separate identity. Ad-hoc signatures can change
# on each rebuild, so macOS may require a new grant.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd -P)"
root="$here"
version="$(cat "$here/VERSION")"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ && "${1:-$version}" == "$version" ]] || exit 2
release="$root/artifacts/$version"
cd "$here"
out_dir="$release/Mac"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
app="$work/SilentTyper.app"
zip_path="$release/Downloads/SilentTyper-$version-osx-arm64.zip"
[[ ! -e "$zip_path" && ! -e "$out_dir/SilentTyper.app" ]] || { echo "Version $version already exists. Choose a new version." >&2; exit 1; }
identity="${SILENTTYPER_SIGN_IDENTITY:-SilentTyper Rebuild Local Code Signing}"
bundle_id="com.silenttyper.app.dev"
team="${SILENTTYPER_DEVELOPER_TEAM:-}"
if [[ -n "$team" ]]; then
  [[ "$team" =~ ^[A-Z0-9]{10}$ && "$identity" == "Developer ID Application: "* ]] || exit 2
  bundle_id="com.silenttyper.app"
fi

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

"$dotnet_cmd" test "$here/tests/SilentTyper.Platform.Windows.Tests/SilentTyper.Platform.Windows.Tests.csproj" -c Release --nologo

say "2/4  Building the app..."
"$dotnet_cmd" publish "$here/src/Shared-UI/SilentTyper.App.csproj" -c Release \
  --framework net10.0 --runtime osx-arm64 --self-contained true \
  --output "$work/publish" -p:PublishSingleFile=true -p:Version="$version" -p:PathMap="$here=." -p:DebugType=none -p:DebugSymbols=false

mkdir -p "$out_dir" "$release/Downloads"

mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$work/publish/." "$app/Contents/MacOS/"
cp "$here/src/Shared-UI/Assets/Geist/Geist-OFL.txt" "$app/Contents/Resources/"
cp "$here/src/Shared-UI/Assets/Fonts/OFL.txt" "$app/Contents/Resources/JetBrainsMono-OFL.txt"
cp "$here/packaging/mac/Info.plist" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $version" "$app/Contents/Info.plist"
plist="$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleIdentifier $bundle_id" "$plist"
if [[ -n "$team" ]]; then
  /usr/libexec/PlistBuddy -c "Add :SilentTyperTeam string $team" "$plist"
else
  /usr/libexec/PlistBuddy -c "Set :CFBundleDisplayName SilentTyper Dev" "$plist"
  /usr/libexec/PlistBuddy -c "Set :CFBundleName SilentTyper Dev" "$plist"
fi
chmod 755 "$app/Contents/MacOS/SilentTyper"
test -f "$app/Contents/MacOS/libSessionPanel.dylib"

iconset="$work/SilentTyper.iconset"; mkdir -p "$iconset"
for size in 16 32 128 256 512; do
  sips -z $size $size "$here/src/Shared-UI/Assets/SilentTyper.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
  sips -z $((size*2)) $((size*2)) "$here/src/Shared-UI/Assets/SilentTyper.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/SilentTyper.icns"

# ---- Signing and verification ------------
say "3/4  Signing..."
# Do not silently change identity or import certificates into the user's keychain.
# Set SILENTTYPER_SIGN_IDENTITY=- explicitly for an ad-hoc development build.
if [[ -n "$team" ]]; then
  for library in "$app"/Contents/MacOS/*.dylib; do
    codesign --force --timestamp --options runtime --sign "$identity" "$library"
  done
  codesign --force --timestamp --options runtime --entitlements "$here/packaging/mac/Runtime.entitlements" --identifier "$bundle_id" --sign "$identity" "$app"
  codesign --verify --strict --deep -R="identifier \"$bundle_id\" and anchor apple generic and certificate leaf[subject.OU] = \"$team\" and certificate leaf[field.1.2.840.113635.100.6.1.13] exists" "$app"
else
  codesign --force --deep --timestamp=none --identifier "$bundle_id" --sign "$identity" "$app"
  codesign --verify --strict --deep "$app"
fi

## Package ----------------------------------------------------
say "4/4  Packaging the Apple Silicon app..."
ditto -c -k --norsrc --noextattr --keepParent "$app" "$work/release.zip"
# Exercise the actual archive via Launch Services before shipping it.
bash "$here/tests/Check-Mac-Launch.command" "$work/release.zip"
mv "$app" "$out_dir/SilentTyper.app"
sed "1s/^SilentTyper [0-9.]* /SilentTyper $version /;s/the [0-9.]* Mac ZIP/the $version Mac ZIP/" "$here/docs/HOW-TO-USE.txt" > "$out_dir/HOW-TO-USE.txt"
mv "$work/release.zip" "$zip_path"
python3 tools/update_package.py "$out_dir/SilentTyper.app" osx-arm64
say "Done!"
echo "  Package: $zip_path"
echo "  Signature: $identity"
if [[ -n "$team" ]]; then
  echo "Verify notarization before distribution. Install as /Applications/SilentTyper.app."
else
  echo "Development build. Rename the extracted app to SilentTyper Dev.app before moving to Applications. Do not replace a release."
fi
