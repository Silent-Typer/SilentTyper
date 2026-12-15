# Release process

Use a full clone for archive recovery. For a lightweight checkout of only the current code, run `git clone --depth 1 https://github.com/Silent-Typer/SilentTyper.git`.

The repository builds Apple Silicon and Windows x64. ZIPs are for first installation. In-app updates use versioned tar.gz files and the SHA-256 digest from the public GitHub Releases API. The two formats must contain the same files. Until a stable release exists, the app checks the historical v3.2.3 snapshot for version information only.

## Prepare the current build

1. Choose a higher stable MAJOR.MINOR.PATCH for changes to an existing public release. Update VERSION, CHANGELOG.md and the source version shown in README.md together. Do not tag unreleased work without maintainer authorization.
2. Review the change and pass the native Mac, Windows and quality checks on main. Start with a clean, up-to-date checkout and confirm the tag does not exist locally or remotely.
3. After authorization, create and push just the new tag.

~~~sh
git switch main
git pull --ff-only
version="$(cat VERSION)"
git tag -a "v$version" -m "Silent Typer $version"
git push origin "refs/tags/v$version"
~~~

CI checks the tag against VERSION, tests both packaged apps, simulates update staging and compares the files. It prepares a **draft** with notes from the changelog and five assets. A duplicate release fails instead of replacing assets. If a draft is incomplete, keep it unpublished and investigate. Never reuse a published tag.

| Asset | Purpose |
| --- | --- |
| SilentTyper-macOS-arm64.zip | Apple Silicon installation |
| SilentTyper-Windows-x64.zip | Windows installation |
| SilentTyper-VERSION-osx-arm64.tar.gz | Mac update |
| SilentTyper-VERSION-win-x64.tar.gz | Windows update |
| SHA256SUMS | Hashes for the four archives |

## Before publication

A maintainer must verify the tagged commit, permission to distribute, third-party notices, signatures, checksum file, archive layout and startup on each platform. Test an upgrade from an older installation and a failed update. Test private mode and Accessibility with sample text. CI currently uses an ad-hoc signature on Mac and produces unsigned Windows files. Obtain Developer ID signing and notarization for trusted Mac distribution and a trusted Windows signature for publisher identification. Sign before packaging both formats and recalculate checksums. Keep private keys outside the repository.

Only after explicit publication approval should a maintainer review the draft in GitHub Releases and choose **Publish release** as the latest stable build. A draft is invisible to the updater. No workflow publishes automatically.

Run `python3 tools/release.py verify --activate` once after the first stable publication. The command downloads all four assets through the stable public URLs and validates both GitHub digests and SHA256SUMS before changing the local README buttons. Review and commit the README change. Subsequent releases reuse the same URLs. Run `python3 tools/release.py verify` after each publication. Use Settings → About → Check now on an older client to confirm the prompt. Users on versions through 3.2.3 need one manual installation.

## Historical packages

[Archive records](history.md) map packages to their recorded commits. Use `python3 tools/archive.py 3.2.3` in a full clone with the v3.2.3 tag to export the original ZIPs and checksums locally. This command does not change Git or GitHub. Review the archived binaries, embedded metadata, license terms and native startup before considering redistribution. Some builds have no native test record. Do not infer release dates or claim an imported folder was built at its first commit.

Only after separate authorization for an audited historical release, select the recorded commit for its original tag. Verify an existing tag points to the intended commit. Create a draft with the original filenames and historical context. Never mark an archive as latest, replace existing assets, or upload an unverified historical build.
