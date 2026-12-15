<p align="center"><img src="src/Shared-UI/Assets/SilentTyper.png" width="82" alt=""></p>

# Silent Typer

Preview a draft, choose a pace, and type it into the text field you focus. Pause, resume or stop from the keyboard.

**Current source · 3.3.0**  ·  [View source](src/)  ·  [Previous versions](docs/history.md)  ·  [Changelog](CHANGELOG.md)

## Downloads

<!-- downloads -->

[![Download for macOS](docs/mac.svg)](https://raw.githubusercontent.com/Silent-Typer/SilentTyper/v3.2.3/3.2.3/Downloads/SilentTyper-3.2.3-osx-arm64.zip)  [![Download for Windows](docs/windows.svg)](https://raw.githubusercontent.com/Silent-Typer/SilentTyper/v3.2.3/3.1.11/Downloads/SilentTyper-3.1.11-win-x64.zip)

**Archived downloads** · Mac 3.2.3 passed a launch check. Windows 3.1.11 was cross-built and lacks a native launch test. Neither is the 3.3.0 build. [Verify checksums](docs/archive.sha256) · [GitHub Releases](https://github.com/Silent-Typer/SilentTyper/releases)

<!-- /downloads -->

For a first install, choose the ZIP for your platform. The source archives on GitHub contain code. The versioned `.tar.gz` packages on future releases are for the in-app updater.

Before opening a ZIP, compare its SHA-256 hash with the matching filename in the checksums linked above. From the download folder, replace `FILE.zip` with the downloaded filename.

- macOS Terminal — `shasum -a 256 "FILE.zip"`
- Windows PowerShell — `Get-FileHash -Algorithm SHA256 -LiteralPath ".\FILE.zip"`

If the hash differs, stop and discard the file.

## Install

- **Apple Silicon · macOS 14+** — Quit older copies. Install a verified release as `/Applications/SilentTyper.app`. Open it from Applications. Use **Open Accessibility Settings** and enable the copy shown by **Show in Finder**. Preview works without access. [Multiple entries or typing still blocked?](docs/mac-access.md)

  Development ZIPs use a separate identity. Rename the extracted bundle to `SilentTyper Dev.app` before moving it to Applications. CI builds are ad-hoc signed and unnotarized. Keep them separate from the release and respect macOS security warnings.
- **Windows x64 · Windows 10 build 19041+** — Extract the entire ZIP to a writable folder. Keep the files together and open SilentTyper.exe. Use a destination app running at the same privilege level.

## First session

Paste a draft or open a text file. Choose a typing style and speed, then use **Preview** to rehearse locally. Check your Stop shortcut. Click **Start** and focus an empty practice document before the countdown ends.

Draft restoration is optional. Save your draft before updating.

## Updates

Mac development builds and older Mac builds without publisher verification need a manual installation of a trusted release. Versions through 3.2.3 also need a manual ZIP installation to switch to the new updater. Wait for a stable 3.3.0 or newer release, quit the old copy and install the new ZIP using the steps above. Keep the original app or folder name and use a writable location.

In 3.3.0, **Settings → About** controls checks at startup and after typing. **Check now** works even when automatic checks are off. Until the first stable release, the app may report that your build is newer than the archived version. Choose **Not now** to hide that version’s prompt until relaunch, or **Update** followed by **Update and restart** to approve one download. If verification fails, check again from About.

[User guide](docs/HOW-TO-USE.txt) · [Security and privacy](SECURITY.md)

## Build from source

Use the .NET SDK pinned in [global.json](global.json) and Python 3.10+. On Apple Silicon, install Xcode Command Line Tools and run `SILENTTYPER_SIGN_IDENTITY=- bash Build-Mac.command`. On Windows x64, run `./Build-Windows.ps1` in PowerShell 7. Both commands run tests and write builds under `artifacts/`.

[Development guide](CONTRIBUTING.md) · [Release process](docs/RELEASING.md)

## License

No project license has been granted in this repository. Bundled [Geist](src/Shared-UI/Assets/Geist/Geist-OFL.txt) and [JetBrains Mono](src/Shared-UI/Assets/Fonts/OFL.txt) retain their own licenses.
