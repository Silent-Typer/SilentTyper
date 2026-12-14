using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Interactivity;
using SilentTyper.App.ViewModels;
using SilentTyper.Core;

namespace SilentTyper.App.Views;

public sealed partial class MainWindow
{
    private Border? _panel;
    private Button? _trigger;
    private Button? _recorder;
    private string? _recording
    {
        get => _recorder?.Tag as string;
        set
        {
            _recorder?.Classes.Remove("recording");
            _recorder = value is null ? null : SettingsPanel.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => Equals(b.Tag, value));
            _recorder?.Classes.Add("recording");
        }
    }

    private void RefreshSelection()
    {
        if (_panel != StylePanel && _panel != SpeedPanel) return;
        foreach (var button in _panel.GetVisualDescendants().OfType<Button>())
        {
            if (button.Tag is not string tag) continue;
            if (!button.Classes.Contains("choice") && !button.Classes.Contains("pace")) continue;
            var selected = tag == Model.SelectedPreset || (int.TryParse(tag, out var wpm) && Model.WordsPerMinute == wpm);
            button.Classes.Set("chosen", selected);
        }
    }
    private MainWindowViewModel Model => (MainWindowViewModel)DataContext!;

    private void MenuClick(object? sender, RoutedEventArgs e)
    {
        if (!Model.IsEditable) return;
        if (sender == SettingsButton) { OpenSettings(2); return; }
        if (sender == OptionsButton) { OpenSettings(); return; }
        if (sender == DiagnosticsButton) { OpenSettings(4); return; }
        if (sender is Button { Tag: string id } && Model.IsEditable)
            TogglePanel(this.FindControl<Border>(id + "Panel")!);
    }

    private void TogglePanel(Border panel)
    {
        var hide = panel == _panel;
        CloseMenu();
        if (hide) return;
        _panel = panel;
        _trigger = this.FindControl<Button>(panel.Name!.Replace("Panel", "Button"));
        _trigger?.Classes.Add("current");
#if MACOS
        panel.Classes.Set("open", !SilentTyper.Platform.MacOS.SessionPanel.ReduceMotion);
#else
        panel.Classes.Add("open");
#endif
        panel.IsVisible = Shield.IsVisible = true;
        Model.EditingShortcuts = panel == SettingsPanel;
        if (panel == ProfilesPanel) Model.ResetProfileAction();
        if (panel == DiagnosticsPanel) Model.RunDiagnostics();
        if (panel == PreviewPanel) Model.PreviewCommand.Execute(null);
        if (panel == EditPanel) SearchField.Focus();
        if (panel == SpeedPanel) SpeedSlider.Focus();
        if (panel == LaunchPanel && Model.IsCustomDelay) FocusDelayField();
        RefreshSelection();
    }

    private void CloseMenu()
    {
        if (_panel is null) return;
        if (_panel == PreviewPanel) Model.DismissPreviewCommand.Execute(null);
        if (_panel == SettingsPanel) Model.RevertHotkeysCommand.Execute(null);
        Model.EditingShortcuts = false;
        _recording = null;
        _panel.Classes.Remove("open");
        _panel.IsVisible = Shield.IsVisible = false;
        _trigger?.Classes.Remove("current");
        _trigger = null;
        _panel = null;
        if (Model.IsEditable && IsActive) DraftEditor.Focus();
    }

    private void SaveProfile(object? sender, RoutedEventArgs e) => Model.SaveProfile(false);
    private void UpdateProfile(object? sender, RoutedEventArgs e) => Model.SaveProfile(true);
    private void ApplyProfile(object? sender, RoutedEventArgs e) => Model.ApplyProfile();
    private void DeleteProfile(object? sender, RoutedEventArgs e) => Model.DeleteProfile();
    private void RunChecks(object? sender, RoutedEventArgs e) => Model.RunDiagnostics();
    private void RecoverDraft(object? sender, RoutedEventArgs e) => Model.RecoverRemaining();
    private void CopyOriginal(object? sender, RoutedEventArgs e) => CopyText(Model.OriginalDraft);
    private void CopyDraft(object? sender, RoutedEventArgs e) => CopyText(Model.SourceText);
    private void KeepDraft(object? sender, RoutedEventArgs e) => Model.ResetCommand.Execute(null);
    private void UseTestDraft(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        Model.ImportDraft("First sentence. Another one! Third? Café 👋");
    }

    private void Dismiss(object? sender, RoutedEventArgs e)
    {
        if (_settings != null) _settings.Close();
        else CloseMenu();
    }
    private void Outside(object? sender, PointerPressedEventArgs e) => CloseMenu();

    private void PasteClick(object? sender, RoutedEventArgs e)
    {
        if (!Model.IsEditable || !Model.IsDraftEmpty) return;
        DraftEditor.Focus();
        Append(sender, e);
    }

    private void DelayChoiceChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_panel is not null && _panel == LaunchPanel && DelayPresets.SelectedIndex == 3)
            FocusDelayField();
    }

    private void FocusDelayField()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_panel != LaunchPanel || !Model.IsCustomDelay) return;
            DelayField.Focus();
            DelayField.SelectAll();
        });
    }

    private void Begin(object? sender, RoutedEventArgs e)
    {
        if (Model.InvalidDelay)
        {
            DelayField.Focus();
            return;
        }
        CloseMenu();
        if (Model.PrimaryCommand.CanExecute(null)) Model.PrimaryCommand.Execute(null);
    }

    private void SetPreset(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name }) Model.SelectedPreset = name;
        CloseMenu();
    }

    private void StepValue(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Parent: Grid grid, Tag: string step }) return;
        var field = grid.Children.OfType<NumericUpDown>().Single();
        var next = (field.Value ?? field.Minimum) + (step == "1" ? 1 : -1);
        field.SetCurrentValue(NumericUpDown.ValueProperty, (decimal?)Math.Clamp(next, field.Minimum, field.Maximum));
    }

    private void SetSpeed(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string speed } && int.TryParse(speed, out var wpm))
            Model.WordsPerMinute = wpm;
    }

    private void SaveKeys(object? sender, RoutedEventArgs e)
    {
        _recording = null;
        Model.ApplyHotkeysCommand.Execute(null);
        if (Model.HotkeysAvailable && !Model.HotkeyChangesPending) _settings?.Close();
    }

    private void UndoKeys(object? sender, RoutedEventArgs e)
    {
        _recording = null;
        Model.RevertHotkeysCommand.Execute(null);
        _settings?.Close();
    }

    private void LaptopKeys(object? sender, RoutedEventArgs e)
    {
        _recording = null;
        Model.StartHotkey = "Control+Option+S";
        Model.PauseHotkey = "Control+Option+P";
        Model.ResumeHotkey = "Control+Option+R";
        Model.StopHotkey = "Control+Option+X";
    }

    private void Defaults(object? sender, RoutedEventArgs e)
    {
        _recording = null;
        Model.StartHotkey = HotkeyGesture.StartDefault.ToString();
        Model.ResumeHotkey = HotkeyGesture.ResumeDefault.ToString();
        Model.PauseHotkey = HotkeyGesture.PauseDefault.ToString();
        Model.StopHotkey = HotkeyGesture.StopDefault.ToString();
    }

    private void Record(object? sender, RoutedEventArgs e)
    {
        _recording = (sender as Button)?.Tag as string;
        Model.ReportShortcut($"Press a new shortcut for {_recording}. Esc cancels.");
    }

    private void Capture(KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            _recording = null;
            Model.ReportShortcut("Recording cancelled.");
            return;
        }
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var modifiers = HotkeyModifiers.None;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) modifiers |= HotkeyModifiers.Control;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) modifiers |= HotkeyModifiers.Alt;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) modifiers |= HotkeyModifiers.Shift;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) modifiers |= HotkeyModifiers.Windows;
        if (modifiers == HotkeyModifiers.None)
        {
            Model.ReportShortcut(OperatingSystem.IsMacOS() ? "Include Control, Option, Shift or Command." : "Include Ctrl, Alt, Shift or Windows with the key.");
            return;
        }
        var key = e.Key is >= Key.D0 and <= Key.D9 ? e.Key.ToString()[1..] : e.Key.ToString().ToUpperInvariant();
        var gesture = new HotkeyGesture(modifiers, key).ToString();
        switch (_recording)
        {
            case "Start": Model.StartHotkey = gesture; break;
            case "Resume": Model.ResumeHotkey = gesture; break;
            case "Pause": Model.PauseHotkey = gesture; break;
            case "Stop": Model.StopHotkey = gesture; break;
        }
        _recording = null;
        Model.ReportShortcut("Save changes to activate your shortcuts.");
    }
}
