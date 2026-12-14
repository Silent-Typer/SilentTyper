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
open -n --env "SILENTTYPER_DATA_DIRECTORY=$work/settings" "$app" --args --allow-multiple
for attempt in {1..40}; do
  # Drain ps output so an early awk exit cannot trip pipefail with SIGPIPE.
  pid="$(ps -axww -o pid=,command= | awk -v path="$exe" '$2 == path && !found { print $1; found=1 }')"
  if [[ -n "$pid" ]]; then
    sleep 5
    if ps -ww -p "$pid" -o command= | grep -Fq "$exe" &&
       grep -q 'Running copy=.* access=' "$work/settings/logs/diagnostic.log"; then
      grep 'Running copy=.* access=' "$work/settings/logs/diagnostic.log" | tail -1
      if grep -q 'Tray icon unavailable' "$work/settings/logs/diagnostic.log"; then
        kill -TERM "$pid"
        echo "The native menu failed to load." >&2
        exit 1
      fi
      kill -TERM "$pid"
      echo "PASS: signed archive launched and stayed running for five seconds."
      exit 0
    fi
    break
  fi
  sleep 0.25
done
if [[ -f "$work/settings/logs/diagnostic.log" ]]; then
  cat "$work/settings/logs/diagnostic.log" >&2
fi
echo "Launch failed. Check Console for the SilentTyper crash report." >&2
exit 1
