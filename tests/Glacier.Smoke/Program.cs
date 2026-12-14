using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SilentTyper.App.Services;
using SilentTyper.App.ViewModels;
using SilentTyper.App.Views;
using SilentTyper.Core;
using System.Diagnostics;

internal static class Program
{
    private static string Release(string version) => System.Text.Json.JsonSerializer.Serialize(new
    {
        tag_name = "v" + version, draft = false, prerelease = false,
        assets = new[] { new { name = $"SilentTyper-{version}-{GitHubUpdates.Platform}.tar.gz",
            digest = "sha256:" + new string('a', 64), size = 1024 } }
    });

    private sealed class FakeUpdate : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(Release("4.0.0"))
            });
    }

    private sealed class PreviewPlatform : IGlobalHotkeyService, IInputInjector, IForegroundTargetService,
        IPhysicalInputGuard, ISystemSessionMonitor, IStatusCueService
    {
        public InjectionResult PrepareForSession() => InjectionResult.Ok;
        public InjectionResult Inject(InputAction action)
        {
            Interlocked.CompareExchange(ref FirstInjection, Stopwatch.GetTimestamp(), 0);
            return InjectionResult.Ok;
        }
        public long FirstInjection;
        public Stopwatch Countdown { get; } = new();
        public TargetDescriptor CaptureCurrentTarget()
        {
            Countdown.Stop();
            return new("mock", 1, "Mock", "Test editor");
        }
        public bool IsCurrent(TargetDescriptor target) => true;
        public bool StillExists(TargetDescriptor target) => true;
        public event EventHandler? UnexpectedInput { add { } remove { } }
        public event EventHandler? Suspending { add { } remove { } }
        public bool IsActive => true;
        public bool Start() => true;
        public void Stop() { }
        public bool Enabled { get; set; }
        public void Started() { }
        public void Paused() { }
        public void Completed() { }
        public void Stopped() { }
        public void Error() { }
        public event EventHandler<HotkeyCommand>? CommandPressed { add { } remove { } }
        public bool Register(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> bindings, out string error)
        {
            error = "";
            return true;
        }
        public void Dispose() { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, uint message, nint wParam, nint lParam);

    [STAThread]
    public static void Main()
    {
        var data = Directory.CreateTempSubdirectory("GlacierSmoke-").FullName;
        Environment.SetEnvironmentVariable("SILENTTYPER_DATA_DIRECTORY",data);
        AppBuilder.Configure<SilentTyper.App.App>().UsePlatformDetect()
            .With(new Avalonia.Media.FontManagerOptions { DefaultFamilyName = "avares://SilentTyper/Assets/Geist#Geist" })
            .SetupWithoutStarting();
#if !WINDOWS
        using (var controls = new SilentTyper.Platform.MacOS.SessionPanel(_ => {}))
        {
            controls.Update(1, "Countdown · Test", true, true);
            if (!controls.NonActivating) throw new Exception("Floating panel can take focus");
            controls.Update(0, "Ready", false, true);
            Console.WriteLine("Nonactivating NSPanel passed.");
        }
#endif
        var mock = new PreviewPlatform();
        using var m = new MainWindowViewModel(new SettingsService(data), bindings =>
        {
            return new DesktopServices(mock, mock, mock, mock, mock, mock);
        });
        Console.WriteLine(m.HotkeyStatus);
        // Simulate an interrupted session by reopening a copy of only its persisted files.
        m.AutosaveDraft = true;
        m.SourceText = "Hello 👋🏽. Another sentence.\nFinish here.";
        m.SelectedPreset = "Constant";
        m.ExactIntervalMs = 100;
        m.UseExactInterval = true;
        m.StartOrResume();
        Pump();
        Pump();
        var saved = Directory.CreateTempSubdirectory("RecoverySmoke-").FullName;
        foreach (var file in new[] { "settings.json", "draft.txt", "recovery.json" })
            File.Copy(Path.Combine(data, file), Path.Combine(saved, file));
        m.Stop();
        using (var recovered = new MainWindowViewModel(new SettingsService(saved),
            _ => new DesktopServices(mock, mock, mock, mock, mock, mock)))
        {
            if (!recovered.HasRecovery || recovered.HasLiveSession) throw new Exception("Recovery prompt missing");
            var window = new MainWindow { Width = 650, Height = 590, CanResize = false, DataContext = recovered, ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            Pump();
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
            bitmap.Render(window);
#pragma warning disable CS0618
            bitmap.Save(Path.Combine(data, "Recovery.png"));
            var recover = window.FindControl<Button>("RecoverButton")!;
            if (!recover.IsEffectivelyVisible) throw new Exception("Recovery button hidden");
            var card = window.FindControl<Border>("RecoveryCard")!;
            if (recover.TranslatePoint(new Point(recover.Bounds.Width,0),card)!.Value.X > card.Bounds.Width - 10)
                throw new Exception("Recovery actions overflow");
            recovered.RecoveryOffset = 6;
            window.FindControl<Button>("MoreRecovery")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (recovered.RecoveryOffset != 7 || !recovered.BeforeBoundary.EndsWith("👋🏽") || !recovered.RemainingDraft.StartsWith("."))
                throw new Exception("Step split an emoji");
            window.FindControl<Button>("LessRecovery")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (recovered.RecoveryOffset != 6 || !recovered.AfterBoundary.StartsWith("👋🏽")) throw new Exception("Recovery step");
            recovered.RecoveryOffset = recovered.RecoveryLimit;
            recovered.PreviousParagraph();
            if (!recovered.BeforeBoundary.EndsWith("↵") || recovered.RemainingDraft != "Finish here.") throw new Exception("Paragraph boundary");
            recovered.Appearance = "Light";
            Pump();
            bitmap.Render(window);
            bitmap.Save(Path.Combine(data, "RecoveryLight.png"));
            recover.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (recovered.HasRecovery || recovered.SourceText == m.SourceText ||
                !m.SourceText.EndsWith(recovered.SourceText, StringComparison.Ordinal)) throw new Exception("Bad recovery");
            window.Close();
        }
        Directory.Delete(saved, true);
        m.AutosaveDraft = false;
        m.SelectedPreset = "Natural";
        m.ResetCommand.Execute(null);
        var draft = string.Concat(Enumerable.Repeat("A calm morning in the harbor. ", 10000));
        for (var i = 0; i < 3; i++)
        {
            m.SourceText = "";
            var watch = Stopwatch.StartNew();
            var start = GC.GetAllocatedBytesForCurrentThread();
            var oldElements = new List<string>();
            var enumerator = System.Globalization.StringInfo.GetTextElementEnumerator(draft);
            while (enumerator.MoveNext()) oldElements.Add(enumerator.GetTextElement());
            var oldCount = oldElements.Count;
            var oldWords = draft.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            Console.WriteLine($"Old count + split: {watch.Elapsed.TotalMilliseconds:F2} ms / {GC.GetAllocatedBytesForCurrentThread()-start} bytes");
            watch.Restart();
            start = GC.GetAllocatedBytesForCurrentThread();
            m.SourceText = draft;
            Console.WriteLine($"New editor metrics: {watch.Elapsed.TotalMilliseconds:F2} ms / {GC.GetAllocatedBytesForCurrentThread()-start} bytes");
            if(m.CharacterCount!=oldCount || m.WordCount!=oldWords) throw new Exception("metrics");
        }
        m.SourceText="Hi Sam,\n\nI walked down to the harbor this morning. The fog was so thick I could hear the ferry long before I saw it.\n\nI left the prints on your desk. The third one is my favorite.";
        var w = new MainWindow {DataContext=m, ShowInTaskbar=false, ShowActivated=false, WindowStartupLocation=WindowStartupLocation.Manual,Position=new PixelPoint(-15000,-15000)};
        w.Show();
        static void Pump()
        {
            using var cts = new CancellationTokenSource(300);
            Dispatcher.UIThread.MainLoop(cts.Token);
        }
        Pump();
        void Layout(){ Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        void Render(string name)
        {
            Layout();
            using var b = new RenderTargetBitmap(new PixelSize((int)w.Bounds.Width,(int)w.Bounds.Height));
            b.Render(w);
#pragma warning disable CS0618
            b.Save(Path.Combine(data,name+".png"));
        }
        Console.WriteLine(data);
        Render("ready");
        if (OperatingSystem.IsMacOS() && (w.WindowDecorations != WindowDecorations.Full ||
            !w.IsExtendedIntoWindowDecorations || w.FindControl<Button>("CloseButton")!.IsVisible))
            throw new Exception("Native window decorations missing");
        if (OperatingSystem.IsWindows())
        using (var image = new Bitmap(Path.Combine(data, "ready.png")))
        {
            var pixels = new byte[4];
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                foreach (var x in new[] { 0, image.PixelSize.Width - 1 })
                foreach (var y in new[] { 0, image.PixelSize.Height - 1 })
                {
                    image.CopyPixels(new PixelRect(x, y, 1, 1), pin.AddrOfPinnedObject(), 4, 4);
                    if (pixels[3] != 0) throw new Exception($"Opaque window corner at {x},{y}");
                }
            }
            finally { pin.Free(); }
        }
        m.Appearance = "Light";
        Pump();
        Render("Light");
        m.Appearance = "Dark";
        Pump();
        if (OperatingSystem.IsWindows())
        {
            var handle = w.TryGetPlatformHandle()!.Handle;
            int Hit(Control element, Point point)
            {
                var pt = element.PointToScreen(point);
                return (int)SendMessage(handle, 0x84, 0, (pt.Y << 16) | (pt.X & 0xffff));
            }
            Console.WriteLine($"Drag {Hit(w,new Point(230,30))}");
            if (!w.IsExtendedIntoWindowDecorations || Hit(w, new Point(230, 30)) != 2)
                throw new Exception("Missing Windows caption drag region.");
            // HTMINBUTTON, HTMAXBUTTON, HTCLOSE, and two HTCLIENT controls.
            foreach (var (id, expected) in new[] {("Minimize", 8), ("Maximize", 9), ("Close", 20), ("Settings", 1), ("Options", 1)})
            {
                var control = w.FindControl<Button>(id+"Button")!;
                if (Hit(control, new Point(control.Bounds.Width/2, control.Bounds.Height/2)) != expected)
                    throw new Exception($"Unexpected Windows caption hit test for {id}");

            }
        }
        var original = m.SourceText;
        m.SourceText = "";
        Render("Empty");
        void InspectDialog(Window dialog, string name)
        {
            dialog.Show(w);
            Pump();
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width,(int)dialog.Bounds.Height));
            bitmap.Render(dialog);
            bitmap.Save(Path.Combine(data, name+".png"));
            dialog.Close();
        }
        InspectDialog(new WelcomeWindow { DataContext = m }, "Welcome");
        InspectDialog(new ConfirmCloseWindow { RequestedThemeVariant = w.RequestedThemeVariant }, "Quit");
        m.Appearance = "Light";
        Pump();
        Render("EmptyLight");
        m.Appearance = "Dark";
        Pump();
        m.StartUpdateChecks(new HttpClient(new FakeUpdate()));
        Pump();
        Render("Offer");
        var later = w.FindControl<Button>("LaterButton")!;
        if (!later.IsEffectivelyVisible) throw new Exception("No manual choice");
        later.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout();
        if (later.IsEffectivelyVisible || m.HasUpdate) throw new Exception("Decline failed");
        Console.WriteLine("Manual offer and Not now passed.");
        var paste = w.FindControl<Button>("PasteButton")!;
        if (!paste.IsEffectivelyVisible || paste.Bounds.Width < 145) throw new Exception("Paste cue is missing.");
        var pressed = typeof(Button).GetProperty(nameof(Button.IsPressed))!;
        pressed.SetValue(paste, true);

        Pump();
        Render("Pressed");
        pressed.SetValue(paste, false);
        m.SourceText = original;
        Layout();
        if (paste.IsEffectivelyVisible) throw new Exception("Paste cue overlaps editor.");
        foreach(var id in new[]{"Settings","Options","Diagnostics","Edit","Launch","Preview","Tune","Speed","Style","Profiles"})
        {
            var button=w.FindControl<Button>(id+"Button")!;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (id is "Options" or "Settings" or "Diagnostics")
            {
                Pump();
                var dialog = w.OwnedWindows.Single();
                using var snapshot = new RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width, (int)dialog.Bounds.Height));
                snapshot.Render(dialog);
                snapshot.Save(Path.Combine(data, id+".png"));
                if (id == "Diagnostics" && !m.Diagnostics.Contains("Keyboard event creation passed")) throw new Exception(m.Diagnostics);
                if (id == "Options")
                {
                    var settings = (SettingsWindow)dialog;
                    if (settings.FindControl<ScrollViewer>("Page")!.Content == null) throw new Exception("Empty settings");
                    var size = m.EditorSize;
                    w.FindControl<Button>("MoreEditorSize")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Layout();
                    if (m.EditorSize != size + 1) throw new Exception("Font size step");
                    w.FindControl<Button>("LessEditorSize")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Layout();
                    if (m.EditorSize != size) throw new Exception("Font size restore");
                    var appearance = w.FindControl<ListBox>("AppearanceChoice")!;
                    appearance.SetCurrentValue(ListBox.SelectedIndexProperty, 0);
                    Pump();
                    if (m.Appearance != "Light") throw new Exception("Appearance selection");
                    snapshot.Render(dialog);
                    snapshot.Save(Path.Combine(data, "LightSettings.png"));
                    appearance.SetCurrentValue(ListBox.SelectedIndexProperty, 1);
                    Pump();
                    if (m.Appearance != "Dark") throw new Exception("Appearance reset");
                    if (OperatingSystem.IsMacOS() && !settings.IsExtendedIntoWindowDecorations)
                        throw new Exception("Missing integrated settings title bar");
                    foreach (var section in new[] { 1, 3, 5 })
                    {
                        settings.SelectSection(section);
                        Pump();
                        snapshot.Render(dialog);
                        snapshot.Save(Path.Combine(data, $"Section{section}.png"));
                    }
                    Pump();
                    snapshot.Render(dialog);
                    snapshot.Save(Path.Combine(data, "Updates.png"));
                }
                dialog.Close();
                Pump();
                continue;
            }
            if (id == "Speed") m.WordsPerMinute = 189;
            Pump();
            if (id == "Profiles")
            {
                w.FindControl<TextBox>("ProfileNameField")!.SetCurrentValue(TextBox.TextProperty, "Evening notes");
                w.FindControl<Button>("SaveProfileButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Layout();
                if (w.FindControl<ComboBox>("SavedProfiles")!.SelectedItem is not TypingProfile { Name: "Evening notes" })
                    throw new Exception("Saved profile selection failed");
            }
            if (id == "Diagnostics" && !m.Diagnostics.Contains("Keyboard event creation passed"))
                throw new Exception(m.Diagnostics);
            if (id == "Profiles")
            {
                var entry = w.FindControl<TextBox>("ProfileNameField")!;
                entry.SetCurrentValue(TextBox.TextProperty, "Morning notes");
                entry.Focus();
            }
            Render(id);
            if (Environment.GetEnvironmentVariable("SILENTTYPER_TEST_THEMES") == "1")
            {
                m.Appearance = "Light";
                Pump();
                Render("Light" + id);
                m.Appearance = "Dark";
                Pump();
            }
            if (id == "Style")
            {
                var keep = w.FindControl<ToggleSwitch>("KeepWpm")!;
                keep.SetCurrentValue(ToggleSwitch.IsCheckedProperty, true);
                m.WordsPerMinute = 73;
                m.UseExactInterval = true;
                m.SelectedPreset = "Constant";
                if (m.WordsPerMinute != 73 || m.UseExactInterval || m.SelectedPreset != "Constant")
                    throw new Exception("Style should keep WPM and exit exact timing.");
                w.Width = w.MinWidth;
                w.Height = w.MinHeight;
                m.Appearance = "Light";
                Pump();
                Render("KeepWpm");
                var picker = w.FindControl<Border>("StylePanel")!;
                if (picker.TranslatePoint(default, w)!.Value.Y < w.FindControl<Grid>("TitleStrip")!.Bounds.Bottom)
                    throw new Exception("Style picker overlaps header.");
                keep.SetCurrentValue(ToggleSwitch.IsCheckedProperty, false);
                m.SelectedPreset = "Natural";
                if (m.WordsPerMinute != 60) throw new Exception("Style should apply default WPM.");
                m.Appearance = "Dark";
                Pump();
            }
            void Step(string name)
            {
                w.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Layout();
            }
            if (id == "Speed")
            {
                var toggle = w.FindControl<ToggleSwitch>("ExactToggle")!;
                toggle.IsChecked = true;
                Layout();
                var field = w.FindControl<NumericUpDown>("ExactField")!;
                field.Value = 501;
                Layout();
                if (!field.IsEffectivelyVisible || !m.UseExactInterval || m.ExactIntervalMs != 501 ||
                    m.WordsPerMinuteLabel != "501 ms") throw new Exception("Exact interval binding failed");
                Render("Exact");
                toggle.IsChecked = false;
                Layout();
                Step("MoreWordsPerMinute");
                if (m.WordsPerMinute != 190) throw new Exception("Increment failed");
                Step("LessWordsPerMinute");
                if (m.WordsPerMinute != 189) throw new Exception("Decrement failed");
                m.WordsPerMinute = 250;
                Step("MoreWordsPerMinute");
                if (m.WordsPerMinute != 250) throw new Exception("Upper bound failed");
            }
            if (id == "Tune")
            {
                w.FindControl<Slider>("PauseDurationSlider")!.Value = 1500;
                w.FindControl<Slider>("PauseFrequencySlider")!.Value = 100;
                Layout();
                if (m.SentencePauseMs != 1500 || m.SentencePauseChance != 100) throw new Exception("Pause controls failed");
                Step("MoreSentencePauseMs");
                if (m.SentencePauseMs != 1501) throw new Exception("Pause step failed");
                var rhythm = w.FindControl<ListBox>("Rhythm")!;
                rhythm.SetCurrentValue(ListBox.SelectedIndexProperty, 0);
                Layout();
                if (m.IsHumanLike) throw new Exception("Constant selection");
                rhythm.SetCurrentValue(ListBox.SelectedIndexProperty, 1);
                Layout();
                if (!m.IsHumanLike) throw new Exception("Human-like selection");
                Step("MoreCorrectionPercent");
                Step("LessWpmVariabilityPercent");
                if (m.CorrectionPercent != 3 || m.WpmVariabilityPercent != 44) throw new Exception("Fine-tune failed");
                m.SelectedPreset = "Natural";
            }
            if (id == "Launch")
            {
                var field = w.FindControl<TextBox>("DelayField")!;
                var presets = w.FindControl<ListBox>("DelayPresets")!;
                if (field.IsEffectivelyVisible || presets.SelectedIndex != 1) throw new Exception("Default delay");
                presets.SetCurrentValue(ListBox.SelectedIndexProperty, 3);
                Layout();
                if (!field.IsEffectivelyVisible) throw new Exception("Custom field hidden");
                field.SetCurrentValue(TextBox.TextProperty, "5");
                Layout();
                if (presets.SelectedIndex != 3 || !field.IsEffectivelyVisible) throw new Exception("Custom 5 lost focus");
                field.SetCurrentValue(TextBox.TextProperty, "250 ms");
                Layout();
                if (m.StartDelaySeconds != 0.25m || presets.SelectedIndex != 3) throw new Exception("Custom delay");
                var units = w.FindControl<ListBox>("DelayUnits")!;
                if (units.SelectedIndex != 1) throw new Exception("Milliseconds not selected");
                units.SetCurrentValue(ListBox.SelectedIndexProperty, 0);
                Layout();
                if (field.Text != "0.25" || m.StartDelaySeconds != 0.25m) throw new Exception("Conversion to seconds");
                units.SetCurrentValue(ListBox.SelectedIndexProperty, 1);
                Layout();
                if (field.Text != "250" || m.StartDelaySeconds != 0.25m) throw new Exception("Conversion to ms");
                Render("CustomDelay");
                field.SetCurrentValue(TextBox.TextProperty, "2.5 ms");
                Layout();
                if (!m.InvalidDelay) throw new Exception("Fractional milliseconds accepted");
                foreach (var (index, delay) in new[] { (0, 3), (2, 10), (1, 5) })
                {
                    presets.SetCurrentValue(ListBox.SelectedIndexProperty, index);
                    Layout();
                    if (field.IsEffectivelyVisible || m.InvalidDelay || m.StartDelaySeconds != delay)
                        throw new Exception("Preset delay");
                }
                presets.SetCurrentValue(ListBox.SelectedIndexProperty, 3);
                Layout();
                if (!field.IsEffectivelyVisible || units.SelectedIndex != 1 || field.Text != "250" || m.StartDelaySeconds != 0.25m)
                    throw new Exception("Custom value was lost");
            }
            var panel=w.FindControl<Border>(id+"Panel")!;
            if(!panel.IsVisible || panel.Bounds.Height<100) throw new Exception(id);
            Console.WriteLine(id+" "+panel.Bounds);
        }
        w.FindControl<Button>("SpeedButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var slider=w.FindControl<Slider>("SpeedSlider")!;
        var layout=new HashSet<string>();
        foreach (var style in new[]{"Natural","Thoughtful","Fluent","Constant"})
        {
            m.SelectedPreset=style;
            for(int speed=10;speed<=250;speed++)
            {
                slider.SetCurrentValue(Slider.ValueProperty,(double)speed);
                Layout();
                if(m.SelectedPreset!=style || m.WordsPerMinute!=speed) throw new Exception("speed binding");
                layout.Add(string.Join("|",new[]{"Style","Speed","Tune","Preview","Launch"}.Select(id=>w.FindControl<Button>(id+"Button")!.Bounds.ToString())));
            }
        }
        if(layout.Count!=1) throw new Exception("pill shifted");
        Console.WriteLine("964 speed/style layouts passed.");
        w.FindControl<Button>("SpeedButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        m.SelectedPreset = "Natural";
        if (Environment.GetEnvironmentVariable("SILENTTYPER_TEST_TIMERS") == "1")
        {
            foreach (var (input, ms) in new (string?, int)[] { ("250 ms", 250), ("0.5 s", 500),
                         ("1 s", 1000), ("7.25 s", 7250), (null, 3000), (null, 5000), (null, 10000) })
            {
                if (input is null) m.SelectedDelay = ms / 1000;
                else m.CustomDelayText = input;
                Interlocked.Exchange(ref mock.FirstInjection, 0);
                var started = Stopwatch.GetTimestamp();
                mock.Countdown.Restart();
                m.PrimaryCommand.Execute(null);
                while (mock.Countdown.IsRunning && mock.Countdown.ElapsedMilliseconds < ms + 1000) Pump();
                var measured = mock.Countdown.Elapsed.TotalMilliseconds;
                Console.WriteLine($"Countdown {ms} ms, target captured at {measured:F1} ms");
                if (mock.Countdown.IsRunning || measured < ms || measured > ms + 200)
                    throw new Exception("Unexpected countdown duration.");
                var first = Interlocked.Read(ref mock.FirstInjection);
                if (first == 0) throw new Exception("First input missing");
                var firstMs = Stopwatch.GetElapsedTime(started, first).TotalMilliseconds;
                Console.WriteLine($"First input at {firstMs:F1} ms");
                if (firstMs < ms || firstMs > ms + 200) throw new Exception("Unexpected first input time.");
                m.Stop();
                m.ClearRecovery();
                Layout();
            }
        }
        m.StartDelaySeconds = 10;
        m.PrimaryCommand.Execute(null);
        Render("Countdown");
        if (!m.IsCountingDown) throw new Exception("Countdown did not start.");
        m.CancelCountdown();
        m.StartOrResume();
        if (!m.IsTyping) throw new Exception("Restart failed");
        Render("Typing");
        m.PauseCommand.Execute(null);
        if (m.StateLabel != "Paused") throw new Exception("Pause failed");
        Render("Paused");
        m.Stop();
        w.Width = w.MinWidth;
        w.Height = w.MinHeight;
        m.ClearRecovery();
        Pump();
        if (w.FindControl<Button>("StartButton")!.Bounds.Width < 110) throw new Exception("Start clipped");

        Render("Compact");
        w.Width = 980;
        w.Height = 650;
        Pump();
        Render("Expanded");
        var closed = false;
        w.Closed += (_, _) => closed = true;
        w.FindControl<Button>("CloseButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!closed) throw new Exception("Close button failed.");
    }
}
