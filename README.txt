SilentTyper Glacier 3.1.1

Use the 3.1.1 ZIPs in outputs. The Glacier 3.1.0 folders are older prebuilt
copies. Both Source folders contain the updated .NET 10 code.

Windows x64
Extract the entire ZIP. Run SilentTyper.exe alongside its DLLs.

Apple Silicon, macOS 14+
Extract the ZIP. Quit earlier copies. Run Sign locally.command once from
the extracted directory (or use bash "Sign locally.command" in Terminal).
Move SilentTyper.app to Applications, then launch and grant Accessibility.
Keep one installed copy. If an older permission appears enabled, use
Keyboard shortcuts > Reset SilentTyper Accessibility access and re-enable
the installed copy. The local build is not notarized.

Build from source
Use bash Build-Mac.command in the Mac source tree on Apple Silicon or
Build-Windows.ps1 in the Windows source tree. Both use the same engine,
UI, platform adapters and tests. Each docs/HOW-TO-USE.txt describes timing.

Mac acceptance checks still needed
Verify a cold launch, Finder and Dock icons, dragging and caption buttons.
Grant, revoke and restore Accessibility. In TextEdit, run a multi-sentence
draft with capitals, emoji and punctuation at 250 ms per character. With
sentence pauses off, check that typing continues past 40 characters. Repeat
with 500 ms sentence pauses. Switch windows, pause, resume and stop. Check
that real keyboard and mouse input pause the run and the remainder is intact.
