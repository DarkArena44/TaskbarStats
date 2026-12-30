using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace TaskbarStats.UI;

/// <summary>Finds the Windows taskbar and the free place at its left end.</summary>
public static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    public static nint Find() => FindWindowW("Shell_TrayWnd", null);

    public static bool TryGetRect(nint window, out Rect rect) => GetWindowRect(window, out rect) && rect.Width > 0;

    public static double Scale(nint window) => Math.Max(96, GetDpiForWindow(window)) / 96.0;

    /// <summary>
    /// Offset from the taskbar's left edge where a strip of the given width fits: the left corner,
    /// after the weather button if there is one. If the Start button is there, just before the clock.
    /// Null while the taskbar is still loading. Uses UI Automation (slow): call it from a background thread.
    /// </summary>
    public static (int Offset, bool Large)? FindFreeOffset(nint taskbar, int small, int large)
    {
        if (!TryGetRect(taskbar, out var bar)) return null;
        int left = 0;
        int? firstButton = null;
        try
        {
            var root = AutomationElement.FromHandle(taskbar);
            int middle = bar.Left + bar.Width / 2;
            if (Bounds(root, "WidgetsButton") is { } widgets && widgets.Left < middle) left = (int)widgets.Right - bar.Left;
            if (Bounds(root, "StartButton") is { } start) firstButton = (int)start.Left - bar.Left;
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or TimeoutException or InvalidOperationException)
        {
            return null;
        }
        if (firstButton - left >= small) return (left, firstButton - left >= large);
        if (firstButton is null && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return null;

        nint tray = FindWindowExW(taskbar, 0, "TrayNotifyWnd", null);
        return (tray != 0 && TryGetRect(tray, out var t) ? Math.Max(0, t.Left - bar.Left - small) : left, false);
    }

    static System.Windows.Rect? Bounds(AutomationElement root, string id)
    {
        var e = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
        return e is null || e.Current.BoundingRectangle.IsEmpty ? null : e.Current.BoundingRectangle;
    }

    /// <summary>True while a game, film or presentation covers the taskbar's screen.</summary>
    public static bool IsCoveredByFullScreen(nint taskbar)
    {
        // 2 = busy (full screen), 3 = Direct3D full screen, 4 = presentation mode.
        if (SHQueryUserNotificationState(out int state) != 0 || state is < 2 or > 4) return false;
        nint front = GetForegroundWindow();
        var name = new StringBuilder(64);
        GetClassNameW(front, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetWindowRect(front, out var w) && GetMonitorInfoW(MonitorFromWindow(taskbar, 1), ref monitor)
            && w.Left <= monitor.Monitor.Left && w.Top <= monitor.Monitor.Top
            && w.Right >= monitor.Monitor.Right && w.Bottom >= monitor.Monitor.Bottom;
    }

    public static Rect WorkArea(nint window)
    {
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(MonitorFromWindow(window, 1), ref monitor);
        return monitor.Work;
    }

    public static void Move(nint window, int x, int y) =>
        SetWindowPos(window, 0, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010 /* NOSIZE, NOZORDER, NOACTIVATE */);

    /// <summary>Clicks do not take the focus and the window stays out of Alt+Tab.</summary>
    public static void MakePassive(nint window) =>
        SetWindowLongPtrW(window, -20, GetWindowLongPtrW(window, -20) | 0x08000000 | 0x80 /* NOACTIVATE, TOOLWINDOW */);

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, StringBuilder name, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
}
