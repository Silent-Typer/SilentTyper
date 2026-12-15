<p align="center"><img src="src/Shared-UI/Assets/SilentTyper.png" width="82" alt=""></p>

# Silent Typer

Preview a draft, choose a pace, and type it into the text field you focus. Pause, resume or stop from the keyboard.

**Current source · 3.3.0**  ·  [View source](src/)  ·  [Previous versions](docs/history.md)  ·  [Changelog](CHANGELOG.md)

<!-- downloads -->

[![Download for macOS](docs/mac.svg)](https://raw.githubusercontent.com/Silent-Typer/SilentTyper/v3.2.3/3.2.3/Downloads/SilentTyper-3.2.3-osx-arm64.zip)  [![Download for Windows](docs/windows.svg)](https://raw.githubusercontent.com/Silent-Typer/SilentTyper/v3.2.3/3.1.11/Downloads/SilentTyper-3.1.11-win-x64.zip)

**Archived downloads** · Mac 3.2.3 passed a launch check. Windows 3.1.11 was cross-built and lacks a native launch test. Neither is the 3.3.0 build. [Verify checksums](docs/archive.sha256) · [GitHub Releases](https://github.com/Silent-Typer/SilentTyper/releases)

<!-- /downloads -->

## Install

- **Apple Silicon · macOS 14+** — Unzip and move SilentTyper.app to Applications. Development builds are ad-hoc signed and unnotarized. macOS may block them. Verify the source before opening. For typing into other apps, grant Accessibility in System Settings → Privacy & Security.
- **Windows x64 · Windows 10 build 19041+** — Extract the entire ZIP to a writable folder. Keep the files together and open SilentTyper.exe. Use a destination app running at the same privilege level.

## First session

Paste a draft or open a text file. Choose a typing style and speed, then use **Preview** to rehearse locally. Check your Stop shortcut. Click **Start** and focus an empty practice document before the countdown ends.

Draft restoration is optional. In 3.3.0, **Settings → About** controls GitHub checks at startup and after typing. Updates require your approval before download and restart. Save your draft first.

[User guide](docs/HOW-TO-USE.txt) · [Security and privacy](SECURITY.md)

## Build from source

Use the .NET SDK pinned in [global.json](global.json) and Python 3.10+. On Apple Silicon, install Xcode Command Line Tools and run `SILENTTYPER_SIGN_IDENTITY=- bash Build-Mac.command`. On Windows x64, run `./Build-Windows.ps1` in PowerShell 7. Both commands run tests and write builds under `artifacts/`.

[Development guide](CONTRIBUTING.md) · [Release process](docs/RELEASING.md)

## License

No project license has been granted in this repository. Bundled [Geist](src/Shared-UI/Assets/Geist/Geist-OFL.txt) and [JetBrains Mono](src/Shared-UI/Assets/Fonts/OFL.txt) retain their own licenses.
