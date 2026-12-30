using System.Globalization;

namespace TaskbarStats.UI;

/// <summary>
/// The same drawing helpers as on Windows: coordinates are pixels of the 2x reference screenshots.
/// Without a drawing surface it only measures.
/// </summary>
public sealed class Px(DrawingContext? dc, double pixelsPerDip)
{
    // Selawik is Microsoft's open font with the widths of Segoe UI, so the panels look as on Windows.
    static readonly Typeface Regular = new("avares://TaskbarStats/Fonts/Regular#Selawik"),
        Strong = new("avares://TaskbarStats/Fonts/Strong#Selawik Semibold", FontStyle.Normal, FontWeight.SemiBold);
    const double HalfCapHeight = 0.7 / 2;

    readonly Stack<DrawingContext.PushedState> _states = new();

    public static Brush Brush(string hex, double opacity = 1) => new SolidColorBrush(Hex(hex), opacity).ToImmutable();

    public static Color Hex(string s) => Color.Parse(s);

    /// <summary>Vertical gradient in absolute coordinates.</summary>
    public static Brush Gradient(double y0, double y1, Color c0, Color c1) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, y0, RelativeUnit.Absolute),
        EndPoint = new RelativePoint(0, y1, RelativeUnit.Absolute),
        GradientStops = { new GradientStop(c0, 0), new GradientStop(c1, 1) },
    }.ToImmutable();

    public static Pen Pen(Brush b, double width, bool round = true) =>
        new Avalonia.Media.Pen(b, width, null, round ? PenLineCap.Round : PenLineCap.Flat, PenLineJoin.Round).ToImmutable();

    double Snap(double v) => Math.Round(v * pixelsPerDip) / pixelsPerDip;

    static FormattedText Format(string s, TextStyle st, Brush brush) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, st.Strong ? Strong : Regular, st.Size, brush);

    public static double Width(string s, TextStyle st) => Format(s, st, Look.White).WidthIncludingTrailingWhitespace * 2;

    /// <summary>Draws text whose capitals are centred on cy, shortened with "…" to maxWidth. Returns its width.</summary>
    public double Text(string s, double x, double cy, TextStyle st, Brush brush, Align align = Align.Left, double maxWidth = 0)
    {
        var ft = Format(s, st, brush);
        if (maxWidth > 0)
        {
            ft.MaxTextWidth = maxWidth / 2;
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        double w = ft.WidthIncludingTrailingWhitespace;
        double left = x / 2 - align switch { Align.Center => w / 2, Align.Right => w, _ => 0 };
        // Cancels the 0.5 scale of the views, and puts the baseline on a whole pixel.
        Zoom(2);
        dc?.DrawText(ft, new Point(Snap(left), Snap(cy / 2 + HalfCapHeight * st.Size) - ft.Baseline));
        Pop();
        return w * 2;
    }

    public void Box(double x, double y, double w, double h, double radius, Brush fill) =>
        dc?.DrawRectangle(fill, null, new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), radius, radius);

    public void Frame(Pen pen, double x, double y, double w, double h, double radius = 0, Brush? fill = null) =>
        dc?.DrawRectangle(fill, pen, new Rect(x, y, w, h), radius, radius);

    public void Ellipse(Brush? fill, Pen? pen, double cx, double cy, double rx, double ry) =>
        dc?.DrawEllipse(fill, pen, new Point(cx, cy), rx, ry);

    public void Image(ImageSource image, double x, double y, double w, double h) => dc?.DrawImage(image, new Rect(x, y, w, h));

    /// <summary>These three last until the matching Pop.</summary>
    public void Clip(double x, double y, double w, double h, double radius = 0) => Push(d => d.PushClip(new RoundedRect(new Rect(x, y, w, h), radius)));

    public void Move(double x, double y) => Push(d => d.PushTransform(Matrix.CreateTranslation(x, y)));

    public void Zoom(double scale) => Push(d => d.PushTransform(Matrix.CreateScale(scale, scale)));

    void Push(Func<DrawingContext, DrawingContext.PushedState> push) { if (dc is not null) _states.Push(push(dc)); }

    public void Pop() { if (dc is not null) _states.Pop().Dispose(); }

    public void Line(Pen pen, params ReadOnlySpan<double> xy)
    {
        for (int i = 0; i + 3 < xy.Length; i += 2)
            dc?.DrawLine(pen, new Point(xy[i], xy[i + 1]), new Point(xy[i + 2], xy[i + 3]));
    }

    public void Path(Pen pen, string data, double x, double y)
    {
        Move(x, y);
        dc?.DrawGeometry(null, pen, Geometry.Parse(data));
        Pop();
    }

    /// <summary>Ring with round ends. The first segment starts at the top and lies over the next one.</summary>
    public void Ring(double cx, double cy, double outer, Brush track, params (double Percent, Brush Brush)[] segments)
    {
        const double thickness = 20;
        double r = outer - thickness / 2;
        Ellipse(null, Pen(track, thickness), cx, cy, r, r);

        Point At(double percent)
        {
            double a = percent / 100 * 2 * Math.PI;
            return new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
        }

        double end = Math.Min(99.99, segments.Sum(s => s.Percent));
        foreach (var (percent, brush) in segments.Reverse())
        {
            double start = Math.Max(0, end - percent);
            if (end - start > 0.2)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(At(start), false);
                    c.ArcTo(At(end), new Size(r, r), 0, end - start > 50, SweepDirection.Clockwise);
                    c.EndFigure(false);
                }
                dc?.DrawGeometry(null, Pen(brush, thickness), g);
            }
            end = start;
        }
    }

    /// <summary>History curve, right-aligned. "scale" is the value that reaches full height; negative height draws downwards.</summary>
    public void Chart(IReadOnlyList<double> values, double left, double right, double baseline, double height, double scale, Brush fill, Pen line)
    {
        if (values.Count < 2) return;
        double step = (right - left) / (History.Length - 1);
        double x0 = right - (values.Count - 1) * step;
        Point At(int i) => new(x0 + i * step, baseline - height * Math.Clamp(values[i] / scale, 0, 1));

        StreamGeometry Build(bool closed)
        {
            var g = new StreamGeometry();
            using var c = g.Open();
            c.BeginFigure(closed ? new Point(x0, baseline) : At(0), closed);
            for (int i = closed ? 0 : 1; i < values.Count; i++) c.LineTo(At(i));
            if (closed) c.LineTo(new Point(right, baseline));
            c.EndFigure(closed);
            return g;
        }
        dc?.DrawGeometry(fill, null, Build(true));
        dc?.DrawGeometry(null, line, Build(false));
    }
}
