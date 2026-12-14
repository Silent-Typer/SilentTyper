SilentTyper Glacier 3.1.2

Use outputs/SilentTyper-3.1.2-osx-arm64.zip or outputs/SilentTyper-3.1.2-win-x64.zip.
The 3.1.0 app folders and 3.1.1 archives are older builds.

Windows x64
Extract the entire ZIP. Run SilentTyper.exe alongside its DLLs.

Apple Silicon, macOS 14+
Quit earlier copies. Extract the Mac ZIP using Archive Utility. Drag SilentTyper.app
to Applications. Open that copy and grant Accessibility. This build is ad-hoc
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
