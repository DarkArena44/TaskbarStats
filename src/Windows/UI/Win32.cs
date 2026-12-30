using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

[StructLayout(LayoutKind.Sequential)]
public struct Bounds
{
    public int Left, Top, Right, Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
}

[StructLayout(LayoutKind.Sequential)]
public struct Spot(int x, int y)
{
    public int X = x, Y = y;
}

static unsafe class Win32
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Message
    {
        public nint Window;
        public uint Id;
        public nint W, L;
        public uint Time;
        public Spot Place;
        uint _private;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowClass
    {
        public int Size;
        public uint Style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* Menu, Name;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, SizeImage, X, Y, Used, Important;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TrackMouse
    {
        public int Size;
        public uint Flags;
        public nint Window;
        public uint Hover;
    }

    public const uint Destroy = 2, Activate = 6, SettingChange = 0x1A, SetCursorShape = 0x20, MouseActivate = 0x21, GetObject = 0x3D, KeyDown = 0x100,
        Timer = 0x113, MouseMove = 0x200, LeftDown = 0x201, LeftUp = 0x202, RightDown = 0x204, RightUp = 0x205, MouseWheel = 0x20A, CaptureChanged = 0x215,
        MouseLeave = 0x2A3, DpiChanged = 0x2E0, App = 0x8000;

    [DllImport("user32.dll")] public static extern ushort RegisterClassExW(WindowClass* c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint CreateWindowExW(uint extended, string name, string title, uint style, int x, int y, int w, int h, nint owner, nint menu, nint instance, nint data);
    [DllImport("user32.dll")] public static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] public static extern int DestroyWindow(nint window);
    [DllImport("user32.dll")] public static extern int ShowWindow(nint window, int how);
    [DllImport("user32.dll")] public static extern int PeekMessageW(Message* m, nint window, uint first, uint last, uint how);
    [DllImport("user32.dll")] public static extern int WaitMessage();
    [DllImport("user32.dll")] public static extern int TranslateMessage(Message* m);
    [DllImport("user32.dll")] public static extern nint DispatchMessageW(Message* m);
    [DllImport("user32.dll")] public static extern int PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] public static extern nint SetTimer(nint window, nint id, uint milliseconds, nint procedure);
    [DllImport("user32.dll")] public static extern int KillTimer(nint window, nint id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowExW(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll")] public static extern int GetClassNameW(nint window, char* name, int size);
    [DllImport("user32.dll")] public static extern int IsWindow(nint window);
    [DllImport("user32.dll")] public static extern int GetWindowRect(nint window, Bounds* rect);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] public static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(Spot place, uint flags);
    [DllImport("user32.dll")] public static extern int GetMonitorInfoW(nint monitor, MonitorInfo* info);
    [DllImport("user32.dll")] public static extern int SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32.dll")] public static extern nint SetCursor(nint cursor);
    [DllImport("user32.dll")] public static extern int GetCursorPos(Spot* place);
    [DllImport("user32.dll")] public static extern int TrackMouseEvent(TrackMouse* t);
    [DllImport("user32.dll")] public static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] public static extern int ReleaseCapture();
    [DllImport("user32.dll")] public static extern int SystemParametersInfoW(uint action, uint w, void* value, uint flags);
    [DllImport("user32.dll")] public static extern int SystemParametersInfoForDpi(uint action, uint w, void* value, uint flags, uint dpi);
    [DllImport("user32.dll")] public static extern int UpdateLayeredWindow(nint window, nint screen, Spot* place, Spot* size, nint source, Spot* from, uint key, uint* blend, uint flags);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateDIBSection(nint dc, BitmapHeader* header, uint usage, void** bits, nint section, uint offset);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] public static extern int DeleteObject(nint o);
    [DllImport("gdi32.dll")] public static extern int DeleteDC(nint dc);
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(int* state);
    [DllImport("kernel32.dll")] public static extern nint GetModuleHandleW(nint name);
    [DllImport("ole32.dll")] public static extern int CoInitializeEx(nint reserved, uint model);
    [DllImport("ole32.dll")] public static extern void CoUninitialize();
    [DllImport("ole32.dll")] public static extern int CoCreateInstance(Guid* id, nint outer, uint context, Guid* type, nint* o);
}
