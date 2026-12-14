# SilentTyper

SilentTyper types a plain-text draft into the field you focus. You can preview the entire session locally before sending any keys.

**[Download 3.2.3 for Apple Silicon](3.2.3/Downloads/SilentTyper-3.2.3-osx-arm64.zip)** · [Windows x64 3.1.11](3.1.11/Downloads/SilentTyper-3.1.11-win-x64.zip) · [Current source](src/) · [GitHub Releases](https://github.com/Silent-Typer/SilentTyper/releases) · [Verification and limitations](3.2.3/Verification.md)

## Install on macOS 14 or later

1. Quit older copies. Unzip the Mac download and move SilentTyper.app to Applications.
2. This development build is ad-hoc signed and unnotarized. Gatekeeper may block it. Verify its origin before opening it.
3. Try a sample and Preview. To type outside the app, enable the installed copy in System Settings → Privacy & Security → Accessibility.
4. Check Settings → Shortcuts for your global Stop key. Click Start and focus a blank practice document before the countdown ends. Compare recorded progress with the actual document before resuming.

[Usage guide](3.2.3/Mac/HOW-TO-USE.txt) · [Changelog](3.2.3/CHANGELOG.md) · [Build instructions](CONTRIBUTING.md)

## Updates

Starting with 3.3.0, SilentTyper checks GitHub Releases on launch and after typing. Choose **Not now** to dismiss an offer, or save your draft and choose **Update → Update and restart**. Only then does the app fetch and verify the package, replace this copy and restart. No browser, GitHub account, Git installation or ZIP handling is needed for subsequent updates. Use **Settings → About** for manual checks or to disable automatic checks.

Install the new updater once from [Releases](https://github.com/Silent-Typer/SilentTyper/releases) when published. Older builds use the original download flow. Use a writable folder for SilentTyper.app or the dedicated SilentTyper Windows folder. Keep personal files outside the installation. GitHub receives a web request, including your IP address, even in private mode when checks are enabled. Drafts and session details stay local.

## Development

The shared source lives in [src](src/). See [developer setup](CONTRIBUTING.md), [agent rules](AGENTS.md), [usage](docs/HOW-TO-USE.txt) and [release instructions](docs/RELEASING.md). Archived downloads are retained below. Find historical source under the matching version in the [pre-migration snapshot](https://github.com/Silent-Typer/SilentTyper/tree/25ac90400413d0303037805a1da7590b1e28dcc7).

## Previous releases

Previous Apple Silicon builds include [3.2.2](3.2.2/), [3.2.1](3.2.1/) and [3.2.0](3.2.0/).

[3.1.9](3.1.9/) includes both platform packages. [3.1.8](3.1.8/Downloads/) includes both platforms. Earlier builds are available for [Mac 3.1.6](3.1.6/Downloads/) and [Windows 3.1.7](3.1.7/Downloads/). Both platforms are also available in [3.1.2](3.1.2/Downloads/) and [3.1.1](3.1.1/Downloads/).
