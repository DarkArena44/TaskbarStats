using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

/// <summary>Finds the Windows taskbar and the free place at its left end.</summary>
public static unsafe class Taskbar
{
    public static nint Find() => Win32.FindWindowW("Shell_TrayWnd", null);

    public static bool TryGetRect(nint window, out Bounds rect)
    {
        Bounds r;
        bool ok = Win32.GetWindowRect(window, &r) != 0;
        rect = ok ? r : default;
        return ok && r.Width > 0;
    }

    public static double Scale(nint window) => Math.Max(96, Win32.GetDpiForWindow(window)) / 96.0;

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
        Guid id = new("ff48dba4-60ef-4201-aa87-54103eef594e"), type = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"); // CUIAutomation, IUIAutomation
        nint automation = 0, root = 0;
        try
        {
            if (Win32.CoCreateInstance(&id, 0, 1, &type, &automation) < 0) return null;
            if (((delegate* unmanaged<nint, nint, nint*, int>)Com.Method(automation, 6))(automation, taskbar, &root) < 0 || root == 0) return null;
            int middle = bar.Left + bar.Width / 2;
            if (!TryFind(automation, root, "WidgetsButton", out var widgets) || !TryFind(automation, root, "StartButton", out var start)) return null;
            if (widgets is { } w && w.Left < middle) left = w.Right - bar.Left;
            if (start is { } s) firstButton = s.Left - bar.Left;
        }
        finally
        {
            Com.Release(root);
            Com.Release(automation);
        }
        if (firstButton - left >= small) return (left, firstButton - left >= large);
        if (firstButton is null && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return null;

        nint tray = Win32.FindWindowExW(taskbar, 0, "TrayNotifyWnd", null);
        return (tray != 0 && TryGetRect(tray, out var t) ? Math.Max(0, t.Left - bar.Left - small) : left, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Variant
    {
        public long Type;
        public nint Value, Rest;
    }

    /// <summary>False when the taskbar does not answer. No place: there is no such button.</summary>
    static bool TryFind(nint automation, nint root, string automationId, out Bounds? place)
    {
        place = null;
        nint condition = 0, found = 0;
        var text = new Variant { Type = 8 /* VT_BSTR */, Value = Marshal.StringToBSTR(automationId) };
        try
        {
            if (((delegate* unmanaged<nint, int, Variant, nint*, int>)Com.Method(automation, 23))(automation, 30011 /* AutomationId */, text, &condition) < 0) return false;
            if (((delegate* unmanaged<nint, int, nint, nint*, int>)Com.Method(root, 5))(root, 4 /* descendants */, condition, &found) < 0) return false;
            if (found == 0) return true;
            Bounds bounds;
            if (((delegate* unmanaged<nint, Bounds*, int>)Com.Method(found, 43))(found, &bounds) < 0) return false;
            if (bounds.Width > 0 && bounds.Height > 0) place = bounds;
            return true;
        }
        finally
        {
            Com.Release(found);
            Com.Release(condition);
            Marshal.FreeBSTR(text.Value);
        }
    }

    /// <summary>True while a game, film or presentation covers the taskbar's screen.</summary>
    public static bool IsCoveredByFullScreen(nint taskbar)
    {
        nint front = Win32.GetForegroundWindow();
        if (!TryGetRect(front, out var w)) return false;
        var screen = Monitor(taskbar).Monitor;
        if (w.Left > screen.Left || w.Top > screen.Top || w.Right < screen.Right || w.Bottom < screen.Bottom) return false;
        char* name = stackalloc char[64];
        if (new string(name, 0, Win32.GetClassNameW(front, name, 64)) is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        // 2 = busy (full screen), 3 = Direct3D full screen, 4 = presentation mode.
        int state;
        return Win32.SHQueryUserNotificationState(&state) == 0 && state is >= 2 and <= 4;
    }

    static Win32.MonitorInfo Monitor(nint window)
    {
        var info = new Win32.MonitorInfo { Size = sizeof(Win32.MonitorInfo) };
        Win32.GetMonitorInfoW(Win32.MonitorFromWindow(window, 1), &info);
        return info;
    }

    public static Bounds WorkArea(nint window) => Monitor(window).Work;

    public static void Move(nint window, int x, int y) =>
        Win32.SetWindowPos(window, 0, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010 /* NOSIZE, NOZORDER, NOACTIVATE */);
}
