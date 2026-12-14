# SilentTyper verification

Tested December 13, 2026 on an Apple M1 Pro running macOS 26.6, with .NET SDK 10.0.302. The initial 3.1.3 Mac build remains intact. Use the later packages below. Each package has a unique patch version. The two final trees have byte-identical C# and Avalonia markup across all 50 files, including the engine, countdown UI and tests.

| Platform | Final ZIP | SHA-256 |
| --- | --- | --- |
| Apple Silicon | [3.1.4](Downloads/SilentTyper-3.1.4-osx-arm64.zip) | `0196796ac1ce5273b7182bdd3fce8abf4d7d7300d832dba7fbb2ae55c84cba32` |
| Windows x64 | [3.1.5](../3.1.5/Downloads/SilentTyper-3.1.5-win-x64.zip) | `61a556dbc549ef245422a30ef89e68e52ccaaf5902a064759fc3980fb8fbfe16` |

Review the [Mac diff](Changes.diff) and [Windows diff](../3.1.5/Changes.diff) against the respective 3.1.2 source trees. The previous releases, installed app, permissions and repository index were left alone.

## 1. Mac launch

The distributed 3.1.2 ZIP extracted with ditto had mode 0755, an arm64 Mach-O executable, matching APPL metadata and a valid ad-hoc signature. It launched and remained running. The separate checked-out 3.1.2 bundle had mode 0644 in Git. Launch Services returned RBSRequestErrorDomain 5 and POSIX 111. Changing just the executable mode on a temporary copy restored launch. The installed copy in /Applications was 3.1.0 with a non-executable main file.

The new build sets mode 0755, checks the extracted app with the correct lipo argument order, requires initialization diagnostics and refuses to replace an existing package. A temporary Git index and checkout preserved 100755 and passed strict signature verification. The final archive passed the repository verifier, plist, arm64, deep signature and launch checks.

**Distribution limit.** This is a local build signed with the existing SilentTyper Rebuild Local Code Signing identity. Gatekeeper assessment rejected the non-notarized app. Local launch succeeded. A quarantined download on another Mac may be blocked. A Developer ID signature and notarization still need release credentials. No security settings were changed.

## 2. Unprompted pauses

The old log showed InjectionFailed at 1 and 17 characters with delays consistent with the two-second modifier timeout. The injector now clears synthetic Shift on key-up and checks left and right hardware modifiers independently. It still waits for real held keys. The event guard retains its marker, PID and physical input checks.

A native test created actual CoreGraphics events for three capitalized sentences and checked markers and down/up flags at the posting boundary. It intercepted events before delivery. Controller and hotkey tests covered uninterrupted completion, deliberate Pause, Resume, Stop, focus changes, unexpected input and remainder recovery.

**Still needed.** Accessibility denial prevented live typing into TextEdit. With the final app granted access, use a blank TextEdit document and try “First sentence. Another one! Third?” uninterrupted, then repeat with Pause and Resume, then Stop. Check for missing, duplicated or stray characters. With default bindings use Control+Option+F9 through F12 for Start, Pause, Resume and Stop respectively.

## 3. Accessibility

The running process checks both Accessibility trust and permission to post keyboard events. The UI distinguishes them, shows the copy to authorize, refreshes on activation and every second, checks again at start and pauses or cancels on revocation. Rebuilds use an explicit signing identity without silently switching to ad-hoc signing.

The real package reported AccessibilityDenied in a clean folder, after moving to a temporary folder in ~/Applications, after replacing it with a fresh extraction there, and in the worktree. Each path was logged correctly. The temporary Applications folder was removed. Simulated grants and revocations passed, including cancellation at the countdown deadline. No TCC reset was run.

**Still needed.** Quit other copies, install the final Mac build in Applications and enable that copy in Privacy & Security → Accessibility. If a stale entry persists, remove only the old SilentTyper entry and add the installed copy. Confirm the banner clears on return and verify posting in TextEdit. Check the same after replacing an authorized copy and reopening it. A real grant and its survival across replacement remain unverified.

## 4. Unexpected quit

All nine pre-existing reports were 3.1.0 managed aborts. No current crash could be reproduced. The current Carbon implementation already uses GetApplicationEventTarget and InstallEventHandler. The native handler test passed. Added a null-target guard, isolated optional tray and background monitoring failures, handled late shutdown signals and expanded managed exception logging. The historical missing symbol is not established as the cause of a current failure.

The final Mac build passed eight cold launches from a clean extraction, two after move and replacement, and one directly from the worktree. Each had a distinct process, completed AppKit startup, displayed a regular window and quit normally. These checks used isolated settings. The build's separate ZIP test also passed. Long-term intermittent failures remain possible.

## 5. Custom countdown and performance

Custom delay sits directly below the question. Bare numbers mean seconds. Explicit s and ms work from 1 ms through 3600 s at whole-millisecond resolution. Invalid input blocks countdown. The last valid custom value survives preset selection and restart. Click the field to reactivate it. The no-delay hotkey remains available. Both platforms use the same countdown and exact-interval controls.

The countdown replaces the initial schedule wait. Later deadlines shift equally, preserving inter-key spacing, corrections and sentence pauses. Removed the fixed 80 ms preparation wait on both platforms and redundant disk writes at expiration. Progress refreshes coalesce and avoid waiting on native key holds. Timer ticks update only changing labels.

The manual clock tests verified no target capture one millisecond before each deadline and capture at the deadline. The live Avalonia timer test used a fake destination and injector. Measurements include dispatcher and preparation overhead. Exact requested durations are preserved, though real execution is subject to scheduling and focus checks.

| Requested | Target captured, ms | First mock input, ms |
| --- | ---: | ---: |
| 250 ms | 260.9 | 263.8 |
| 0.5 s | 501.5 | 502.9 |
| 1 s | 1001.9 | 1004.3 |
| 7.25 s | 7253.2 | 7255.0 |
| 3 sec | 3000.9 | 3001.2 |
| 5 sec | 5002.6 | 5015.2 |
| 10 sec | 10001.4 | 10001.9 |

## Additional coverage

- 53 core tests passed in each tree, including a 500-case randomized replay of mixed Unicode, punctuation, line endings, corrections, pauses and timing modes. A 60-second exact interval test showed that an elapsed countdown sends the first action immediately and retains the wait before the second.
- 10 Mac platform tests and 19 shared settings/workflow tests passed on macOS. The Avalonia smoke harness passed 964 style/speed layouts, exact interval controls, launch panel, preview, countdown, session controls and window checks. Set SILENTTYPER_TEST_TIMERS=1 when running Glacier.Smoke to include the live countdown measurements.
- The Windows-targeted tests passed 27 cases under AnyCPU on this Mac, including the same 19 shared cases. The x64 solution and three Windows harnesses cross-built with zero warnings or errors. The self-contained ZIP passed CRC and all 230 files matched the publish output including versioned x64 binaries.
- No Windows desktop was available. Two User32 keyboard-layout tests, actual Windows launch, native shortcut registration, input delivery, caption hit tests and the end-to-end Windows harness still require Windows. Native timing parity on two physical machines remains unmeasured.

## Final Mac recheck after all other tests

At 23:57:57 PST I launched another fresh extraction of the 3.1.4 ZIP through Launch Services in normal single-instance mode, with an isolated data directory. The executable matched the worktree binary byte for byte. The plist, version, executable mode, architecture and strict signature passed. AppKit reported completed startup and one regular on-screen window at 3, 18, 33, 48 and 63 seconds for PID 33811. It quit normally. The diagnostic log showed the expected Accessibility denial and no startup exception. The report count stayed at nine, all from 3.1.0. This was the twelfth window-verified cold launch of the final build.
