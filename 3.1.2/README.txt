SilentTyper 3.1.2

Mac
Open Mac and drag SilentTyper.app to Applications. Requires Apple Silicon
and macOS 14 or later. Grant Accessibility access when prompted.
The app is ad-hoc signed and has not been notarized by Apple.

Windows
Open Windows and run SilentTyper.exe. Keep the other files beside it.

Downloads
The two ZIPs contain the same applications for transfer to another computer.
Extract the full archive before opening the app.

Source
Mac and Windows each have their own source folder and build script.
Run bash Build-Mac.command on Apple Silicon or Build-Windows.ps1 on Windows.
The scripts default to the version number of the enclosing release folder.

Mac acceptance checks still needed
Verify a cold launch, Finder and Dock icons, dragging and caption buttons.
Grant, revoke and restore Accessibility. In TextEdit, run a multi-sentence
draft with capitals, emoji and punctuation at 250 ms per character. With
sentence pauses off, check that typing continues past 40 characters. Repeat
with 500 ms sentence pauses. Switch windows, pause, resume and stop. Check
that real keyboard and mouse input pause the run and the remainder is intact.
