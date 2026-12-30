using System.Runtime.InteropServices;

namespace TaskbarStats.Linux;

/// <summary>Questions for the screen server that Avalonia does not answer. Has its own connection.</summary>
internal static class X11
{
    private static readonly object Lock = new();
    private static readonly nint Display = Open();
    private static double _rate;
    private static long _nextRate;

    private static nint Open()
    {
        try { return XOpenDisplay(0); }
        catch (DllNotFoundException) { return 0; }
    }

    /// <summary>Refresh rate of the screen, 0 when unknown.</summary>
    public static double RefreshRate()
    {
        lock (Lock)
        {
            if (Display == 0 || Environment.TickCount64 < _nextRate) return _rate;
            _nextRate = Environment.TickCount64 + 30_000;
            try
            {
                nint info = XRRGetScreenInfo(Display, XDefaultRootWindow(Display));
                if (info == 0) return _rate;
                _rate = XRRConfigCurrentRate(info);
                XRRFreeScreenConfigInfo(info);
            }
            catch (DllNotFoundException) { /* no library: unknown */ }
            return _rate;
        }
    }

    public static PixelPoint Mouse()
    {
        lock (Lock)
        {
            if (Display == 0) return default;
            XQueryPointer(Display, XDefaultRootWindow(Display), out _, out _, out int x, out int y, out _, out _, out _);
            return new PixelPoint(x, y);
        }
    }

    /// <summary>True while a game, film or presentation fills the screen.</summary>
    public static bool IsFullScreen()
    {
        lock (Lock)
        {
            if (Display == 0) return false;
            var active = Property(XDefaultRootWindow(Display), "_NET_ACTIVE_WINDOW");
            return active.Length > 0 && active[0] != 0 && Property(active[0], "_NET_WM_STATE").Contains(XInternAtom(Display, "_NET_WM_STATE_FULLSCREEN", false));
        }
    }

    private static nint[] Property(nint window, string name)
    {
        if (XGetWindowProperty(Display, window, XInternAtom(Display, name, false), 0, 64, false, 0, out _, out int format, out nint count, out _, out nint data) != 0) return [];
        if (data == 0) return [];
        var values = new nint[format == 32 ? count : 0];
        Marshal.Copy(data, values, 0, values.Length);
        XFree(data);
        return values;
    }

    [DllImport("libX11.so.6")] private static extern nint XOpenDisplay(nint name);
    [DllImport("libX11.so.6")] private static extern nint XDefaultRootWindow(nint display);
    [DllImport("libX11.so.6")] private static extern nint XInternAtom(nint display, string name, bool onlyIfExists);
    [DllImport("libX11.so.6")] private static extern bool XQueryPointer(nint display, nint window, out nint root, out nint child, out int x, out int y, out int localX, out int localY, out uint buttons);
    [DllImport("libX11.so.6")] private static extern int XFree(nint data);
    [DllImport("libX11.so.6")]
    private static extern int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length, bool delete, nint type,
        out nint actualType, out int format, out nint count, out nint left, out nint data);
    [DllImport("libXrandr.so.2")] private static extern nint XRRGetScreenInfo(nint display, nint window);
    [DllImport("libXrandr.so.2")] private static extern short XRRConfigCurrentRate(nint info);
    [DllImport("libXrandr.so.2")] private static extern void XRRFreeScreenConfigInfo(nint info);
}
