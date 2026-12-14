# SilentTyper 3.1.9 verification

Both packages report version 3.1.9. All 52 C# and Avalonia UI files match across the source trees.

## Window and countdown

The macOS UI harness reported native transparency and verified that all four outer corner pixels were transparent. The window uses a 20-point radius in normal mode and square corners when maximized or full screen. The 964 speed and style layout checks passed.

The unit selector converted 250 ms to 0.25 s and back, retaining the selected unit when returning from a preset. Tests also covered typed suffixes, bare numbers, invalid fractional milliseconds, and the upper delay limit. First input with a simulated target occurred at 253.1, 501.7, 1002.8 and 7252.5 ms for the four custom delays and 3002.0, 5003.4 and 10006.1 ms for the presets.

## Mac

88 automated tests passed. The extracted Apple Silicon ZIP passed bundle, executable, architecture and strict signature checks. It opened with yabai active and reported Accessibility granted. Screen capture was unavailable, so the final desktop appearance still needs visual confirmation. The app is locally signed and unnotarized.

## Windows

86 automated tests passed in the cross-build on macOS. All 228 files in the x64 ZIP matched the published output. The Windows UI harness compiled. Native Windows appearance, launch and two User32 keyboard tests remain unverified.
