using SilentTyper.Core;

namespace SilentTyper.App.Services;

internal static class HotkeyGestureParser
{
    internal static bool TryParse(string text, out HotkeyGesture gesture, out string error)
    {
        gesture = HotkeyGesture.StartDefault;
        error = string.Empty;
        var pieces = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pieces.Length < 2)
        {
            error = "Use at least one modifier and a key, for example Ctrl+Alt+F9.";
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        for (var index = 0; index < pieces.Length - 1; index++)
        {
            switch (pieces[index].ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL": modifiers |= HotkeyModifiers.Control; break;
                case "ALT":
                case "OPTION": modifiers |= HotkeyModifiers.Alt; break;
                case "SHIFT": modifiers |= HotkeyModifiers.Shift; break;
                case "WIN":
                case "WINDOWS":
                case "CMD":
                case "COMMAND": modifiers |= HotkeyModifiers.Windows; break;
                default:
                    error = $"Unknown modifier: {pieces[index]}.";
                    return false;
            }
        }

        gesture = new HotkeyGesture(modifiers, pieces[^1].ToUpperInvariant());
        return true;
    }
}
