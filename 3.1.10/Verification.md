# SilentTyper 3.1.10 verification

The macOS UI harness resized the window through 480 × 360, 650 × 530,
809 × 529, 810 × 360 and 980 × 650, then returned to minimum size.
It checked the editor and toolbar bounds, empty draft actions, all nine
menus and their scroll ranges. The 964 speed and style checks passed.
Rendered views were inspected for countdown, typing and paused sessions.

The Mac build passed 88 automated tests. The extracted Apple Silicon app
passed signature, architecture and launch checks. It is locally signed
and unnotarized.

The Windows source tree passed 78 automated tests on macOS. The Windows
UI harness compiled and all 228 files in the ZIP matched the published
output. Native Windows launch, appearance and User32 tests remain unverified.
