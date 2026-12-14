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
            desktop.Exit += OnExit;
            try { CreateTrayIcon(desktop); }
            catch (Exception error) { DiagnosticLog.Write("Tray icon unavailable", error); }
            _viewModel.PropertyChanged += (_, eventArgs) =>
            {
                if (eventArgs.PropertyName is nameof(MainWindowViewModel.StatusText) or nameof(MainWindowViewModel.StateLabel))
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
        if (_trayIcon is not null && _viewModel is not null)
        {
            _trayIcon.ToolTipText = $"SilentTyper — {_viewModel.StateLabel}";
        }
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs eventArgs)
    {
        _trayIcon?.Dispose();
        _viewModel?.Dispose();
    }
}
