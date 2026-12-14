# SilentTyper 3.1.8 verification

## Countdown and profiles

The shared UI harness passed 964 speed and style layouts. The following measurements use a simulated input target and include scheduling overhead. They measure the delay before the first input, independent of typing speed.

| Choice | First input (ms) |
| --- | ---: |
| Custom 250 ms | 252.7 |
| Custom 0.5 s | 503.3 |
| Custom 1 s | 1002.0 |
| Custom 7.25 s | 7252.8 |
| Preset 3 sec | 3002.7 |
| Preset 5 sec | 5001.7 |
| Preset 10 sec | 10005.5 |

The custom selection survived restarts with a value of 5 seconds, which also appears as a preset.

## Apple Silicon

All 87 automated tests passed. The freshly extracted ZIP passed bundle, arm64, executable permission and strict signature checks on an M1 Pro. Three launches showed a window and reported Accessibility granted. The last stayed open for 63 seconds before a controlled quit. No new SilentTyper or Avalonia crash report appeared.

The local signing certificate passed signature verification. Gatekeeper rejected the unnotarized build in a separate assessment. A quarantined download may be blocked. These checks did not exercise typing in TextEdit or changing Accessibility permissions on another Mac.

## Windows x64

The cross-build passed 53 core tests and 32 Windows project tests on macOS. The ZIP passed integrity checks and all 228 files matched the publish folder. Native Windows launch, keyboard input and two User32 keyboard layout tests still require Windows.
