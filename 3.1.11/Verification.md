# SilentTyper 3.1.11 verification

On macOS, yabai reported that the 3.1.10 window could not be resized.
The 3.1.11 test window reported native resize support and tiled at
751 × 469 on a 1512 × 949 usable display. In floating mode it accepted
480 × 360, 980 × 650 and 751 × 469 in sequence.

The UI harness checks the NSWindow resizable flag independently of
programmatic layout changes. With the test window floating, the resize
sweep, menu scrolling, transparent corners and 964 speed and style checks
passed. A tiling manager can override sizes requested by the harness.

The Windows cross-build passed 78 tests on macOS. All 228 files in the
Windows archive matched the published output. Native Windows behavior
remains unverified.

The Mac build passed 88 tests, archive verification, strict signature checks
and the launch test. The app is locally signed and unnotarized.
