using System.Runtime.InteropServices;

namespace SilentTyper.Platform.MacOS;

public sealed class SessionPanel : IDisposable
{
    private const string Library = "libSessionPanel.dylib";
    public delegate void Callback(int command);
    private readonly Callback _callback;
    private static volatile int _window, _menu;

    [DllImport(Library)] private static extern void STCreate(Callback callback);
    [DllImport(Library)] private static extern int STUpdate(int state, string text, int floating, int enabled);
    [DllImport(Library)] private static extern int STMenuWindow();
    [DllImport(Library)] private static extern int STNonActivating();
    [DllImport(Library)] private static extern void STClose();

    public SessionPanel(Callback callback)
    {
        _callback = callback;
        STCreate(_callback);
        _menu = STMenuWindow();
    }

    [DllImport(Library, EntryPoint = "STRequestNotifications")] public static extern void RequestNotifications();
    [DllImport(Library, EntryPoint = "STNotify")] public static extern void Notify();

    [DllImport(Library)] private static extern int STIncreasedContrast();
    [DllImport(Library)] private static extern int STReduceMotion();
    public static bool ReduceMotion => STReduceMotion() != 0;
    public static bool IncreasedContrast => STIncreasedContrast() != 0;

    public bool NonActivating => STNonActivating() != 0;
    public void Update(int state, string text, bool floating, bool enabled) =>
        _window = STUpdate(state, text, floating ? 1 : 0, enabled ? 1 : 0);

    internal static bool IsControl(long window) => window > 0 && (window == _window || window == _menu);

    public void Dispose()
    {
        _window = _menu = 0;
        STClose();
        GC.KeepAlive(_callback);
    }
}
