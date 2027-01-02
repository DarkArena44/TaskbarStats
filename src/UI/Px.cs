using System.Globalization;

namespace TaskbarStats.UI;

/// <summary>
/// Drawing helpers. All coordinates are pixels of the 2x reference screenshots,
/// so numbers in the panels can be compared directly with the pictures.
/// Without a drawing surface it only measures.
/// "pixelsPerDip" is the scale of the screen: text is placed on its whole pixels, or it looks blurred.
/// </summary>
public sealed class Px(Canvas? canvas, double pixelsPerDip)
{
    const double HalfCapHeight = 0.7 / 2;

    public static Brush Brush(string hex, double opacity = 1) => new(Color.Parse(hex), opacity);

    public static Color Hex(string s) => Color.Parse(s);

    /// <summary>Vertical gradient in absolute coordinates.</summary>
    public static Brush Gradient(double y0, double y1, Color c0, Color c1) => new(c0) { End = c1, Y0 = y0, Y1 = y1, IsGradient = true };

    public static Pen Pen(Brush b, double width, bool round = true) => new(b, width, round);

    double Snap(double v) => Math.Round(v * pixelsPerDip) / pixelsPerDip;

    /// <summary>On screens with few pixels, the sides of a box are on whole ones, or they look blurred.</summary>
    double Edge(double v) => pixelsPerDip < 2 ? Math.Round(v / 2 * pixelsPerDip) / pixelsPerDip * 2 : v;

    public static double Width(string s, TextStyle st) => Letters.Lay(s, st).Width * 2;

    /// <summary>Draws text whose capitals are centred on cy, shortened with "…" to maxWidth. Returns its width.</summary>
    public double Text(string s, double x, double cy, TextStyle st, Brush brush, Align align = Align.Left, double maxWidth = 0)
    {
        var line = Letters.Lay(s, st, Math.Max(0, maxWidth / 2));
        double w = line.Width;
        if (canvas is null) return w * 2;
        double left = x / 2 - align switch { Align.Center => w / 2, Align.Right => w, _ => 0 };
        // Cancels the 0.5 scale of the views, and puts the baseline on a whole pixel.
        canvas.Zoom(2);
        canvas.Text(line, Snap(left), Letters.ByTop(Snap(Letters.ByTop(cy / 2 + HalfCapHeight * st.Size, st)), st), brush);
        canvas.Pop();
        return w * 2;
    }

    public void Box(double x, double y, double w, double h, double radius, Brush fill) => canvas?.Rectangle(fill, null, Edge(x), Edge(y), Edge(x + w) - Edge(x), Edge(y + h) - Edge(y), radius);

    public void Frame(Pen pen, double x, double y, double w, double h, double radius = 0, Brush? fill = null) => canvas?.Rectangle(fill, pen, x, y, w, h, radius);

    public void Ellipse(Brush? fill, Pen? pen, double cx, double cy, double rx, double ry) => canvas?.Ellipse(fill, pen, cx, cy, rx, ry);

    public void Image(Picture image, double x, double y, double w, double h) => canvas?.Image(image, x, y, w, h);

    /// <summary>These three last until the matching Pop.</summary>
    public void Clip(double x, double y, double w, double h, double radius = 0) => canvas?.Clip(x, y, w, h, radius);

    public void Move(double x, double y) => canvas?.Move(x, y);

    public void Zoom(double scale) => canvas?.Zoom(scale);

    public void Pop() => canvas?.Pop();

    public void Line(Pen pen, params ReadOnlySpan<double> xy)
    {
        for (int i = 0; i + 3 < xy.Length; i += 2) canvas?.Line(pen, xy[i], xy[i + 1], xy[i + 2], xy[i + 3]);
    }

    public void Path(Pen pen, string data, double x, double y)
    {
        if (canvas is null) return;
        canvas.Move(x, y);
        Parse(data, canvas.Shape());
        canvas.Draw(null, pen);
        canvas.Pop();
    }

    /// <summary>Adds "M0,1 L2,3 H4 V5 A6,7 0 1 1 8,9" to a shape.</summary>
    static void Parse(string data, Outline shape)
    {
        int i = 0;
        double Next()
        {
            while (data[i] is ' ' or ',') i++;
            int start = i++;
            while (i < data.Length && (char.IsAsciiDigit(data[i]) || data[i] == '.')) i++;
            return double.Parse(data.AsSpan(start, i - start), CultureInfo.InvariantCulture);
        }
        double x = 0, y = 0;
        while (i < data.Length)
            switch (data[i++])
            {
                case 'M':
                    (x, y) = (Next(), Next());
                    shape.Start((float)x, (float)y, false);
                    break;
                case 'L':
                    (x, y) = (Next(), Next());
                    shape.Line((float)x, (float)y);
                    break;
                case 'H':
                    x = Next();
                    shape.Line((float)x, (float)y);
                    break;
                case 'V':
                    y = Next();
                    shape.Line((float)x, (float)y);
                    break;
                case 'A':
                    var (rx, ry, _, large, clockwise) = (Next(), Next(), Next(), Next(), Next());
                    (x, y) = (Next(), Next());
                    shape.ArcTo((float)x, (float)y, (float)rx, (float)ry, large != 0, clockwise != 0);
                    break;
            }
    }

    /// <summary>Ring with round ends. The first segment starts at the top and lies over the next one.</summary>
    public void Ring(double cx, double cy, double outer, Brush track, params ReadOnlySpan<(double Percent, Brush Brush)> segments)
    {
        if (canvas is null) return;
        const double thickness = 20;
        double r = outer - thickness / 2;
        Ellipse(null, Pen(track, thickness), cx, cy, r, r);

        Point At(double percent)
        {
            double a = percent / 100 * 2 * Math.PI;
            return new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
        }

        double sum = 0;
        foreach (var segment in segments) sum += segment.Percent;
        double end = Math.Min(99.99, sum);
        for (int i = segments.Length - 1; i >= 0; i--)
        {
            double start = Math.Max(0, end - segments[i].Percent);
            if (end - start > 0.2)
            {
                Point from = At(start), to = At(end);
                var shape = canvas.Shape();
                shape.Start((float)from.X, (float)from.Y, false);
                shape.ArcTo((float)to.X, (float)to.Y, (float)r, (float)r, end - start > 50, true);
                canvas.Draw(null, Pen(segments[i].Brush, thickness));
            }
            end = start;
        }
    }

    /// <summary>History curve, right-aligned. "scale" is the value that reaches full height; negative height draws downwards.</summary>
    public void Chart(IReadOnlyList<double> values, double left, double right, double baseline, double height, double scale, Brush fill, Pen line)
    {
        if (values.Count < 2 || canvas is null) return;
        double step = (right - left) / (History.Length - 1);
        double x0 = right - (values.Count - 1) * step;
        float X(int i) => (float)(x0 + i * step);
        float Y(int i) => (float)(baseline - height * Math.Clamp(values[i] / scale, 0, 1));

        var shape = canvas.Shape();
        shape.Start((float)x0, (float)baseline, true);
        for (int i = 0; i < values.Count; i++) shape.Line(X(i), Y(i));
        shape.Line((float)right, (float)baseline);
        canvas.Draw(fill, null);

        shape = canvas.Shape();
        shape.Start(X(0), Y(0), false);
        for (int i = 1; i < values.Count; i++) shape.Line(X(i), Y(i));
        canvas.Draw(null, line);
    }
}
