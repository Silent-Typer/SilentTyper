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
        SizeChanged += (_, e) => AdaptLayout(e.NewSize);
#if MACOS
        Activated += (_, _) =>
        {
            if (DataContext is MainWindowViewModel model) model.RefreshPermissions();
        };
        OpenKeyHint.Text = "Cmd+O";
        ToolTip.SetTip(PasteButton, "Paste from clipboard (Cmd+V)");
        ToolTip.SetTip(SettingsButton, "Keyboard shortcuts (Cmd+2)");
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        DragRegion.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) MaximizeWindow(this, e);
            else BeginMoveDrag(e);
            e.Handled = true;
        };
#endif
        Opened += (_, _) =>
        {
            DraftEditor.Focus();
            Model.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName is nameof(Model.SelectedPreset) or nameof(Model.WordsPerMinute)) RefreshSelection();
                if (change.PropertyName == nameof(Model.IsEditable) && !Model.IsEditable) CloseMenu();
            };
        };
        AddHandler(KeyDownEvent, OnWorkspaceKeyDown, RoutingStrategies.Tunnel);
        PropertyChanged += (_, eventArgs) =>
        {
            if (eventArgs.Property == WindowStateProperty)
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
        Deactivated += (_, _) =>
        {
            if (_panel == SettingsPanel) CloseMenu();
        };
        Closing += OnClosing;
    }

    private void AdaptLayout(Size size)
    {
        var narrow = size.Width < 810;
        var low = size.Height < 530;
        if (Workspace.Classes.Contains("narrow") == narrow && Workspace.Classes.Contains("short") == low)
            return;

        Workspace.Classes.Set("narrow", narrow);
        Workspace.Classes.Set("short", low);
        var inset = narrow ? 10 : 26;
        Workspace.Margin = new Thickness(inset, 0, inset, low ? 10 : 30);
        Shield.Margin = TitleStrip.Margin = new Thickness(-inset, 0);
        EditorArea.Margin = new Thickness(8, low ? 5 : 18);
        DraftEditor.Margin = new Thickness(0, low ? 5 : 26, 0, 0);
        PasteArt.Height = low ? 68 : 116;

        ActionBar.ColumnDefinitions = new ColumnDefinitions(narrow
            ? "1.15*,1,1*,1,0.55*,1,0.55*,158" : "166,1,125,1,145,1,130,*");
        SessionBar.ColumnDefinitions = new ColumnDefinitions(narrow
            ? "40,*,92,112,90" : "48,*,108,138,114");
        SpeedPanel.Margin = new Thickness(narrow ? 0 : 80, 0, 0, 0);
        PreviewPanel.Margin = new Thickness(0, 0, narrow ? 0 : 60, 0);
        RecoveryLayout.RowDefinitions = new RowDefinitions(narrow ? "Auto,Auto" : "Auto");
        Grid.SetColumn(RecoveryActions, narrow ? 0 : 1);
        Grid.SetRow(RecoveryActions, narrow ? 1 : 0);
        TunePanel.Width = narrow ? 390 : 702;
        TuneSections.ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : "*,1,*");
        TuneSections.RowDefinitions = new RowDefinitions(narrow ? "Auto,16,Auto" : "Auto");
        TuneDivider.IsVisible = !narrow;
        Grid.SetColumn(Pauses, narrow ? 0 : 2);
        Grid.SetRow(Pauses, narrow ? 2 : 0);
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
            case Key.D2 when viewModel.IsEditable: TogglePanel(SettingsPanel); break;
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
        finally
        {
            _filePickerOpen = false;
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
