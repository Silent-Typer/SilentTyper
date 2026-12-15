# Typing on a Mac

## Choose one copy

1. Save drafts, including private text you want to keep. In **Help → Diagnostics**, note the running location. **Show in Finder** selects that exact bundle. Quit all copies, including the menu bar app.
2. Use a verified release in **Applications** named **SilentTyper.app**. Avoid launching from Downloads, a mounted disk image, an archive, a temporary location or a backup. If replacing a copy, compare versions first. Keep a backup outside Applications in a ZIP until the new copy works. Leave Application Support and preferences alone.
3. Launch from Applications. If the Dock points to an older copy, remove that shortcut and pin the running app again. If the location warning persists, check the path in Diagnostics. A randomized AppTranslocation path means macOS launched an isolated copy. Quit and install a verified app in Applications using Finder. Respect Gatekeeper warnings.

## Allow typing

Use **Open Accessibility Settings**. SilentTyper uses Accessibility to check the destination, send your text and detect interruptions. Preview stays in the app. Permission does not upload drafts. See [privacy and local recovery](../SECURITY.md).

In **System Settings → Privacy & Security → Accessibility**, enable the installed copy. Use the **+** button to select it from Applications if missing. For duplicates, use Finder to confirm which copies you still use. Select only obsolete SilentTyper entries and use **−**. If the rows are indistinguishable and you want to rebuild just those grants, quit SilentTyper, remove only the SilentTyper rows you recognize, then add the installed app with **+**. Removing a row revokes access. It leaves documents and app files intact.

Return to SilentTyper. The warning clears when macOS reports both Accessibility trust and permission to post events. **Check Again** never requests access. If posting stays blocked, save your draft and try **Restart SilentTyper**. macOS does not tell the app whether restarting will help. If checks are unavailable, quit and reopen from Applications. An enabled switch alone cannot verify the running signature or delivery to a particular field.

## Verify safely

Use a disposable account, a short sample and an empty, unsaved TextEdit document. Check the displayed Stop shortcut before starting. Preview locally, then start and focus the empty document during the countdown. Check pause, resume and emergency stop. Revoke access while idle and during a test countdown. Confirm the warning returns, the countdown cancels and no keys arrive. Re-enable, switch back and repeat after a normal quit and launch.

For development, rename the extracted app **SilentTyper Dev.app** before moving it to Applications. Use the **SilentTyper Dev** entry. Its separate data folder starts empty. Your release data remains under **Library → Application Support → SilentTyper** in your home folder. Ad-hoc rebuilds can require a new grant. Quit the release before testing. Never replace a release with this build.

For release testing, repeat after an approved upgrade. Confirm the version, saved sample and permissions. Look for a hidden sibling folder named `.SilentTyper-…` containing **Previous**. If launch fails after the system accepted the open request, quit all copies, set the failed app aside and restore **Previous** as **SilentTyper.app** in Applications. Check the version and access again.
