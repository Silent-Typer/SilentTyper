# Build and release Silent Typer

## Source layout
`app/src` holds one copy of the app, shared engine/UI, and the two platform implementations. `app/tests` and `app/packaging` contain tests and platform metadata. A Windows-specific NuGet lock is selected only where the checked-in Mac and Windows lock contents differed. `artifacts/` is ignored and never belongs in a commit.

## Verify locally
1. Install the SDK pinned in `app/global.json`. On Apple Silicon, also install the Xcode Command Line Tools and run `SILENTTYPER_SIGN_IDENTITY=- bash app/Build-Mac.command` for an ad-hoc test build. On Windows x64, run `pwsh -File app/Build-Windows.ps1`. Builds emit files under `artifacts/<version>/`; use a fresh checkout or move previous build output out of the way before rebuilding.
2. Test a clean install and normal launch on both platforms, then preview and type into a disposable text file. Confirm the stop shortcut, target-change guard, and recovery. macOS packages require Accessibility for actual keystrokes; launch smoke checks do not need that permission. Confirm signatures on both packaged executables and document any OS warning.
3. Review the private-history and release-asset privacy audit, third-party attribution, and project license before anything is made public. If the original history is unsuitable for public exposure, create a separate, reviewed public repository rather than flipping its visibility. Update the app’s GitHub origin and README links if the destination changes. Do not release historical archives that did not pass review.

## Prepare a release after owner approval
1. Set the intended semver in `VERSION` and the app project’s `<Version>`; update the README source version and changelog. Neither this branch nor existing verified artifacts represent a newly published release.
2. After review, put the workflow on the authorized repository’s default branch. Set up a restricted `release-draft` environment with required reviewers where available. Keep default workflow permissions read-only.
3. Create/push an authorized **new** tag `vX.Y.Z` against the exact reviewed commit. Do not move or replace existing tags or release assets. Run **Build and prepare a release** manually on that tag, enter the same tag, and enable **Prepare a draft**. A normal branch run only validates and uploads Actions artifacts.
4. Both platform jobs must pass before a draft is created. The workflow uploads the two stable ZIP filenames and `SHA256SUMS.txt`, and generates release notes from GitHub. Open the draft, review the notes and assets, verify clean downloads and checksums, and record signing/notarization. Only the owner’s explicit publish action makes the draft public; set the release as latest when publishing a verified stable version. The stable README download links then follow the latest release without changing filenames.
5. Older installations that only read versioned README paths may need one manual upgrade when switching to GitHub Releases. New builds check the latest stable release for the correct platform and use the legacy README feed only before a first release is available.

Intel Mac and Windows ARM64 packages are intentionally not advertised. The current native Mac code hardcodes Apple Silicon; do not enable an extra architecture without compiling and testing it.
