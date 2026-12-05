#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p build/cache 'build/Silent Typer.app/Contents/MacOS'
swiftc TypingPlan.swift main.swift -target arm64-apple-macos13.0 -framework Cocoa -framework ApplicationServices -module-cache-path build/cache -o build/arm64
swiftc TypingPlan.swift main.swift -target x86_64-apple-macos13.0 -framework Cocoa -framework ApplicationServices -module-cache-path build/cache -o build/x64
lipo -create build/arm64 build/x64 -output 'build/Silent Typer.app/Contents/MacOS/SilentTyper'
cp Info.plist 'build/Silent Typer.app/Contents/Info.plist'
codesign --force --sign - --identifier local.silenttyper.mac --requirements '=designated => identifier "local.silenttyper.mac"' 'build/Silent Typer.app'
echo 'Built: build/Silent Typer.app'
