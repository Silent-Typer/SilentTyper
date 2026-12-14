using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.Core;
using SilentTyper.Platform.MacOS;

namespace SilentTyper.Platform.MacOS.Tests;

[TestClass]
public sealed class MacOSPlatformTests
{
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
