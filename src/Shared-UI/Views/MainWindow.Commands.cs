using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using Avalonia.VisualTree;
using SilentTyper.App.Services;

namespace SilentTyper.App.Views;

public sealed partial class MainWindow
{
    private SettingsWindow? _settings;
    private Control[]? _pages;

    private ScrollViewer? EditorScroller => DraftEditor.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
    private void SavePosition() => Model.RememberPosition(DraftEditor.CaretIndex, EditorScroller?.Offset.Y ?? 0);
    private void RestorePosition()
    {
        if (Model.RestoredPosition is not { } position) return;
        DraftEditor.CaretIndex = Math.Clamp(position.Caret, 0, Model.SourceText.Length);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (EditorScroller is { } scroll) scroll.Offset = new Vector(0, Math.Max(0, position.Scroll));
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void StartNow(object? sender, RoutedEventArgs e)
    {
        if (Model.InvalidDelay) TogglePanel(LaunchPanel);
        else Begin(sender, e);
    }

    private void RetryGuard(object? sender, RoutedEventArgs e) => Model.RetryWithoutGuard();
    private void ConfirmTarget(object? sender, RoutedEventArgs e) => Model.ConfirmField();
    private void PreviousParagraph(object? sender, RoutedEventArgs e) => Model.PreviousParagraph();
    private void CopyRemaining(object? sender, RoutedEventArgs e) => CopyText(Model.RemainingDraft);
    private void ResetStyle(object? sender, RoutedEventArgs e) => Model.ResetPreset();
    private void Rate(object? sender, RoutedEventArgs e) => Model.ChangeRate(int.Parse((string)((Button)sender!).Tag!));
    private void Restart(object? sender, RoutedEventArgs e) => Model.RestartPreview();
    private void FitDuration(object? sender, RoutedEventArgs e) => Model.FitDuration((double)(SecondsField.Value ?? 0));
    private void ExpandTabs(object? sender, RoutedEventArgs e) => ReplaceDraft(Model.SourceText.Replace("\t", "    "));
    private void Clean(object? sender, RoutedEventArgs e) =>
        ReplaceDraft(new string(Model.SourceText.Where(c => !char.IsControl(c) || c is '\t' or '\n' or '\r').ToArray()));

    private void ReplaceDraft(string text)
    {
        CloseMenu();
        Model.ImportDraft(text);
    }

    private async void CopyText(string text)
    {
        try { if (Clipboard is { } board) await board.SetTextAsync(text); }
        catch (Exception) { Model.ReportFileError("Clipboard unavailable."); }
    }

    private async void Append(object? sender, RoutedEventArgs e)
    {
        CloseMenu();
        try
        {
            var text = Clipboard is { } board ? await board.TryGetTextAsync() : null;
            if (string.IsNullOrEmpty(text)) Model.ReportFileError("The clipboard contains no text.");
            else if (Model.IsEditable)
            {
                Model.ImportDraft(Model.SourceText + text);
                DraftEditor.CaretIndex = Model.SourceText.Length;
                DraftEditor.Focus();
            }
        }
        catch (Exception) { Model.ReportFileError("Clipboard unavailable."); }
    }

    private async void SaveAs(object? sender, RoutedEventArgs e)
    {
        if (!Model.IsEditable) return;
        CloseMenu();
        try
        {
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                { Title = "Save Draft As", SuggestedFileName = "Draft.txt", DefaultExtension = "txt" });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(Model.SourceText);
        }
        catch (Exception) { Model.ReportFileError("Could not save the draft. Choose a writable location."); }
    }

    private async void DropFile(object? sender, DragEventArgs e)
    {
        if (!Model.IsEditable) return;
        e.Handled = true;
        if (e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault() is not { } file ||
            Path.GetExtension(file.Name).ToLowerInvariant() is not (".md" or ".text" or ".txt"))
        {
            Model.ReportFileError("Drop a .txt, .text or .md file.");
            return;
        }
        CloseMenu();
        using (file) await ReadFile(file, Model);
    }

    private void TypeSelected(object? sender, RoutedEventArgs e)
    {
        var text = DraftEditor.SelectedText;
        CloseMenu();
        if (string.IsNullOrEmpty(text)) Model.ReportFileError("Select some draft text first.");
        else Model.TypeSelection(text);
    }

    private void FindNext(object? sender, RoutedEventArgs e)
    {
        if (SearchField.Text is not { Length: > 0 } query) return;
        var text = Model.SourceText;
        var index = text.IndexOf(query, Math.Max(DraftEditor.SelectionEnd, DraftEditor.SelectionStart), StringComparison.Ordinal);
        if (index < 0) index = text.IndexOf(query, StringComparison.Ordinal);
        if (index < 0) { Model.ReportFileError("No matches."); return; }
        DraftEditor.Focus();
        DraftEditor.SelectionStart = index;
        DraftEditor.SelectionEnd = index + query.Length;
    }

    private void ReplaceOne(object? sender, RoutedEventArgs e)
    {
        if (SearchField.Text is { Length: > 0 } query && DraftEditor.SelectedText == query)
            DraftEditor.SelectedText = ReplaceField.Text ?? "";
        FindNext(sender, e);
    }

    private void ReplaceAll(object? sender, RoutedEventArgs e)
    {
        if (SearchField.Text is { Length: > 0 } query)
            ReplaceDraft(Model.SourceText.Replace(query, ReplaceField.Text ?? "", StringComparison.Ordinal));
    }

    private void ChangeProfile(object? sender, RoutedEventArgs e) => Model.ChangeProfile((string)((Button)sender!).Tag!);
    private void FavoriteSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedItem: TypingProfile profile } box || _panel != StylePanel) return;
        Model.SelectedProfile = profile;
        Model.ApplyProfile();
        box.SelectedItem = null;
        CloseMenu();
    }

    private async void LoadProfile(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                { Title = "Import profile", FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }] });
            if (files.Count == 0) return;
            using var file = files[0];
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var buffer = new char[16385];
            var length = await reader.ReadBlockAsync(buffer);
            Model.ImportProfile(new string(buffer, 0, length));
        }
        catch (Exception) { Model.ReportFileError("Could not read profile."); }
    }

    private async void ExportProfile(object? sender, RoutedEventArgs e)
    {
        try
        {
            var json = Model.ExportProfile();
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                { Title = "Export settings only", SuggestedFileName = "Profile.json" });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(json);
        }
        catch (Exception) { Model.ReportFileError("Could not export profile."); }
    }

    private async void RestartForAccess(object? sender, RoutedEventArgs args)
    {
#if MACOS
        if (!Model.IsEditable || Model.HasLiveSession || !Model.OfferRestart) return;
        var dialog = new ConfirmCloseWindow { Title = "Restart SilentTyper", RequestedThemeVariant = RequestedThemeVariant };
        dialog.Question.Text = "Restart SilentTyper?";
        dialog.Detail.Text = "Restarting may refresh keyboard access. Save unsaved or private text first. If the app doesn’t reopen, open it from Applications.";
        dialog.Confirm.Content = "Restart";
        dialog.Cancel.Content = "Cancel";
        if (!await dialog.ShowDialog<bool>(this) || !Model.IsEditable || Model.HasLiveSession ||
            Model.RefreshPermissions() || !Model.OfferRestart) return;
        if (SilentTyper.Platform.MacOS.MacOSPermissionService.ScheduleRestart()) Close();
        else Model.ReportFileError("Please quit and reopen SilentTyper from Applications.");
#else
        await Task.CompletedTask;
#endif
    }

    private void ShowUpdates(object? sender, RoutedEventArgs e) => OpenSettings(5);

    private void DeclineUpdate(object? sender, RoutedEventArgs e) => Model.AnswerUpdate(false);

    private async void DownloadUpdate(object? sender, RoutedEventArgs e)
    {
        var offer = Model.DownloadUri;
        if (offer == null || !Model.IsEditable) return;
        var dialog = new ConfirmCloseWindow { Title = "Update SilentTyper", RequestedThemeVariant = RequestedThemeVariant };
        dialog.Question.Text = Model.UpdateLabel;
        dialog.Detail.Text = "SilentTyper will fetch the verified release from GitHub and restart. Unsaved drafts may be lost.";
        dialog.Confirm.Content = "Update and restart";
        dialog.Cancel.Content = "Not now";
        var accepted = await dialog.ShowDialog<bool>((Window?)_settings ?? this);
        if (offer != Model.DownloadUri) return;
        if (await Model.ApplyUpdateAsync(accepted, UpdateInstaller.InstallAsync))
        {
            _settings?.Close();
            Close();
        }
    }

    private void InstallMenus()
    {
        var menu = new NativeMenu();
        void Group(string title, params (string Text, Action Run)[] actions)
        {
            var children = new NativeMenu();
            foreach (var (text, run) in actions)
            {
                var item = new NativeMenuItem(text);
                item.Click += (_, _) => run();
                children.Items.Add(item);
            }
            menu.Items.Add(new NativeMenuItem(title) { Menu = children });
        }
        Group("File", ("Open…", () => _ = OpenTextFileAsync()), ("Save Draft As…", () => SaveAs(null, new())),
            ("Settings…   ⌘,", () => OpenSettings()), ("Close", Close));
        Group("Edit", ("Undo", () => DraftEditor.Undo()), ("Redo", () => DraftEditor.Redo()),
            ("Cut", () => DraftEditor.Cut()), ("Copy", () => DraftEditor.Copy()), ("Paste", () => DraftEditor.Paste()),
            ("Paste and Append", () => Append(null, new())), ("Select All", () => DraftEditor.SelectAll()),
            ("Find and Replace…", () => { if (Model.IsEditable) TogglePanel(EditPanel); }));
        Group("Typing", ("Start / Pause / Resume", () => { if (Model.PrimaryCommand.CanExecute(null)) Model.PrimaryCommand.Execute(null); }),
            ("Type Selected Text", () => TypeSelected(null, new())), ("Stop", ModelStop),
            ("Preview", () => { if (Model.IsEditable) TogglePanel(PreviewPanel); }));
        Group("View", ("Larger Text", () => Model.EditorSize++), ("Smaller Text", () => Model.EditorSize--),
            ("Actual Size", () => Model.EditorSize = 19));
        Group("Window", ("Minimize", () => WindowState = WindowState.Minimized), ("Zoom", () => MaximizeWindow(null, new())),
            ("Toggle Full Screen", () => WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen));
        Group("Help", ("Getting Started", Welcome), ("Check for Updates…", () => { if (Model.IsEditable) { OpenSettings(5); _ = Model.CheckUpdatesAsync(); } }), ("Diagnostics", () => OpenSettings(4)));
        NativeMenu.SetMenu(this, menu);
    }
    private void ModelStop() { if (Model.HasLiveSession) Model.Stop(); }

    private static TextBlock Explanation(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
    private void Welcome()
    {
        if (!Model.IsEditable) return;
        var dialog = new WelcomeWindow { DataContext = Model };
        if (Model.IsMac) dialog.Activated += (_, _) => Model.RefreshPermissions();
        dialog.Practice.Click += (_, _) =>
        {
            dialog.Close();
            try
            {
                using var process = System.Diagnostics.Process.Start("/usr/bin/open", "-a TextEdit");
                Model.ImportDraft("Hello, world! I’m trying out my typing pace with SilentTyper.");
                Model.ReportFileError("Create a blank TextEdit document with ⌘N. Return here, click Start, then focus that document.");
            }
            catch (Exception) { Model.ReportFileError("Open a blank TextEdit document to practice."); }
        };
        Model.EditingShortcuts = true;
        dialog.Closed += (_, _) => Model.EditingShortcuts = false;
        _ = dialog.ShowDialog(this);
    }

    internal void OpenSettings(int index = 0)
    {
        if (!Model.IsEditable) return;
        CloseMenu();
        if (_settings != null) { _settings.SelectSection(index); _settings.Activate(); return; }
        if (_pages == null)
        {
            foreach (var panel in new[] { OptionsPanel, SettingsPanel, DiagnosticsPanel })
            {
                SettingsHost.Children.Remove(panel);
                panel.IsVisible = true;
            }
            var general = (StackPanel)OptionsPanel.Child!;
            general.Children.Remove(RememberRow);
            general.Children.Remove(DeleteSaved);
            var privacy = new StackPanel { Spacing = 12, Children =
                { RememberRow, DeleteSaved, Explanation("Your draft and position are saved on this device when local saving is on. A private session pauses saving until you turn it off or quit.") }};
            var typing = new StackPanel { Spacing = 12 };
            void AddSwitch(StackPanel panel, string text, string property)
            {
                var toggle = new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0 };
                Avalonia.Automation.AutomationProperties.SetName(toggle, text);
                toggle.Bind(ToggleSwitch.IsCheckedProperty, new Avalonia.Data.Binding(property) { Mode = Avalonia.Data.BindingMode.TwoWay });
                Grid.SetColumn(toggle, 1);
                panel.Children.Add(new Grid
                {
                    ColumnDefinitions = ColumnDefinitions.Parse("*,Auto"),
                    Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, toggle }
                });
            }
            AddSwitch(privacy, "Private session", nameof(Model.PrivateSession));
            AddSwitch(typing, "Require global Stop and input protection", nameof(Model.StrictProtection));
            typing.Children.Add(Explanation("When disabled, a session may run without automatic pause or global cancellation. Keep the controls visible."));
            AddSwitch(typing, "Hide Tab and Return warnings", nameof(Model.HideKeyWarnings));
            var status = Explanation("");
            status.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(Model.UpdateStatus)));
            var checkNow = new Button { Content = "Check now" };
            checkNow.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(Model.CanCheckUpdates)));
            checkNow.Click += async (_, _) => await Model.CheckUpdatesAsync();
            var download = new Button { Classes = { "primary", "positive" } };
            download.Bind(Button.ContentProperty, new Avalonia.Data.Binding(nameof(Model.DownloadLabel)));
            download.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(Model.HasUpdate)));
            download.Click += DownloadUpdate;
            var later = new Button { Content = "Not now" };
            later.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(Model.HasUpdate)));
            later.Click += DeclineUpdate;
            var about = new StackPanel { Spacing = 14, Children =
            {
                new TextBlock { Text = Model.CurrentVersion, FontSize = 18, FontWeight = FontWeight.SemiBold },
                status,
                new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { checkNow, later, download } }
            }};
            AddSwitch(about, "Check for updates on launch and after typing", nameof(Model.AutomaticChecks));
            about.Children.Add(Explanation("Only checks are automatic. Every update requires your approval. Save your draft first."));
            about.Children.Add(Explanation("Update and restart verifies the GitHub release and replaces this copy in place. Keep SilentTyper in a writable folder."));
            _pages = [OptionsPanel, typing, SettingsPanel, privacy, DiagnosticsPanel, about];
        }
        Model.EditingShortcuts = true;
        var window = _settings = new SettingsWindow { DataContext = Model };
        if (Model.IsMac) window.Activated += (_, _) => Model.RefreshPermissions();
        window.SetPages(_pages, index, section =>
        {
            _recording = null;
            if (section == 4) Model.RunDiagnostics();
        });
        window.Bind(RequestedThemeVariantProperty, new Avalonia.Data.Binding(nameof(Model.SelectedThemeVariant)));
        window.AddHandler(KeyDownEvent, OnWorkspaceKeyDown, RoutingStrategies.Tunnel);
        window.Closed += (_, _) =>
        {
            _recording = null;
            Model.RevertHotkeysCommand.Execute(null);
            Model.EditingShortcuts = false;
            _settings = null;
        };
        _ = window.ShowDialog(this);
    }
}
