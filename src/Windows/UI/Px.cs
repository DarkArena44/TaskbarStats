using System.Globalization;

namespace TaskbarStats.UI;

/// <summary>
/// Drawing helpers. All coordinates are pixels of the 2x reference screenshots,
/// so numbers in the panels can be compared directly with the pictures.
/// Without a drawing surface it only measures.
/// "pixelsPerDip" is the scale of the screen: text is placed on its whole pixels, or it looks blurred.
/// </summary>
public sealed class Px(DrawingContext? dc, double pixelsPerDip)
{
    static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    const double HalfCapHeight = 0.7 / 2;

    public static SolidColorBrush Brush(string hex, double opacity = 1)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

    /// <summary>Vertical gradient in absolute coordinates.</summary>
    public static Brush Gradient(double y0, double y1, Color c0, Color c1)
    {
        var b = new LinearGradientBrush(c0, c1, new Point(0, y0), new Point(0, y1)) { MappingMode = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    public static Pen Pen(Brush b, double width, bool round = true)
    {
        var cap = round ? PenLineCap.Round : PenLineCap.Flat;
        var p = new Pen(b, width) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    double Snap(double v) => Math.Round(v * pixelsPerDip) / pixelsPerDip;

    /// <summary>Ideal keeps the true shape and spacing of the letters, as Windows 11 does in its own windows.</summary>
    static FormattedText Format(string s, TextStyle st, Brush brush, double pixelsPerDip) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Font, FontStyles.Normal, st.Strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            st.Size, brush, null, TextFormattingMode.Ideal, pixelsPerDip);

    /// <summary>Cancels the 0.5 scale of the views, and puts the baseline on a whole pixel.</summary>
    void DrawAtRealSize(FormattedText ft, double left, double top)
    {
        if (dc is null) return;
        dc.PushTransform(new ScaleTransform(2, 2));
        dc.DrawText(ft, new Point(Snap(left), Snap(top + ft.Baseline) - ft.Baseline));
        dc.Pop();
    }

    public static double Width(string s, TextStyle st) => Format(s, st, Look.White, 1).WidthIncludingTrailingWhitespace * 2;

    /// <summary>Draws text whose capitals are centred on cy, shortened with "…" to maxWidth. Returns its width.</summary>
    public double Text(string s, double x, double cy, TextStyle st, Brush brush, Align align = Align.Left, double maxWidth = 0)
    {
        var ft = Format(s, st, brush, pixelsPerDip);
        if (maxWidth > 0)
        {
            ft.MaxTextWidth = maxWidth / 2;
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        double w = ft.WidthIncludingTrailingWhitespace;
        double left = x / 2 - align switch { Align.Center => w / 2, Align.Right => w, _ => 0 };
        DrawAtRealSize(ft, left, cy / 2 + HalfCapHeight * st.Size - ft.Baseline);
        return w * 2;
    }

    public void Box(double x, double y, double w, double h, double radius, Brush fill) =>
        dc?.DrawRoundedRectangle(fill, null, new Rect(x, y, w, h), radius, radius);

    public void Frame(Pen pen, double x, double y, double w, double h, double radius = 0, Brush? fill = null) =>
        dc?.DrawRoundedRectangle(fill, pen, new Rect(x, y, w, h), radius, radius);

    public void Ellipse(Brush? fill, Pen? pen, double cx, double cy, double rx, double ry) =>
        dc?.DrawEllipse(fill, pen, new Point(cx, cy), rx, ry);

    public void Image(ImageSource image, double x, double y, double w, double h) => dc?.DrawImage(image, new Rect(x, y, w, h));

    /// <summary>These three last until the matching Pop.</summary>
    public void Clip(double x, double y, double w, double h, double radius = 0) =>
        dc?.PushClip(new RectangleGeometry(new Rect(x, y, w, h), radius, radius));

    public void Move(double x, double y) => dc?.PushTransform(new TranslateTransform(x, y));

    public void Zoom(double scale) => dc?.PushTransform(new ScaleTransform(scale, scale));

    public void Pop() => dc?.Pop();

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
                    c.BeginFigure(At(start), false, false);
                    c.ArcTo(At(end), new Size(r, r), 0, end - start > 50, SweepDirection.Clockwise, true, false);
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
            c.BeginFigure(closed ? new Point(x0, baseline) : At(0), closed, closed);
            for (int i = closed ? 0 : 1; i < values.Count; i++) c.LineTo(At(i), true, true);
            if (closed) c.LineTo(new Point(right, baseline), true, true);
            return g;
        }
        dc?.DrawGeometry(fill, null, Build(true));
        dc?.DrawGeometry(null, line, Build(false));
    }
}
