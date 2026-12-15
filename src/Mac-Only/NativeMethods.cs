using System.Runtime.InteropServices;

namespace SilentTyper.Platform.MacOS;

internal static class NativeMethods
{
    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";

    internal const uint CgEventTapHid = 0;
    internal const uint CgEventTapSession = 1;
    internal const uint CgHeadInsertEventTap = 0;
    internal const uint CgEventTapDefault = 0;
    internal const int CgEventSourceStateHidSystemState = 1;

    internal const uint CgEventLeftMouseDown = 1;
    internal const uint CgEventRightMouseDown = 3;
    internal const uint CgEventKeyDown = 10;
    internal const uint CgEventKeyUp = 11;
    internal const uint CgEventFlagsChanged = 12;
    internal const uint CgEventScrollWheel = 22;
    internal const uint CgEventOtherMouseDown = 25;
    internal const uint CgEventTapDisabledByTimeout = 0xFFFFFFFE;
    internal const uint CgEventTapDisabledByUserInput = 0xFFFFFFFF;

    internal const uint CgKeyboardEventKeycode = 9;
    internal const uint CgEventSourceUnixProcessId = 41;
    internal const uint CgEventSourceUserData = 42;

    internal const ulong CgEventFlagMaskShift = 1UL << 17;
    internal const ulong CgEventFlagMaskControl = 1UL << 18;
    internal const ulong CgEventFlagMaskAlternate = 1UL << 19;
    internal const ulong CgEventFlagMaskCommand = 1UL << 20;

    internal const uint CgWindowListOptionOnScreenOnly = 1 << 0;
    internal const uint CgWindowListOptionIncludingWindow = 1 << 3;
    internal const uint CgWindowListExcludeDesktopElements = 1 << 4;
    internal const uint CgNullWindowId = 0;
    internal const int CfNumberSInt32Type = 3;
    internal const int CfNumberDoubleType = 13;
    internal const uint CfStringEncodingUtf8 = 0x08000100;

    internal const uint CarbonCommandKey = 1 << 8;
    internal const uint CarbonShiftKey = 1 << 9;
    internal const uint CarbonOptionKey = 1 << 11;
    internal const uint CarbonControlKey = 1 << 12;
    internal const uint EventHotKeyPressed = 6;

    internal const uint IoMessageCanSystemSleep = 0xE0000270;
    internal const uint IoMessageSystemWillSleep = 0xE0000280;

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventTypeSpec
    {
        internal uint EventClass;
        internal uint EventKind;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventHotKeyId
    {
        internal uint Signature;
        internal uint Id;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int CarbonEventHandler(nint nextHandler, nint eventReference, nint userData);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint EventTapCallback(nint proxy, uint type, nint eventReference, nint userData);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void PowerCallback(nint referenceContext, uint service, uint messageType, nint messageArgument);

    [DllImport(ApplicationServices)]
    private static extern nint AXUIElementCreateApplication(int pid);

    [DllImport(ApplicationServices)]
    private static extern int AXUIElementCopyAttributeValue(nint app, nint attribute, out nint value);

    [DllImport(ApplicationServices)]
    private static extern int AXUIElementSetMessagingTimeout(nint app, float seconds);

    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CFEqual(WindowRef first, WindowRef second);

    internal sealed class WindowRef(nint value) : System.Runtime.InteropServices.SafeHandle(value, true)
    {
        public override bool IsInvalid => handle == 0;
        protected override bool ReleaseHandle()
        {
            CFRelease(handle);
            return true;
        }
    }

    [DllImport(CoreFoundation)]
    internal static extern nuint CFGetTypeID(nint value);
    [DllImport(CoreFoundation)]
    internal static extern nuint CFStringGetTypeID();

    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXValueGetValue(nint value, int type, out Range range);
    [StructLayout(LayoutKind.Sequential)]
    private struct Range { public nint Location, Length; }

    internal static string? FieldAttribute(WindowRef field, string name, bool lengthOnly = false)
    {
        var key = CFStringCreateWithCString(0, name, CfStringEncodingUtf8);
        if (key == 0) return null;
        try
        {
            var handle = field.DangerousGetHandle();
            AXUIElementSetMessagingTimeout(handle, 0.06f);
            if (AXUIElementCopyAttributeValue(handle, key, out var value) != 0 || value == 0) return null;
            try
            {
                // kAXValueCFRangeType = 4. Inspect only the length, never the selected text.
                if (lengthOnly) return AXValueGetValue(value, 4, out var range) && range.Length > 0 ? "selected" : null;
                if (CFGetTypeID(value) != CFStringGetTypeID()) return null;

                var buffer = new byte[128];
                if (!CFStringGetCString(value, buffer, buffer.Length, CfStringEncodingUtf8)) return null;
                return System.Text.Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
            }
            finally { CFRelease(value); }
        }
        finally { CFRelease(key); GC.KeepAlive(field); }
    }

    internal static WindowRef? FocusedWindow(int pid, string attribute = "AXFocusedWindow")
    {
        var app = AXUIElementCreateApplication(pid);
        if (app == 0) return null;
        var key = CFStringCreateWithCString(0, attribute, CfStringEncodingUtf8);
        try
        {
            AXUIElementSetMessagingTimeout(app, 0.08f);
            return key != 0 && AXUIElementCopyAttributeValue(app, key, out var window) == 0 && window != 0
                ? new WindowRef(window) : null;
        }
        finally
        {
            if (key != 0) CFRelease(key);
            CFRelease(app);
        }
    }

    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool AXIsProcessTrusted();

    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrustedWithOptions(nint options);

    [DllImport(CoreFoundation)]
    private static extern nint CFDictionaryCreate(
        nint allocator, nint[] keys, nint[] values, nint count, nint keyCallbacks, nint valueCallbacks);

    // Asks macOS to show its Accessibility prompt (and list SilentTyper in
    // System Settings) if the app is not trusted yet.
    internal static bool PromptForAccessibility()
    {
        var coreFoundation = NativeLibrary.Load(CoreFoundation);
        var trueValue = Marshal.ReadIntPtr(NativeLibrary.GetExport(coreFoundation, "kCFBooleanTrue"));
        var keyCallbacks = NativeLibrary.GetExport(coreFoundation, "kCFTypeDictionaryKeyCallBacks");
        var valueCallbacks = NativeLibrary.GetExport(coreFoundation, "kCFTypeDictionaryValueCallBacks");
        var key = CFStringCreateWithCString(0, "AXTrustedCheckOptionPrompt", CfStringEncodingUtf8);
        var options = CFDictionaryCreate(0, [key], [trueValue], 1, keyCallbacks, valueCallbacks);
        try
        {
            return AXIsProcessTrustedWithOptions(options);
        }
        finally
        {
            if (options != 0) CFRelease(options);
            if (key != 0) CFRelease(key);
        }
    }

    internal static string? MainBundleIdentifier()
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            var bundle = ObjcSendPointer(objc_getClass("NSBundle"), sel_registerName("mainBundle"));
            var id = ObjcSendPointer(bundle, sel_registerName("bundleIdentifier"));
            return Marshal.PtrToStringUTF8(ObjcSendPointer(id, sel_registerName("UTF8String")));
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjC)]
    private static extern nint objc_getClass(string name);

    [DllImport(ObjC)]
    private static extern nint sel_registerName(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint ObjcSendPointer(nint receiver, nint selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern int ObjcSendInt(nint receiver, nint selector);

    [DllImport(ObjC)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(ObjC)]
    private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint SendPointerArgument(nint receiver, nint selector, nint argument);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SetImage(nint receiver, nint selector, nint image);

    [DllImport(ObjC)]
    private static extern void objc_release(nint value);

    // Finder reads Info.plist. Set the running Dock image too, after Avalonia
    // has initialized NSApplication, even when Launch Services cached an old icon.
    internal static void SetDockIcon()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "SilentTyper.icns"));
        if (!File.Exists(path)) return;
        var app = ObjcSendPointer(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        var file = CFStringCreateWithCString(0, path, CfStringEncodingUtf8);
        if (file == 0) return;
        nint image = 0;
        try
        {
            var allocated = ObjcSendPointer(objc_getClass("NSImage"), sel_registerName("alloc"));
            image = SendPointerArgument(allocated, sel_registerName("initWithContentsOfFile:"), file);
            if (image != 0) SetImage(app, sel_registerName("setApplicationIconImage:"), image);
        }
        finally
        {
            if (image != 0) objc_release(image);
            CFRelease(file);
        }
    }

    // Looked up on first use (not at type load) so tests on Windows still work.
    private static readonly Lazy<(nint Workspace, nint Shared, nint Frontmost, nint Pid)> Objc = new(() => (
        objc_getClass("NSWorkspace"),
        sel_registerName("sharedWorkspace"),
        sel_registerName("frontmostApplication"),
        sel_registerName("processIdentifier")));

    // Process id of the app macOS considers active (the one receiving keys).
    // Cheap enough to call on every keystroke. Returns 0 if unknown.
    internal static int GetFrontmostProcessId()
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            var (workspaceClass, shared, frontmost, pid) = Objc.Value;
            var workspace = ObjcSendPointer(workspaceClass, shared);
            if (workspace == 0) return 0;
            var application = ObjcSendPointer(workspace, frontmost);
            return application == 0 ? 0 : ObjcSendInt(application, pid);
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int kill(int pid, int signal);

    // Signal 0 checks that a process exists without touching it.
    internal static bool ProcessExists(int processId) =>
        processId > 0 && (kill(processId, 0) == 0 || Marshal.GetLastPInvokeError() == 1 /* EPERM */);

    [DllImport(CoreGraphics)]
    internal static extern void CGEventSetFlags(nint eventReference, ulong flags);

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CGPreflightListenEventAccess();

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CGRequestListenEventAccess();

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CGPreflightPostEventAccess();

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CGRequestPostEventAccess();

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CGEventSourceKeyState(int stateId, ushort keyCode);

    [DllImport(CoreGraphics)]
    internal static extern nint CGEventCreateKeyboardEvent(
        nint source,
        ushort virtualKey,
        [MarshalAs(UnmanagedType.I1)] bool keyDown);

    [DllImport(CoreGraphics)]
    internal static extern void CGEventKeyboardSetUnicodeString(
        nint eventReference,
        nuint stringLength,
        [In, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2)] char[] unicodeString);

    [DllImport(CoreGraphics)]
    internal static extern void CGEventSetIntegerValueField(nint eventReference, uint field, long value);

    [DllImport(CoreGraphics)]
    internal static extern long CGEventGetIntegerValueField(nint eventReference, uint field);

    [DllImport(CoreGraphics)]
    internal static extern ulong CGEventGetFlags(nint eventReference);

    [DllImport(CoreGraphics)]
    internal static extern void CGEventPost(uint tapLocation, nint eventReference);

    [DllImport(CoreGraphics)]
    internal static extern nint CGEventTapCreate(
        uint tap,
        uint place,
        uint options,
        ulong eventsOfInterest,
        EventTapCallback callback,
        nint userInfo);

    [DllImport(CoreGraphics)]
    internal static extern void CGEventTapEnable(nint tap, [MarshalAs(UnmanagedType.I1)] bool enable);

    [DllImport(CoreGraphics)]
    internal static extern nint CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);

    [DllImport(CoreFoundation)]
    internal static extern void CFRelease(nint value);

    [DllImport(CoreFoundation)]
    internal static extern nint CFStringCreateWithCString(
        nint allocator,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string value,
        uint encoding);

    [DllImport(CoreFoundation)]
    internal static extern nint CFArrayGetCount(nint array);

    [DllImport(CoreFoundation)]
    internal static extern nint CFArrayGetValueAtIndex(nint array, nint index);

    [DllImport(CoreFoundation)]
    internal static extern nint CFDictionaryGetValue(nint dictionary, nint key);

    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CFNumberGetValue(nint number, int numberType, out int value);

    [DllImport(CoreFoundation, EntryPoint = "CFNumberGetValue")]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CFNumberGetDoubleValue(nint number, int numberType, out double value);

    [DllImport(CoreFoundation)]
    internal static extern nint CFStringGetLength(nint value);

    [DllImport(CoreFoundation)]
    internal static extern nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);

    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool CFStringGetCString(nint value, byte[] buffer, nint bufferSize, uint encoding);

    [DllImport(CoreFoundation)]
    internal static extern nint CFMachPortCreateRunLoopSource(nint allocator, nint port, nint order);

    [DllImport(CoreFoundation)]
    internal static extern nint CFRunLoopGetCurrent();

    [DllImport(CoreFoundation)]
    internal static extern void CFRunLoopAddSource(nint runLoop, nint source, nint mode);

    [DllImport(CoreFoundation)]
    internal static extern void CFRunLoopRun();

    [DllImport(CoreFoundation)]
    internal static extern void CFRunLoopStop(nint runLoop);

    [DllImport(Carbon)]
    internal static extern nint GetApplicationEventTarget();

    [DllImport(Carbon)]
    internal static extern int InstallEventHandler(
        nint target,
        CarbonEventHandler handler,
        uint eventTypeCount,
        [In] EventTypeSpec[] eventTypes,
        nint userData,
        out nint handlerReference);

    [DllImport(Carbon)]
    internal static extern int RemoveEventHandler(nint handlerReference);

    [DllImport(Carbon)]
    internal static extern int RegisterEventHotKey(
        uint hotKeyCode,
        uint hotKeyModifiers,
        EventHotKeyId hotKeyId,
        nint target,
        uint options,
        out nint hotKeyReference);

    [DllImport(Carbon)]
    internal static extern int UnregisterEventHotKey(nint hotKeyReference);

    [DllImport(Carbon)]
    internal static extern int GetEventParameter(
        nint eventReference,
        uint parameterName,
        uint desiredType,
        nint actualType,
        uint bufferSize,
        nint actualSize,
        out EventHotKeyId hotKeyId);

    [DllImport(IOKit)]
    internal static extern uint IORegisterForSystemPower(
        nint referenceContext,
        out nint notificationPort,
        PowerCallback callback,
        out uint notifier);

    [DllImport(IOKit)]
    internal static extern nint IONotificationPortGetRunLoopSource(nint notificationPort);

    [DllImport(IOKit)]
    internal static extern void IONotificationPortDestroy(nint notificationPort);

    [DllImport(IOKit)]
    internal static extern int IODeregisterForSystemPower(ref uint notifier);

    [DllImport(IOKit)]
    internal static extern int IOAllowPowerChange(uint rootPort, nint notificationId);

    [DllImport(IOKit)]
    internal static extern int IOServiceClose(uint connection);

    [DllImport(AppKit)]
    internal static extern void NSBeep();
}
