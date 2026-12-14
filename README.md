# Silent Typer

Silent Typer types a plain-text draft into the field you focus. Preview the session locally before sending any keystrokes.

**Source version: 3.2.2.** Download links below activate once a verified stable release is published. A missing download is not a supported build.

[**Download for macOS**](https://github.com/Silent-Typer/SilentTyper/releases/latest/download/SilentTyper-osx-arm64.zip) · [**Download for Windows**](https://github.com/Silent-Typer/SilentTyper/releases/latest/download/SilentTyper-win-x64.zip) · [Previous versions](https://github.com/Silent-Typer/SilentTyper/releases) · [View source](app/src/)

- Preview the typing timeline, adjust the speed and pauses, and configure a global stop shortcut.
- Pause, resume, and recover a local session. Update checks do not send your draft and never install an update on their own.

## Install

- **macOS 14+, Apple Silicon:** Extract the ZIP and move SilentTyper.app to Applications. Enable it in System Settings → Privacy & Security → Accessibility only if you want it to type into other apps. Builds without a Developer ID signature and notarization may be blocked by Gatekeeper.
- **Windows 10 (2004+) or Windows 11, x64:** Extract the whole ZIP and run SilentTyper.exe. A self-contained build doesn’t need a separate .NET installation. Run it without elevation; Windows may block keystrokes into elevated apps.
- **Intel Mac and Windows ARM64:** No verified packages. Follow the release notes for signing status and compare SHA-256 checksums before installing.

## Development

Install the .NET SDK pinned in `app/global.json`; macOS also needs Xcode Command Line Tools. From this repository, run `bash app/Build-Mac.command` on Apple Silicon or `pwsh -File app/Build-Windows.ps1` on Windows. See the [build and release guide](docs/releasing.md), [changelog](CHANGELOG.md), and [security and privacy notes](SECURITY.md).

**License:** No project-wide license was found in the current source. No new license has been selected. Third-party license notices, including Geist’s SIL Open Font License, remain in the source and packages.
