#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
codesign --force --deep --sign - SilentTyper.app
codesign --verify --deep SilentTyper.app
echo "Signed locally. Drag SilentTyper.app to Applications and grant Accessibility when prompted."
