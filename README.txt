SilentTyper Glacier 3.1.2

The app folders and the 3.1.2 ZIPs in outputs contain the same builds.
The 3.1.1 archives are older builds.

Windows x64
Run SilentTyper-Glacier-Windows-3.1.2/Glacier-3.1.2/SilentTyper.exe.
If using the ZIP, extract the whole folder first.

Apple Silicon, macOS 14+
Quit earlier copies. Drag SilentTyper.app from SilentTyper-Glacier-Mac-arm64-3.1.2
to Applications. If using the ZIP, extract it with Archive Utility first. Open that copy and grant Accessibility. This build is ad-hoc
signed and has no Apple notarization. No local signing command is required.
The Mac source tree includes tests/Check-Mac-Launch.command. Run it with bash
and the ZIP path to verify the signature and test launching a temporary copy.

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
