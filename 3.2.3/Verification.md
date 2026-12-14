# SilentTyper 3.2.3 verification

- All 106 offline tests passed on Apple Silicon with .NET 10.0.302.
- The Mac UI smoke test checked native window decorations, the update prompt, both WPM preference states, 964 speed and style combinations, and seven countdown durations from 250 ms to 10 seconds. Input was simulated. External typing was not tested.
- AppKit reported a transparent title bar with a hidden native title and three visible window buttons. The Settings window opened centered at 682 × 500 with integrated native controls. All six sections were rendered. The smoke test switched themes and timing modes and exercised the pause and font-size controls. Manual tiling and resizing were not tested.
- The Apple Silicon ZIP passed the payload and code signature checks. An extracted copy launched with isolated settings and ran for five seconds without Accessibility permission.
- Windows x64 compiled on macOS with zero warnings or errors. No Windows runtime test or Windows package was produced.

The Mac build is ad-hoc signed and unnotarized.

Mac ZIP SHA-256 `3c08b4ec7fb67dc467331565543ec89d2a37480f33c6e5eaf119a58cd492382b`
