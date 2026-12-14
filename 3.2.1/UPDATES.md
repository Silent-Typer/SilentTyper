# SilentTyper updates

## For users

Install a build with the updater once. Older builds cannot discover this first update. From 3.2.1 onward, SilentTyper checks when the app launches and after a typing session completes, stops or faults with a prepared schedule. A pause, local preview or cancelled countdown does not trigger a check. Overlapping requests are combined, with one follow-up check for sessions that end during an existing request.

When **Update…** appears, click it and choose **Download**. Your default browser opens the matching ZIP on GitHub. Quit SilentTyper, extract the archive and replace the app in Applications. On Windows extract into a new folder and run SilentTyper.exe. Installation stays manual. The app never runs downloaded code or asks for GitHub credentials.

**Settings → About** shows the installed version, the most recent result, a manual check and the automatic-check preference. Automatic checks default to on, including in private mode. GitHub receives an ordinary HTTPS request for the public README, including the network address and timing. No draft, clipboard, app destination, settings or session statistics are sent. Errors stay in Settings and do not interrupt typing.

## For the publisher

The update source is the [root README on main](https://github.com/Silent-Typer/SilentTyper/blob/main/README.md). The updater reads relative Markdown links using the existing ZIP naming convention. It picks the highest three-part numeric version separately for each platform. Tags, prereleases and GitHub Releases alone do not trigger it. No token, manifest or background service is needed.

1. Publish the tested ZIP under its version folder on the public main branch. For 3.2.1 the Mac path is `3.2.1/Downloads/SilentTyper-3.2.1-osx-arm64.zip`.
2. Edit the public README in place. Keep the live Windows download and previous releases. Use these lines for the current packages, updating each version only when that platform has a build.

```markdown
[Download for Apple Silicon](3.2.1/Downloads/SilentTyper-3.2.1-osx-arm64.zip)
[Download for Windows x64](3.1.11/Downloads/SilentTyper-3.1.11-win-x64.zip)
```

3. Check both downloads in a signed-out browser. Allow for GitHub caching, then use Check now from a previous updater-enabled build. Avoid links to unpublished versions anywhere in the root README, even examples.
4. Never overwrite an existing version to deliver a change. Publish a higher number. For public Mac distribution, sign with Developer ID and notarize the release.

The local checkout and public main branch have different histories and different configured repository names. Reconcile them before publishing. Avoid replacing the remote README wholesale or force-pushing. This build has not been pushed.
