using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Runtime.InteropServices;
using SilentTyper.Core;
using SilentTyper.Platform.Windows;

namespace SilentTyper.Platform.Windows.Tests;

[TestClass]
public sealed class WindowsPlatformTests
{
    [TestMethod]
    public void NativeInputStructureMatchesWindowsX64Layout()
    {
        Assert.AreEqual(40, Marshal.SizeOf<NativeMethods.Input>());
        Assert.AreEqual(8, Marshal.OffsetOf<NativeMethods.Input>(nameof(NativeMethods.Input.Union)).ToInt32());
        Assert.AreEqual(4, Marshal.OffsetOf<NativeMethods.KeyboardInput>(nameof(NativeMethods.KeyboardInput.Flags)).ToInt32());
        Assert.AreEqual(16, Marshal.OffsetOf<NativeMethods.KeyboardInput>(nameof(NativeMethods.KeyboardInput.ExtraInfo)).ToInt32());
    }

    [TestMethod]
    public void UnicodeInputPairsEveryUtf16CodeUnit()
    {
        var inputs = WindowsInputInjector.BuildInputs(InputAction.Unicode("🙂"));

        Assert.AreEqual(4, inputs.Length);
        Assert.IsTrue(inputs.All(input => input.Union.Keyboard.ExtraInfo == NativeMethods.MessageExtraInfoMarker));
    }

    [TestMethod]
    public void PrintableAsciiUsesLayoutAwareScanCodes()
    {
        var inputs = WindowsInputInjector.BuildInputs(InputAction.Unicode("a"));

        Assert.IsTrue(inputs.Length is 2 or 4);
        Assert.IsTrue(inputs.All(input =>
            (input.Union.Keyboard.Flags & NativeMethods.KeyEventUnicode) == 0));
        Assert.IsTrue(inputs.All(input =>
            input.Union.Keyboard.ExtraInfo == NativeMethods.MessageExtraInfoMarker));
        Assert.IsTrue(inputs.Any(input => input.Union.Keyboard.ScanCode != 0));
        Assert.IsTrue(inputs.Any(input =>
            (input.Union.Keyboard.Flags & NativeMethods.KeyEventScanCode) != 0));
    }

    [TestMethod]
    public void ShiftedAsciiKeepsModifierAroundTheCharacter()
    {
        var inputs = WindowsInputInjector.BuildInputs(InputAction.Unicode("!"));

        Assert.AreEqual(4, inputs.Length);
        Assert.AreEqual((ushort)0x10, inputs[0].Union.Keyboard.VirtualKey);
        Assert.AreEqual(0u, inputs[0].Union.Keyboard.Flags);
        Assert.AreNotEqual((ushort)0, inputs[1].Union.Keyboard.ScanCode);
        Assert.IsTrue((inputs[1].Union.Keyboard.Flags & NativeMethods.KeyEventScanCode) != 0);
        Assert.AreEqual(NativeMethods.KeyEventKeyUp, inputs[^1].Union.Keyboard.Flags);
        Assert.AreEqual((ushort)0x10, inputs[^1].Union.Keyboard.VirtualKey);
    }

    [TestMethod]
    public void VirtualKeyActionsContainDownAndUp()
    {
        var inputs = WindowsInputInjector.BuildInputs(InputAction.Enter);

        Assert.AreEqual(2, inputs.Length);
        Assert.AreEqual((ushort)0x0D, inputs[0].Union.Keyboard.VirtualKey);
        Assert.AreEqual(0u, inputs[0].Union.Keyboard.Flags);
        Assert.AreEqual(NativeMethods.KeyEventKeyUp, inputs[1].Union.Keyboard.Flags);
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
        Assert.IsFalse(WindowsGlobalHotkeyService.Validate(duplicate, out _));

        duplicate[HotkeyCommand.Pause] = new HotkeyGesture(HotkeyModifiers.None, "F10");
        Assert.IsFalse(WindowsGlobalHotkeyService.Validate(duplicate, out _));
    }

    [TestMethod]
    [DataRow("F1", 0x70u)]
    [DataRow("F24", 0x87u)]
    [DataRow("A", 0x41u)]
    [DataRow("9", 0x39u)]
    public void SupportedHotkeyNamesMapToVirtualKeys(string key, uint expected)
    {
        Assert.IsTrue(WindowsGlobalHotkeyService.TryGetVirtualKey(key, out var actual));
        Assert.AreEqual(expected, actual);
    }
}
