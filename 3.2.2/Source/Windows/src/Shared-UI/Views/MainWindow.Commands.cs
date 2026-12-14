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
    private Window? _settings;
    private TabControl? _tabs;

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

    private void ShowUpdates(object? sender, RoutedEventArgs e) => OpenSettings(5);

    private void DeclineUpdate(object? sender, RoutedEventArgs e) => Model.AnswerUpdate(false, OpenDownload);
    private void DownloadUpdate(object? sender, RoutedEventArgs e) => Model.AnswerUpdate(true, OpenDownload);

    private void OpenDownload(Uri uri)
    {
        try
        {
            using var browser = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Model.UpdateOpenFailed();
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
        var dialog = new Window { Title = "Welcome to SilentTyper", Width = 440, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = RequestedThemeVariant };
        var practice = new Button { Content = "Practice in TextEdit", IsEnabled = Model.IsDraftEmpty, IsVisible = Model.IsMac };
        var skip = new Button { Content = "Start writing", IsCancel = true, Classes = { "primary", "positive" } };
        skip.Click += (_, _) => dialog.Close();
        practice.Click += (_, _) =>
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
        dialog.Content = new StackPanel { Margin = new Thickness(24), Spacing = 16, Children =
        {
            new TextBlock { Text = "Welcome to SilentTyper", FontSize = 21, FontWeight = FontWeight.SemiBold },
            Explanation("Start with a sentence or two. Paste your own words or try a sample, then choose Preview to find a pace you like."),
            Explanation("You can write and preview right away. To type in another app, allow Accessibility so SilentTyper can send keys and pause if you interrupt."),
            Explanation($"When you’re ready, click Start and place the cursor in a blank document. {Model.CancelHint}. Avoid password fields."),
            new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { practice, skip } }
        }};
        Model.EditingShortcuts = true;
        dialog.Closed += (_, _) => Model.EditingShortcuts = false;
        _ = dialog.ShowDialog(this);
    }

    internal void OpenSettings(int index = 0)
    {
        if (!Model.IsEditable) return;
        CloseMenu();
        if (_settings != null) { _tabs!.SelectedIndex = index; _settings.Activate(); return; }
        if (_tabs == null)
        {
            foreach (var panel in new[] { OptionsPanel, SettingsPanel, DiagnosticsPanel })
            {
                SettingsHost.Children.Remove(panel);
                panel.IsVisible = true;
                panel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                panel.Width = 430;
            }
            var general = (StackPanel)OptionsPanel.Child!;
            general.Children.Remove(RememberRow);
            general.Children.Remove(DeleteSaved);
            var privacy = new StackPanel { Width = 395, Spacing = 12, Children =
                { RememberRow, DeleteSaved, Explanation("Restoration stores the draft and recorded position locally. Private mode suspends updates until you turn it off or quit.") }};
            var typing = new StackPanel { Width = 395, Spacing = 12 };
            void Check(StackPanel panel, string text, string property)
            {
                var check = new CheckBox { Content = text };
                check.Bind(CheckBox.IsCheckedProperty, new Avalonia.Data.Binding(property) { Mode = Avalonia.Data.BindingMode.TwoWay });
                panel.Children.Add(check);
            }
            Check(privacy, "Private session", nameof(Model.PrivateSession));
            Check(typing, "Require global Stop and input protection", nameof(Model.StrictProtection));
            typing.Children.Add(Explanation("When disabled, a session may run without automatic pause or global cancellation. Keep the controls visible."));
            Check(typing, "Hide Tab and Return warnings", nameof(Model.HideKeyWarnings));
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
            var about = new StackPanel { Width = 430, Spacing = 14, Children =
            {
                new TextBlock { Text = Model.CurrentVersion, FontSize = 18, FontWeight = FontWeight.SemiBold },
                status,
                new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { checkNow, later, download } }
            }};
            Check(about, "Check for updates on launch and after typing", nameof(Model.AutomaticChecks));
            about.Children.Add(Explanation("SilentTyper checks GitHub for new versions. Downloads always need your approval. Nothing installs automatically."));
            about.Children.Add(Explanation(Model.IsMac ?
                "Download opens the ZIP in your browser. Quit SilentTyper, unzip it and replace the app in Applications." :
                "Download opens the ZIP in your browser. Quit SilentTyper, extract the new folder and open SilentTyper.exe."));
            TabItem Tab(string name, Control control) => new() { Header = name, FontSize = 15, Content =
                new ScrollViewer { Margin = new Thickness(12), Content = control, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } };
            _tabs = new TabControl { ItemsSource = new[] { Tab("General", OptionsPanel), Tab("Typing", typing),
                Tab("Shortcuts", SettingsPanel), Tab("Privacy", privacy), Tab("Diagnostics", DiagnosticsPanel),
                Tab("About", about) }};
            _tabs.SelectionChanged += (_, _) => { if (_tabs.SelectedIndex == 4) Model.RunDiagnostics(); };
        }
        _tabs.SelectedIndex = index;
        if (index == 4) Model.RunDiagnostics();
        Model.EditingShortcuts = true;
        var window = _settings = new Window { Title = "SilentTyper Settings", Content = _tabs, DataContext = Model,
            Width = 700, Height = 540, MinWidth = 680, MinHeight = 430, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        window.Bind(RequestedThemeVariantProperty, new Avalonia.Data.Binding(nameof(Model.SelectedThemeVariant)));
        window.AddHandler(KeyDownEvent, OnWorkspaceKeyDown, RoutingStrategies.Tunnel);
        window.Closed += (_, _) =>
        {
            _recording = null;
            Model.RevertHotkeysCommand.Execute(null);
            Model.EditingShortcuts = false;
            window.Content = null;
            _settings = null;
        };
        _ = window.ShowDialog(this);
    }
}
