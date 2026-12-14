# SilentTyper 3.2.1 verification

- The Mac build ran 105 passing offline tests across core (56), Mac (12) and shared workflow/settings (37). The latter project excludes native User32 tests on Mac.
- One additional opt-in integration test used the actual application update client with no authentication. It found the public 3.1.11 Mac ZIP and verified the download endpoint with an HTTP HEAD request. Installed 3.2.1 correctly compares higher. A newer release was simulated in tests. The new release has not been published to GitHub.
- To run the live check from Source/Mac, use `dotnet test tests/SilentTyper.Platform.Windows.Tests -p:LiveUpdates=true --filter PublicGitHubDownloadExists`.
- The rendered About tab was inspected. The UI harness passed 964 speed/style layouts. Windows x64 cross-compiled with no warnings or errors. No Windows package was published or run.
- The Apple Silicon ZIP passed strict signature, archive validation and an isolated five-second launch. The build uses an ad-hoc signature and has no notarization. Live external typing was not tested. The update workflow does not require Accessibility permission.
- The browser handles ZIP downloads. No automatic installer, package signature verification by the updater, or silent replacement is included.

SHA-256 for SilentTyper-3.2.1-osx-arm64.zip

`a488be82c1496edd088fed80df87e6c7c0c95ef393ebe392280e70feaf52f706`
