using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TaskbarStats.UI;

/// <summary>Line icons drawn around their centre, and real icons of running programs.</summary>
public static class Icons
{
    static readonly Pen Thin = Px.Pen(Theme.Sub, 2), Head = Px.Pen(Theme.Icon, 2);

    public static void Bars(Px p, double cx, double cy)
    {
        p.Box(cx - 16, cy - 4, 9, 16, 2.5, Theme.Icon);
        p.Box(cx - 5, cy - 8, 10, 20, 2.5, Theme.Icon);
        p.Box(cx + 7, cy - 12, 9, 24, 2.5, Theme.Icon);
    }

    public static void Command(Px p, double cx, double cy) => p.Path(Px.Pen(Theme.Icon, 2.4),
        "M-5.5,-5.5 H5.5 V5.5 H-5.5 Z M-5.5,-5.5 H-9.7 A4.6,4.6 0 1 1 -5.5,-9.7 Z M5.5,-5.5 V-9.7 A4.6,4.6 0 1 1 9.7,-5.5 Z " +
        "M5.5,5.5 H9.7 A4.6,4.6 0 1 1 5.5,9.7 Z M-5.5,5.5 V9.7 A4.6,4.6 0 1 1 -9.7,5.5 Z", cx, cy);

    public static void Pulse(Px p, double cx, double cy) =>
        p.Path(Thin, "M-12,1 H-6 L-3,-12 L1,12 L5,-6 L7,1 H12", cx, cy);

    public static void Clock(Px p, double cx, double cy)
    {
        p.Dc.DrawEllipse(null, Thin, new Point(cx, cy), 12, 12);
        p.Path(Thin, "M0,-8 V1 H-7", cx, cy);
    }

    public static void Memory(Px p, double cx, double cy)
    {
        p.Dc.DrawRoundedRectangle(null, Thin, new Rect(cx - 12.5, cy - 8, 25, 16), 3, 3);
        for (int i = -2; i <= 2; i++) p.Line(Thin, cx + i * 4, cy - 10, cx + i * 4, cy - 8);
        for (int i = -2; i <= 2; i++) p.Line(Thin, cx + i * 4, cy + 8, cx + i * 4, cy + 10);
    }

    public static void Chip(Px p, double cx, double cy)
    {
        p.Dc.DrawRectangle(null, Thin, new Rect(cx - 10, cy - 10, 20, 20));
        p.Dc.DrawRectangle(null, Thin, new Rect(cx - 5, cy - 5, 10, 10));
        for (int i = -1; i <= 1; i++)
        {
            double d = i * 5;
            p.Line(Thin, cx + d, cy - 12, cx + d, cy - 10);
            p.Line(Thin, cx + d, cy + 10, cx + d, cy + 12);
            p.Line(Thin, cx - 12, cy + d, cx - 10, cy + d);
            p.Line(Thin, cx + 10, cy + d, cx + 12, cy + d);
        }
    }

    public static void Globe(Px p, double cx, double cy)
    {
        p.Dc.DrawEllipse(null, Thin, new Point(cx, cy), 12, 12);
        p.Dc.DrawEllipse(null, Thin, new Point(cx, cy), 6, 12);
        p.Path(Thin, "M0,-12 V12 M-12,0 H12 M-10,-6 H10 M-10,6 H10", cx, cy);
    }

    public static void Gauge(Px p, double cx, double cy) =>
        p.Path(Thin, "M0,-12 V-8 M0,-12 A12,12 0 1 1 -8.5,-8.5 M-5,-5 L0,0", cx, cy);

    public static void Dot(Px p, double cx, double cy, bool filled) =>
        p.Dc.DrawEllipse(filled ? Theme.Sub : null, Thin, new Point(cx, cy), 12, 12);

    /// <summary>half = half of the arrow length, wing = size of the head.</summary>
    public static void Arrow(Px p, double cx, double cy, bool up, Brush brush, double half, double wing, double width)
    {
        double s = up ? 1 : -1;
        var pen = Px.Pen(brush, width);
        p.Line(pen, cx, cy + half, cx, cy - half);
        p.Line(pen, cx - wing, cy - s * (half - wing), cx, cy - s * half, cx + wing, cy - s * (half - wing));
    }

    public static void Sliders(Px p, double cx, double cy)
    {
        ReadOnlySpan<double> knobs = [4, -4, 4];
        for (int i = 0; i < 3; i++)
        {
            double y = cy + (i - 1) * 8, k = cx + knobs[i];
            p.Line(Head, cx - 12, y, k - 4, y);
            p.Line(Head, k + 4, y, cx + 12, y);
            p.Dc.DrawEllipse(null, Head, new Point(k, y), 3.5, 2.5);
        }
    }

    public static void Refresh(Px p, double cx, double cy) =>
        p.Path(Head, "M10.5,2 A10.5,10.5 0 1 1 3,-8 M-2,-14 L4.5,-8.5 L-1.5,-3.5", cx, cy + 1);

    static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly BlockingCollection<string> Queue = [];

    static Icons()
    {
        // Windows can be slow to give an icon (antivirus, network drives), so never on the UI thread.
        var loader = new Thread(() => { foreach (var path in Queue.GetConsumingEnumerable()) Cache[path] = Load(path); })
        { IsBackground = true, Name = "Icons" };
        loader.SetApartmentState(ApartmentState.STA);
        loader.Start();
    }

    /// <summary>Asks for the icons of these programs, so they are ready when a panel opens.</summary>
    public static void Prepare(IEnumerable<ProcessStat> programs)
    {
        foreach (var program in programs)
            if (program.Path is { } path && Cache.TryAdd(path, null)) Queue.Add(path);
    }

    public static void Program(Px p, string? path, double x, double cy)
    {
        if (path is not null && Cache.TryGetValue(path, out var image) && image is not null)
        {
            p.Dc.DrawImage(image, new Rect(x, cy - 10, 20, 20));
            return;
        }
        // Same idea as the macOS generic "exec" icon.
        p.Box(x, cy - 10, 20, 20, 5, Px.Brush("#474949"));
        p.Box(x + 0.7, cy - 9.3, 18.6, 18.6, 4.5, Px.Brush("#1B1D1C"));
        var green = Px.Brush("#4F9850");
        for (int i = 0; i < 4; i++) p.Box(x + 4 + i * 3, cy - 6, 2, 2, 0, green);
    }

    static ImageSource? Load(string path)
    {
        var info = new ShFileInfo();
        if (SHGetFileInfoW(path, 0, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), 0x100 /* SHGFI_ICON */) == 0 || info.Icon == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e)
        {
            Trace.WriteLine($"Icon of {path}: {e.Message}");
            return null;
        }
        finally { DestroyIcon(info.Icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern nint SHGetFileInfoW(string path, uint attributes, ref ShFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(nint icon);
}
