SILENT TYPER — MAC + WINDOWS

Contents
  Apps/Silent Typer.app       Mac app, Apple Silicon and Intel, macOS 13+
  Apps/SilentTyper.exe        Standalone Windows x64 app
  Source-Mac/                Complete Swift source and build.sh
  Source-Windows/            Complete C# source, project and build.cmd

HOW TO USE
Extract the zip first. Open the app for your operating system.
Paste text, choose typing speed, then press Start typing.
Click the destination text field during the five-second countdown.
Escape stops typing. Switching to another app also stops typing.

KEYBOARD COPY AND PASTE
Mac: Command-C / Command-V; Control-C / Control-V also work.
Windows: Control-C / Control-V. Right-click paste is available too.

SAME TYPING SETTINGS ON BOTH PLATFORMS
Speed: 1–40 characters per second, default 10.
Occasional mistakes: off by default. When enabled, roughly every 20–35
words, an eligible plain-letter word is mistyped, erased completely,
and retyped correctly, with short pauses. Existing spaces are preserved.
Sentence pause: default 45 seconds, adjustable from 0 to 3600.
Zero disables sentence pauses. The pause value is remembered.
Sentence endings: ., !, or ? before whitespace/end, including closing
quotes/brackets. Decimal points inside words do not cause a pause.
This punctuation rule can also pause after abbreviations ending in a period.
Line breaks and tabs: optional, off by default. Return can submit forms.
The app pauses while modifier keys are held.

MAC PERMISSION
Enable Silent Typer in System Settings > Privacy & Security > Accessibility.
If a previous build is listed but the app reports no permission, remove that
entry and add this .app, then reopen. Keep one installed copy to avoid confusion.
This is a locally signed app, not an Apple-notarized distribution.

WINDOWS
No .NET installation is needed to run the included standalone executable.
Use a destination app running without administrator privileges. Windows can
block keyboard input into apps with higher privileges.
The Windows app is unsigned.

BUILD FROM SOURCE
Mac: install Apple's Command Line Tools, then run Source-Mac/build.sh.
Windows: install .NET 9 SDK, then run Source-Windows/build.cmd.
The Windows executable targets x64; an ARM64 build requires changing the
runtime argument in the build command to win-arm64.

VALIDATION
Mac keyboard copy/paste was tested in the running app.
Both typing planners produced identical action sequences in 16 cases,
covering sentence pauses, quoted sentences, decimals, Unicode, whitespace,
whole-word corrections, and mistakes enabled/disabled.
The Windows executable compiled successfully on the Mac build host.
Windows UI and keyboard injection need a check on an actual Windows computer.
