#!/bin/bash
set -euo pipefail
[[ "$(uname -s)" == Darwin && "$(uname -m)" == arm64 ]] || exit 2
archive="${1:?Pass the Mac ZIP path}"
work="$(mktemp -d)"
work="$(cd "$work" && pwd -P)"
trap 'rm -rf "$work"' EXIT
ditto -x -k "$archive" "$work"
app="$work/SilentTyper.app"
exe="$app/Contents/MacOS/SilentTyper"
test -x "$exe"
plutil -lint "$app/Contents/Info.plist"
codesign --verify --strict --deep --verbose=2 "$app"
lipo "$exe" -verify_arch arm64
log="$work/settings/logs/diagnostic.log"
open -n --env "SILENTTYPER_LAUNCH_TEST=1" --env "SILENTTYPER_DATA_DIRECTORY=$work/settings" "$app" --args --allow-multiple
for attempt in {1..120}; do
  # Drain ps output so an early awk exit cannot trip pipefail with SIGPIPE.
  pid="$(ps -axww -o pid=,command= | awk -v path="$exe" '$2 == path && !found { print $1; found=1 }')"
  if [[ -n "$pid" && -f "$log" ]] && grep -Fq "Main window opened" "$log"; then
    sleep 5
    if ps -ww -p "$pid" -o command= | grep -Fq "$exe" &&
       grep -Eq 'Running copy=.* access=(Granted|PostingOnly|PostingDenied|AccessibilityDenied)$' "$log"; then
      if grep -q 'Tray icon unavailable' "$log"; then
        kill -TERM "$pid"
        echo "The native menu failed to load." >&2
        exit 1
      fi
      kill -TERM "$pid"
      echo "PASS: signed archive opened its main window and stayed running for five seconds."
      exit 0
    fi
    break
  fi
  sleep 0.25
done
if [[ -n "$pid" ]] && ps -ww -p "$pid" -o command= | grep -Fq "$exe"; then
  kill -TERM "$pid" || true
fi
echo "Launch failed. Check the main window, permission check and crash reports." >&2
exit 1
