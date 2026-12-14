# SilentTyper 3.2.0 verification

## Automated results

Tested on Apple Silicon running macOS 26.6 with .NET SDK 10.0.302. **102 tests passed, zero failed or skipped** across the three suites run by the Mac build.

| Suite | Passed | Coverage |
| --- | ---: | --- |
| Core | 56 | Scheduling, Unicode, corrections, interruptions, guard failures, pause and resume, sleep events, repeated sessions |
| Mac platform | 12 | Native event creation with a capture callback, modifiers, shortcut validation, field classification |
| Shared workflow and settings | 34 | Countdown, cancellation, permission changes, profiles, recovery, private sessions, position restoration, duration and preview |

The shared suite lives in the Windows test project. Its Mac target excludes the User32-specific tests. The Windows x64 application cross-compiled with zero errors and zero warnings. Native Windows launch, User32 input and Windows packaging remain unverified.

The Avalonia smoke harness exercised 964 speed and style combinations, minimum-size layout, dialogs, recovery and local playback. The native panel reported nonactivating style and rejected key and main window status. Rendered views were inspected at 650 × 590 and 980 × 650, including light and dark editor views, Settings and active session controls. Rendering the client area does not verify system title-bar behavior.

| Countdown (ms) | First simulated input (ms) |
| ---: | ---: |
| 250 | 251.7 |
| 500 | 501.7 |
| 1000 | 1000.9 |
| 3000 | 3003.5 |
| 5000 | 5002.1 |
| 7250 | 7252.6 |
| 10000 | 10004.1 |

The extracted ZIP passed executable, ARM64, plist, strict code signature, .NET payload, code page and resource checks. Launch Services opened the app with temporary settings and it stayed running for the five-second check. The archive contains the app only. Third-party binaries retain generic CI runner paths. No local account or checkout path was found.

SHA-256 for SilentTyper-3.2.0-osx-arm64.zip

`5edcbd0bb631ecdd4e5cad60cff9c6c2f23b89d45693d63dbe96d3ca6544e739`

## Limits and release checks

- The extracted app reported Accessibility denied. No permission changes were made and no live typing was tested in TextEdit, Notes, Pages, Word, Safari, Chrome, Google Docs or VS Code. Use disposable documents after granting access. Confirm global Stop after focus changes, actual keyboard and mouse interruptions, switched fields, selection warnings, permission revocation, physical sleep and wake, and recovery after a simulated mistake.
- Accessibility roles are advisory. Some apps report no editable element, incomplete selection data or the same element for multiple controls. Recognized secure fields are blocked. Uncertain fields and detected selections require confirmation. Never use sensitive destinations. Recorded events cannot establish what a destination accepted.
- Verify panel clicks and dragging, menu tracking, multi-display positioning, VoiceOver navigation, increased contrast, notification authorization, native window controls and macOS 14 compatibility on real systems. The native panel test checks configuration, not click-through behavior.
- The app uses the original C# and Avalonia architecture. A small Objective-C component provides the native menu bar, nonactivating panel, accessibility announcements and notifications. The optional lock pins the first window observed during countdown. Active sessions require the original target. To change destinations, stop and review the remaining text.
- Target duration uses whole WPM and planned pauses. Preview replays every action with a rolling 240-grapheme display. Checkpoints are coalesced, so a crash can leave the stored position behind the last event. Opted-in recovery may retain the original text locally when the editor diverges. Private sessions suspend saving. Disabling private mode resumes saving the current draft if enabled.
- Practice opens TextEdit and asks the user to create a blank document. It does not automatically create or close a TextEdit document. Diagnostics are local and have no export command. The app has no Developer ID signature or notarization. No Developer ID identity was available. The bundle identifier remains `com.silenttyper.app`.
