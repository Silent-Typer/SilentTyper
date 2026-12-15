using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.Core;
using SilentTyper.Platform.MacOS;

namespace SilentTyper.Platform.MacOS.Tests;

[TestClass]
public sealed class MacOSPlatformTests
{
    [TestMethod]
    public void TrustAndPostingAreIndependentAndNeverCached()
    {
        bool trusted = false, posting = false;
        MacOSPermissionService.Access Check() => MacOSPermissionService.CheckAccess(() => trusted, () => posting);
        Assert.AreEqual(MacOSPermissionService.Access.AccessibilityDenied, Check());
        trusted = true;
        Assert.AreEqual(MacOSPermissionService.Access.PostingDenied, Check());
        posting = true;
        Assert.AreEqual(MacOSPermissionService.Access.Granted, Check());
        trusted = false;
        Assert.AreEqual(MacOSPermissionService.Access.PostingOnly, Check());
        trusted = true;
        Assert.AreEqual(MacOSPermissionService.Access.Granted, Check());
        Assert.AreEqual(MacOSPermissionService.Access.CheckFailed,
            MacOSPermissionService.CheckAccess(() => true, () => throw new EntryPointNotFoundException()));
    }

    [TestMethod]
    public void LocateRunningBundleWithoutGuessingFromItsName()
    {
        foreach (var folder in new[] { "/Applications/SilentTyper.app", "/Volumes/Test/SilentTyper.app",
            "/Users/test/Downloads/SilentTyper 2.app", "/private/var/folders/AppTranslocation/x/d/SilentTyper.app" })
            Assert.AreEqual(folder, MacOSPermissionService.BundlePath(folder + "/Contents/MacOS/SilentTyper"));
        Assert.IsNull(MacOSPermissionService.BundlePath("/tmp/SilentTyper"));
    }

    [TestMethod]
    public void RevokedPostingBlocksTheVeryNextAction()
    {
        var injector = new MacOSInputInjector((_, _) => Assert.Fail("Unexpected keyboard event"),
            () => false, () => MacOSPermissionService.Access.PostingDenied);
        var result = injector.Inject(InputAction.Unicode("x"));
        Assert.IsFalse(result.Success);
    }

    [TestMethod]
    public void HeldPhysicalModifierBlocksPosting()
    {
        var injector = new MacOSInputInjector((_, _) => Assert.Fail("Unexpected keyboard event"), () => true);
        Assert.IsFalse(injector.Inject(new InputAction(InputActionKind.UnicodeText, "a", 1)).Success);
    }

    [TestMethod]
    public void RejectSecureAndWarnAboutUnverifiedOrSelectedFields()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            MacOSForegroundTargetService.Classify("AXTextField", "AXSecureTextField", false));
        Assert.IsNotNull(MacOSForegroundTargetService.Classify("AXGroup", null, false));
        Assert.IsNotNull(MacOSForegroundTargetService.Classify("AXTextArea", null, true));
        Assert.IsNull(MacOSForegroundTargetService.Classify("AXTextArea", null, false));
    }

    [TestMethod]
    public void CapitalizedSentencesReleaseSyntheticShiftOnEveryKeyUp()
    {
        if (!OperatingSystem.IsMacOS()) Assert.Inconclusive("Requires CoreGraphics.");
        var flags = new List<ulong>();
        var injector = new MacOSInputInjector((_, e) =>
        {
            Assert.AreEqual(MacOSInputInjector.EventMarker,
                NativeMethods.CGEventGetIntegerValueField(e, NativeMethods.CgEventSourceUserData));
            flags.Add(NativeMethods.CGEventGetFlags(e));
        }, () => false, () => MacOSPermissionService.Access.Granted);
        foreach (var c in "First sentence. Another one! Third?")
        {
            Assert.IsTrue(injector.Inject(new InputAction(InputActionKind.UnicodeText, c.ToString(), 1)).Success);
            Assert.AreEqual(char.IsUpper(c) || c is '!' or '?' ? NativeMethods.CgEventFlagMaskShift : 0UL, flags[^2]);
            Assert.AreEqual(0UL, flags[^1]);
        }
    }

    [TestMethod]
    public void NativeShortcutHandlerLoadsOnMac()
    {
        if (!OperatingSystem.IsMacOS()) Assert.Inconclusive("Requires macOS Carbon.");
        using var service = new MacOSGlobalHotkeyService();
        Assert.IsTrue(service.HandlerInstalled);
    }

    [TestMethod]
    public void HotkeyValidationRejectsDuplicatesAndMissingModifiers()
    {
        var duplicate = new Dictionary<HotkeyCommand, HotkeyGesture>
        {
            [HotkeyCommand.StartOrResume] = HotkeyGesture.StartDefault,
            [HotkeyCommand.Resume] = HotkeyGesture.ResumeDefault,
            [HotkeyCommand.Pause] = HotkeyGesture.StartDefault,
            [HotkeyCommand.EmergencyStop] = HotkeyGesture.StopDefault
        };
        Assert.IsFalse(MacOSGlobalHotkeyService.Validate(duplicate, out _));

        duplicate[HotkeyCommand.Pause] = new HotkeyGesture(HotkeyModifiers.None, "F10");
        Assert.IsFalse(MacOSGlobalHotkeyService.Validate(duplicate, out _));
    }

    [TestMethod]
    [DataRow("F1", 122u)]
    [DataRow("F9", 101u)]
    [DataRow("F12", 111u)]
    [DataRow("A", 0u)]
    [DataRow("9", 25u)]
    public void SupportedHotkeyNamesMapToAppleVirtualKeys(string key, uint expected)
    {
        Assert.IsTrue(MacOSGlobalHotkeyService.TryGetKeyCode(key, out var actual));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void WindowsModifierUsesCommandBitOnMacOS()
    {
        var modifiers = MacOSGlobalHotkeyService.ToCarbonModifiers(
            HotkeyModifiers.Windows | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Control);

        Assert.AreEqual((uint)((1 << 8) | (1 << 9) | (1 << 11) | (1 << 12)), modifiers);
    }

    [TestMethod]
    public void GestureCanUseMacDisplayNameWithoutChangingWindowsName()
    {
        var gesture = new HotkeyGesture(HotkeyModifiers.Windows | HotkeyModifiers.Shift, "F9");

        Assert.AreEqual("Shift+Cmd+F9", gesture.ToDisplayString(useMacNames: true));
        Assert.AreEqual("Shift+Win+F9", gesture.ToDisplayString(useMacNames: false));
    }
}
