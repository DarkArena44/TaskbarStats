using System.Collections.Concurrent;

namespace TaskbarStats.UI;

/// <summary>Line icons drawn around their centre, and real icons of running programs.</summary>
public static partial class Icons
{
    static readonly Pen Thin = Px.Pen(Look.Sub, 2), Head = Px.Pen(Look.Icon, 2);

    public static void Pulse(Px p, double cx, double cy) =>
        p.Path(Thin, "M-12,1 H-6 L-3,-12 L1,12 L5,-6 L7,1 H12", cx, cy);

    public static void Clock(Px p, double cx, double cy)
    {
        p.Ellipse(null, Thin, cx, cy, 12, 12);
        p.Path(Thin, "M0,-8 V1 H-7", cx, cy);
    }

    public static void Memory(Px p, double cx, double cy)
    {
        p.Frame(Thin, cx - 12.5, cy - 8, 25, 16, 3);
        for (int i = -2; i <= 2; i++) p.Line(Thin, cx + i * 4, cy - 10, cx + i * 4, cy - 8);
        for (int i = -2; i <= 2; i++) p.Line(Thin, cx + i * 4, cy + 8, cx + i * 4, cy + 10);
    }

    public static void Chip(Px p, double cx, double cy)
    {
        p.Frame(Thin, cx - 10, cy - 10, 20, 20);
        p.Frame(Thin, cx - 5, cy - 5, 10, 10);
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
        p.Ellipse(null, Thin, cx, cy, 12, 12);
        p.Ellipse(null, Thin, cx, cy, 6, 12);
        p.Path(Thin, "M0,-12 V12 M-12,0 H12 M-10,-6 H10 M-10,6 H10", cx, cy);
    }

    public static void Gauge(Px p, double cx, double cy) =>
        p.Path(Thin, "M0,-12 V-8 M0,-12 A12,12 0 1 1 -8.5,-8.5 M-5,-5 L0,0", cx, cy);

    public static void Dot(Px p, double cx, double cy, bool filled) =>
        p.Ellipse(filled ? Look.Sub : null, Thin, cx, cy, 12, 12);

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
            p.Ellipse(null, Head, k, y, 3.5, 2.5);
        }
    }

    public static void Refresh(Px p, double cx, double cy) =>
        p.Path(Head, "M10.5,2 A10.5,10.5 0 1 1 3,-8 M-2,-14 L4.5,-8.5 L-1.5,-3.5", cx, cy + 1);

    static readonly Pen LightCross = Px.Pen(Look.White, 3), QuietCross = Px.Pen(Look.Icon, 2.5);

    public static void Cross(Px p, double cx, double cy, bool light)
    {
        p.Line(light ? LightCross : QuietCross, cx - 6, cy - 6, cx + 6, cy + 6);
        p.Line(light ? LightCross : QuietCross, cx - 6, cy + 6, cx + 6, cy - 6);
    }

    public static void Lock(Px p, double cx, double cy)
    {
        p.Path(Thin, "M-5,0 V-4 A5,5 0 0 1 5,-4 V0", cx, cy);
        p.Box(cx - 8, cy - 1, 16, 11, 2, Look.Sub);
    }

    static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly Queue<string> Wanted = [];
    static bool _loading;

    /// <summary>Asks for the icons of these programs, so they are ready when a panel opens.</summary>
    /// <summary>The icons that were asked for have come.</summary>
    public static event Action? Loaded;

    public static void Prepare(IEnumerable<ProcessStat> programs)
    {
        lock (Wanted)
        {
            foreach (var program in programs)
                if (program.Path is { } path && Cache.TryAdd(path, null)) Wanted.Enqueue(path);
            if (_loading || Wanted.Count == 0) return;
            _loading = true;
        }
        // The system can be slow to give an icon (antivirus, network drives), so never on the UI thread.
        Background.Run(() =>
        {
            while (true)
            {
                string? path;
                lock (Wanted)
                    if (!Wanted.TryDequeue(out path))
                    {
                        _loading = false;
                        break;
                    }
                try { Cache[path] = Load(path); }
                catch (Exception e) { System.Diagnostics.Trace.WriteLine($"Icon: {e.Message}"); }
            }
            Loaded?.Invoke();
        }, forShell: true);
    }

    public static void Program(Px p, string? path, double x, double cy)
    {
        if (path is not null && Cache.TryGetValue(path, out var image) && image is not null)
        {
            p.Image(image, x, cy - 10, 20, 20);
            return;
        }
        // A plain window, as Windows shows programs without an icon.
        p.Box(x + 1, cy - 8, 18, 16, 3, Look.Icon);
        p.Box(x + 3, cy - 3, 14, 9, 1, Look.Background);
    }
}
