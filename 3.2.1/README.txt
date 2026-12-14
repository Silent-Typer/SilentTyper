SilentTyper 3.2.1

See Mac/HOW-TO-USE.txt for installation, permissions, recovery and shortcuts.
See Verification.md for test coverage and outstanding release checks.

The application uses C#, Avalonia 12.1 and .NET 10. The macOS build requires
Apple Silicon and Xcode Command Line Tools to compile the AppKit panel.
The versioned source trees share the same application, platform and test code.

From Source/Mac, run these commands with the .NET 10.0.302 SDK available.

  dotnet test tests/SilentTyper.Core.Tests -c Release
  dotnet test tests/SilentTyper.Platform.MacOS.Tests -c Release
  dotnet test tests/SilentTyper.Platform.Windows.Tests -c Release
  SILENTTYPER_TEST_TIMERS=1 dotnet run --project tests/Glacier.Smoke -c Release

Build-Mac.command refuses to overwrite an existing bundle or archive.
Use an unused version for local builds. For example, from Source/Mac run

  SILENTTYPER_SIGN_IDENTITY=- bash Build-Mac.command 3.2.2

The dash requests ad-hoc signing. The script tests a newly extracted copy
with isolated settings. Distribution under a Developer ID requires separate
hardened-runtime signing, notarization and verification.

For Windows, run Source/Windows/Build-Windows.ps1 on a Windows x64 host.
The prebuilt Windows download remains at 3.1.11.

See UPDATES.md for the public GitHub update workflow.
