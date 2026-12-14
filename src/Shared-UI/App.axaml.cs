using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using SilentTyper.App.Services;
using SilentTyper.App.ViewModels;
using SilentTyper.App.Views;

namespace SilentTyper.App;

public sealed partial class App : Application
{
#if MACOS
    private SilentTyper.Platform.MacOS.SessionPanel? _panel;
#endif
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private MainWindowViewModel? _viewModel;

    public override void Initialize()
    {
        Name = "SilentTyper";
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
#if MACOS
            try { SilentTyper.Platform.MacOS.MacOSApplication.SetDockIcon(); }
            catch (Exception error) { DiagnosticLog.Write("Dock icon unavailable", error); }
#endif
            var settings = new SettingsService();
            _viewModel = new MainWindowViewModel(settings);
            _mainWindow = new MainWindow { DataContext = _viewModel };
            desktop.MainWindow = _mainWindow;
            _mainWindow.Opened += BeginUpdates;
            void BeginUpdates(object? sender, EventArgs args)
            {
                _mainWindow.Opened -= BeginUpdates;
#if WINDOWS
                if (Environment.GetEnvironmentVariable("SILENTTYPER_LAUNCH_TEST") == "1" &&
                    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SILENTTYPER_DATA_DIRECTORY")))
                    DiagnosticLog.Write("Main window opened");
#endif
                _viewModel.StartUpdateChecks(GitHubUpdates.CreateClient());
            }
            desktop.Exit += OnExit;
            try
            {
#if MACOS
                _panel = new SilentTyper.Platform.MacOS.SessionPanel(command => Dispatcher.UIThread.Post(() =>
                {
                    if (_viewModel == null || _viewModel.EditingShortcuts) return;
                    switch (command)
                    {
                        case 0: ShowMainWindow(); break;
                        case 10 when _viewModel.IsEditable && _viewModel.PrimaryCommand.CanExecute(null):
                            _viewModel.PrimaryCommand.Execute(null);
                            break;
                        case 11 when _viewModel.IsCountingDown: _viewModel.CancelCountdown(); break;
                        case 12 when _viewModel.IsTyping: _viewModel.PauseCommand.Execute(null); break;
                        case 13 when _viewModel.StateLabel == "Paused": _viewModel.PauseOrResumeFromTray(); break;
                        case 2: _viewModel.Stop(); break;
                        case 3: ShowMainWindow(); _mainWindow.OpenSettings(); break;
                        case 4: ShowMainWindow(); _mainWindow.Close(); break;
                    }
                }));
                UpdateTrayState();
#else
                CreateTrayIcon(desktop);
#endif
            }
            catch (Exception error)
            {
                DiagnosticLog.Write("Tray icon unavailable", error);
                CreateTrayIcon(desktop);
            }
            _viewModel.PropertyChanged += (_, eventArgs) =>
            {
#if MACOS
                if (_panel != null && eventArgs.PropertyName == nameof(MainWindowViewModel.StateLabel) &&
                    _viewModel.Finished && _viewModel.NotifyOnCompletion)
                    SilentTyper.Platform.MacOS.SessionPanel.Notify();
#endif
                if (eventArgs.PropertyName is nameof(MainWindowViewModel.StatusText) or nameof(MainWindowViewModel.StateLabel)
                    or "RemainingText" or "CountdownSeconds" or "Destination" or "IsEditable" or "TargetText"
                    or "CanOpenCountdown" or "HasLiveSession" or "FloatingControls" or "HasValidationMessage")
                {
                    UpdateTrayState();
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void CreateTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var menu = new NativeMenu();
        var show = new NativeMenuItem("Show SilentTyper");
        show.Click += (_, _) => ShowMainWindow();
        var pauseResume = new NativeMenuItem("Pause / Resume");
        pauseResume.Click += (_, _) => _viewModel?.PauseOrResumeFromTray();
        var stop = new NativeMenuItem("Emergency Stop");
        stop.Click += (_, _) => _viewModel?.Stop();
        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) =>
        {
            ShowMainWindow();
            _mainWindow?.Close();
        };
        menu.Items.Add(show);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(pauseResume);
        menu.Items.Add(stop);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(quit);

        WindowIcon? icon = null;
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://SilentTyper/Assets/SilentTyper.tray.png"));
            icon = new WindowIcon(stream);
        }
        catch
        {
            // The app remains usable if the desktop shell cannot load the cosmetic icon.
        }

        _trayIcon = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "SilentTyper — Ready",
            Menu = menu
        };
        _trayIcon.Clicked += (_, _) => ShowMainWindow();
        TrayIcon.SetIcons(this, new TrayIcons { _trayIcon });
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void UpdateTrayState()
    {
#if MACOS
        if (_panel != null && _viewModel is { } model)
        {
            var state = model.IsCountingDown ? 1 : model.IsTyping ? 2 : model.StateLabel == "Paused" ? 3 :
                model.StateLabel == "Preparing" ? 4 : 0;
            var app = model.TargetText.Split(" — ")[0];
            var message = state switch
            {
                1 => $"{model.CountdownSeconds}s · {model.Destination.Split(" — ")[0]} · {model.CancelHint}",
                2 => $"Typing · {model.ProgressPercent:0}% · {model.RemainingText} · {app}",
                3 => $"Paused · {model.ProgressPercent:0}% · {model.RemainingText} · {app} · {model.StatusText}",
                _ => model.StateLabel
            };
            _panel.Update(state, message, model.FloatingControls, state != 0 || model.CanOpenCountdown && !model.HasValidationMessage);
        }
#endif
        if (_trayIcon is not null && _viewModel is not null)
        {
            _trayIcon.ToolTipText = $"SilentTyper — {_viewModel.StateLabel}";
        }
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs eventArgs)
    {
#if MACOS
        _panel?.Dispose();
#endif
        _trayIcon?.Dispose();
        _viewModel?.Dispose();
    }
}
