using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SilentTyper.App.ViewModels;

namespace SilentTyper.App.Views;

public sealed partial class MainWindow : Window
{
    private bool _confirmedClose;
    private bool _closePromptOpen;
    private bool _filePickerOpen;

    public MainWindow()
    {
        InitializeComponent();
#if MACOS
        Activated += (_, _) =>
        {
            if (DataContext is MainWindowViewModel model) model.RefreshPermissions();
            if (SilentTyper.Platform.MacOS.SessionPanel.IncreasedContrast)
            {
                Resources["MutedBrush"] = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ?
                    Avalonia.Media.Brushes.White : Avalonia.Media.Brushes.Black;
                Resources["LineBrush"] = Avalonia.Media.Brushes.Gray;
            }
            else
            {
                Resources.Remove("MutedBrush");
                Resources.Remove("LineBrush");
            }
        };
        OpenKeyHint.Text = "⌘O";
        ToolTip.SetTip(PasteButton, "Paste from clipboard (Cmd+V)");
        ToolTip.SetTip(SettingsButton, "Keyboard shortcuts (Cmd+2)");
        WindowDecorations = WindowDecorations.Full;
        Brand.IsVisible = false;
        TitleStrip.Height = ExtendClientAreaTitleBarHeightHint = 36;
        CaptionDivider.IsVisible = MinimizeButton.IsVisible = MaximizeButton.IsVisible = CloseButton.IsVisible = false;
        WindowSurface.CornerRadius = new CornerRadius(0);
        WindowSurface.BorderThickness = new Thickness(0);
        InstallMenus();
#endif
        var welcomed = false;
        Opened += (_, _) =>
        {
            DraftEditor.Focus();
            if (!welcomed)
            {
                welcomed = true;
                RestorePosition();
                if (Model.FirstLaunch && Model.IsMac) Welcome();
            }
            Model.PropertyChanged -= OnModelChanged;
            Model.PropertyChanged += OnModelChanged;
        };
        Closed += (_, _) =>
        {
            Model.PropertyChanged -= OnModelChanged;
            SavePosition();
        };
        void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
        {
            if (change.PropertyName == nameof(Model.PreviewText))
                Avalonia.Threading.Dispatcher.UIThread.Post(() => PreviewScroll.ScrollToEnd());
            if (change.PropertyName is nameof(Model.SelectedPreset) or nameof(Model.WordsPerMinute)) RefreshSelection();
            if (change.PropertyName == nameof(Model.IsEditable) && !Model.IsEditable) CloseMenu();
        }
        AddHandler(KeyDownEvent, OnWorkspaceKeyDown, RoutingStrategies.Tunnel);
        PropertyChanged += (_, eventArgs) =>
        {
            if (!OperatingSystem.IsMacOS() && eventArgs.Property == WindowStateProperty)
            {
                var maximized = WindowState == WindowState.Maximized;
                WindowSurface.CornerRadius = new CornerRadius(
                    WindowState is WindowState.Maximized or WindowState.FullScreen ? 0 : 20);
                MaximizeGlyph.IsVisible = !maximized;
                RestoreGlyph.IsVisible = maximized;
                Avalonia.Automation.AutomationProperties.SetName(MaximizeButton, maximized ? "Restore" : "Maximize");
            }
            if (eventArgs.Property == WindowStateProperty && WindowState == WindowState.Minimized &&
                DataContext is MainWindowViewModel { MinimizeToTray: true })
            {
                Hide();
            }
        };
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, DropFile);
        SizeChanged += (_, _) =>
        {
            var compact = Bounds.Width < 730;
            TuneLabel.IsVisible = PreviewLabel.IsVisible = !compact;
            Toolbar.ColumnDefinitions = ColumnDefinitions.Parse(compact ?
                "*,1,120,1,65,1,65,174" : "1.3*,1,120,1,*,1,*,184");
        };
        Closing += OnClosing;
    }

    private void MinimizeWindow(object? sender, RoutedEventArgs args) => WindowState = WindowState.Minimized;
    private void MaximizeWindow(object? sender, RoutedEventArgs args) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseWindow(object? sender, RoutedEventArgs args) => Close();

    private void OnWorkspaceKeyDown(object? sender, KeyEventArgs eventArgs)
    {
        if (DataContext is not MainWindowViewModel viewModel) return;
        if (_recording is not null)
        {
            Capture(eventArgs);
            return;
        }
        if (_settings != null)
        {
            if (eventArgs.Key == Key.Escape) { _settings.Close(); eventArgs.Handled = true; }
            return;
        }
        if (eventArgs.Key == Key.Escape && _panel is not null)
        {
            CloseMenu();
            eventArgs.Handled = true;
            return;
        }
        if (eventArgs.Key == Key.Escape && viewModel.IsCountingDown)
        {
            viewModel.CancelCountdown();
            eventArgs.Handled = true;
            return;
        }

        var commandModifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (eventArgs.Key == Key.Tab && (eventArgs.KeyModifiers & KeyModifiers.Control) != 0 &&
            DraftEditor.IsKeyboardFocusWithin)
        {
            (Model.IsDraftEmpty ? EmptyOpen : OpenFileButton).Focus();
            eventArgs.Handled = true;
            return;
        }
        if ((eventArgs.KeyModifiers & commandModifier) == 0 ||
            (eventArgs.KeyModifiers & KeyModifiers.Alt) != 0) return;
        switch (eventArgs.Key)
        {
            case Key.D1: CloseMenu(); viewModel.ShowDraftCommand.Execute(null); DraftEditor.Focus(); break;
            case Key.D2 when viewModel.IsEditable: OpenSettings(2); break;
            case Key.OemComma when viewModel.IsEditable: OpenSettings(); break;
            case Key.F when viewModel.IsEditable: TogglePanel(EditPanel); break;
            case Key.S when viewModel.IsEditable: SaveAs(this, eventArgs); break;
            case Key.O when viewModel.IsEditable: _ = OpenTextFileAsync(); break;
            case Key.Enter when viewModel.PrimaryCommand.CanExecute(null): viewModel.PrimaryCommand.Execute(null); break;
            default: return;
        }
        eventArgs.Handled = true;
    }

    private async void OpenFileClick(object? sender, RoutedEventArgs eventArgs) => await OpenTextFileAsync();

    private async Task OpenTextFileAsync()
    {
        if (_filePickerOpen || DataContext is not MainWindowViewModel { IsEditable: true } viewModel) return;
        CloseMenu();
        _filePickerOpen = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open a text file",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Text files") { Patterns = ["*.txt", "*.md", "*.text"], MimeTypes = ["text/plain", "text/markdown"] }
                ]
            });
            if (files.Count == 0) return;
            using var file = files[0];
            await ReadFile(file, viewModel);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            viewModel.ReportFileError("Could not open this file.");
        }
        finally { _filePickerOpen = false; }
    }

    private async Task ReadFile(IStorageFile file, MainWindowViewModel viewModel)
    {
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            // Read a bounded amount even when the provider returns a nonseekable stream.
            var buffer = new char[1_000_001];
            var length = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
            if (length > 1_000_000)
            {
                viewModel.ReportFileError("Choose a text file smaller than 1 million characters.");
                return;
            }
            if (!viewModel.IsEditable) return;
            viewModel.ImportDraft(new string(buffer, 0, length));
            viewModel.ShowDraftCommand.Execute(null);
            DraftEditor.Focus();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            viewModel.ReportFileError("That file could not be opened. Try a readable plain-text file.");
        }

    }

    private async void OnClosing(object? sender, WindowClosingEventArgs eventArgs)
    {
        if (DataContext is MainWindowViewModel { IsCountingDown: true } countingViewModel)
        {
            countingViewModel.CancelCountdown();
            if (!countingViewModel.HasLiveSession) return;
        }
        if (_confirmedClose || DataContext is not MainWindowViewModel viewModel || !viewModel.HasLiveSession)
        {
            return;
        }

        eventArgs.Cancel = true;
        if (_closePromptOpen) return;
        _closePromptOpen = true;
        var dialog = new ConfirmCloseWindow();
        dialog.RequestedThemeVariant = RequestedThemeVariant;
        var confirmed = await dialog.ShowDialog<bool>(this);
        _closePromptOpen = false;
        if (!confirmed) return;

        viewModel.Stop();
        _confirmedClose = true;
        Close();
    }
}
