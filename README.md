# SilentTyper

SilentTyper types a plain-text draft into the field you focus. You can preview the entire session locally before sending any keys.

**[Download 3.2.3 for Apple Silicon](3.2.3/Downloads/SilentTyper-3.2.3-osx-arm64.zip)** · [Windows x64 3.1.11](3.1.11/Downloads/SilentTyper-3.1.11-win-x64.zip) · [Source](3.2.3/Source/) · [Verification and limitations](3.2.3/Verification.md)

## Install on macOS 14 or later

1. Quit older copies. Unzip the Mac download and move SilentTyper.app to Applications.
2. This development build is ad-hoc signed and unnotarized. Gatekeeper may block it. Verify its origin before opening it.
3. Try a sample and Preview. To type outside the app, enable the installed copy in System Settings → Privacy & Security → Accessibility.
4. Check Settings → Shortcuts for your global Stop key. Click Start and focus a blank practice document before the countdown ends. Compare recorded progress with the actual document before resuming.

[Usage guide](3.2.3/Mac/HOW-TO-USE.txt) · [Changelog](3.2.3/CHANGELOG.md) · [Build instructions](3.2.3/README.txt)

## Updates

SilentTyper 3.2.1 and later check the public [GitHub README](https://github.com/Silent-Typer/SilentTyper) at launch and when typing ends. Choose Settings → About to check manually or turn automatic checks off. Starting with 3.2.2, choose **Not now** or **Download** when a newer version appears. Each download requires your approval. To install it, quit the old copy and replace it with the extracted app.

[Publishing instructions](3.2.3/UPDATES.md)

## Previous releases

Previous Apple Silicon builds include [3.2.2](3.2.2/), [3.2.1](3.2.1/) and [3.2.0](3.2.0/).

[3.1.9](3.1.9/) includes both platform packages. [3.1.8](3.1.8/Downloads/) includes both platforms. Earlier builds are available for [Mac 3.1.6](3.1.6/Downloads/) and [Windows 3.1.7](3.1.7/Downloads/). Both platforms are also available in [3.1.2](3.1.2/Downloads/) and [3.1.1](3.1.1/Downloads/).

## Preparing a new version

Create the next numbered folder and copy the Source folder into it before
making changes. Run each platform's build script from the new source tree.
The scripts use the enclosing version number and place the apps in Mac and
Windows and the ZIPs in Downloads. Update the current release links above
when the new version is ready.
