# Profiles, diagnostics and recovery

The [Mac 3.1.6 ZIP](Downloads/SilentTyper-3.1.6-osx-arm64.zip) and [Windows 3.1.7 ZIP](../3.1.7/Downloads/SilentTyper-3.1.7-win-x64.zip) contain the same 52 C# and Avalonia source files in their corresponding source trees. Both versions have the same features. Review the [Mac changes since 3.1.4](Changes.diff) and [Windows changes since 3.1.5](../3.1.7/Changes.diff).

## Where to find the features

- **Typing style → Saved profiles** saves speed or exact interval, timing mode, correction rate, variability, sentence pauses and countdown. Apply switches settings. Update replaces the selected profile with the current settings. Deleting requires confirmation. Names are local and case-insensitive. Profiles exclude draft text, shortcuts and privacy preferences.
- **Preferences → Remember draft and progress locally** enables recovery. Existing draft restoration preferences carry over. SilentTyper saves the draft locally and records a matching fingerprint and character offset in a separate checkpoint. Review remaining loads the suffix for inspection. Undo recovery restores the original. Keep full draft dismisses the checkpoint. There is no automatic restart. Compare the last characters with the destination because a crash can interrupt a write and the app cannot confirm delivery.
- **Preferences → Run diagnostics** checks permission state on macOS, the app's shortcut registration status and native keyboard event construction. No diagnostic event is posted. Load sample draft provides an optional manual delivery test. Undo import restores the prior draft.

## Verification on December 14, 2026

- Mac, Apple M1 Pro, macOS 26.6. All 53 core, 10 platform and 23 workflow and settings tests passed. The Avalonia smoke harness passed 964 speed and style layouts, saved a profile through the UI, ran the event probe and recovered from a copy of the persisted files from an active simulated session. The restored draft remained idle until an explicit choice. All seven countdown checks passed with a mock injector.
- Tests covered exact intervals, fractional delays, duplicates, updates, deletion, restart, mismatched drafts, emoji and CRLF boundaries, recovery undo, disabled storage, clearing progress and queued writes. The smoke harness used simulated permissions and shortcuts. Actual package diagnostics on this machine recorded AccessibilityDenied.
- The Mac ZIP passed executable mode, architecture, plist, payload, resource and strict signature verification. Three launches of a clean extraction with isolated profile and recovery data each showed a regular window, quit normally and preserved the files. The package is locally signed and unnotarized. Gatekeeper rejected its distribution assessment. Live cross-app typing remains unverified without Accessibility.
- Windows x64 cross-build succeeded. All 53 core and 31 Windows-targeted tests run under AnyCPU on Mac passed. The latter include the shared workflow tests. The ZIP passed CRC, x64 and version checks and all 230 files matched the publish output. A Windows desktop is still needed for launch, the two User32 keyboard layout tests and real typing.
- The final fresh extraction launched through Launch Services, kept one regular window visible for 64 seconds and quit normally. The crash report count remained unchanged.
