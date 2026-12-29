using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>A text style. Sizes are in pixels of the 2x reference screenshots.</summary>
public sealed record TextStyle(double Size, FontWeight Weight, double ScaleX = 1);

public enum Align { Left, Center, Right }

/// <summary>
/// Drawing helpers. All coordinates are pixels of the 2x reference screenshots,
/// so numbers in the panels can be compared directly with the pictures.
/// </summary>
public sealed class Px(DrawingContext dc)
{
    static readonly FontFamily Font = new(new Uri("pack://application:,,,/"), "./fonts/#Inter, Segoe UI Variable, Segoe UI");
    const double HalfCapHeight = 0.727 / 2;

    public DrawingContext Dc => dc;

    public static SolidColorBrush Brush(string hex, double opacity = 1)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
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

    /// <summary>Draws text whose capitals are centred on cy. Too long: cut at clipRight, or shortened with "…" to maxWidth. Returns its width.</summary>
    public double Text(string s, double x, double cy, TextStyle st, Brush brush, Align align = Align.Left, double clipRight = 0, double maxWidth = 0)
    {
        var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Font, FontStyles.Normal, st.Weight, FontStretches.Normal), st.Size, brush, null, TextFormattingMode.Ideal, 2);
        if (maxWidth > 0)
        {
            ft.MaxTextWidth = maxWidth / st.ScaleX;
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        double w = ft.WidthIncludingTrailingWhitespace * st.ScaleX;
        double left = align switch { Align.Center => x - w / 2, Align.Right => x - w, _ => x };
        if (clipRight > 0) dc.PushClip(new RectangleGeometry(new Rect(left - 4, cy - st.Size, Math.Max(0, clipRight - left + 4), st.Size * 2)));
        dc.PushTransform(new MatrixTransform(st.ScaleX, 0, 0, 1, left, cy + HalfCapHeight * st.Size - ft.Baseline));
        dc.DrawText(ft, new Point());
        dc.Pop();
        if (clipRight > 0) dc.Pop();
        return w;
    }

    public void Box(double x, double y, double w, double h, double radius, Brush fill) =>
        dc.DrawRoundedRectangle(fill, null, new Rect(x, y, w, h), radius, radius);

    public void Line(Pen pen, params ReadOnlySpan<double> xy)
    {
        for (int i = 0; i + 3 < xy.Length; i += 2)
            dc.DrawLine(pen, new Point(xy[i], xy[i + 1]), new Point(xy[i + 2], xy[i + 3]));
    }

    public void Path(Pen pen, string data, double x, double y)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        dc.DrawGeometry(null, pen, Geometry.Parse(data));
        dc.Pop();
    }

    /// <summary>Ring with round ends. The first segment starts at the top and lies over the next one.</summary>
    public void Ring(double cx, double cy, double outer, Brush track, params (double Percent, Brush Brush)[] segments)
    {
        const double thickness = 20;
        double r = outer - thickness / 2;
        dc.DrawEllipse(null, Pen(track, thickness), new Point(cx, cy), r, r);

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
                dc.DrawGeometry(null, Pen(brush, thickness), g);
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
        dc.DrawGeometry(fill, null, Build(true));
        dc.DrawGeometry(null, line, Build(false));
    }
}

/// <summary>Rolling history of one value.</summary>
public sealed class History : List<double>
{
    public const int Length = 180;

    public void Push(double v)
    {
        if (Count == Length) RemoveAt(0);
        Add(v);
    }
}
