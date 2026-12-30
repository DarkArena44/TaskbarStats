using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using static TaskbarStats.UI.Skia;

namespace TaskbarStats.UI;

/// <summary>A small picture, such as the icon of a program. It stays in the memory of Skia.</summary>
public sealed unsafe class Picture(uint[] pixels, int width, int height)
{
    public readonly int Width = width, Height = height;

    internal readonly nint Image = Copy(pixels, width, height);

    static nint Copy(uint[] pixels, int width, int height)
    {
        var info = new Skia.Image(width, height);
        fixed (uint* p = pixels) return sk_image_new_raster_copy(&info, p, width * 4);
    }

    ~Picture() => sk_image_unref(Image);
}

/// <summary>A shape made of lines and arcs.</summary>
public sealed class Outline
{
    internal readonly nint Path = sk_path_new();
    bool _closed;

    public void Clear()
    {
        sk_path_rewind(Path);
        _closed = false;
    }

    public void Start(float x, float y, bool closed)
    {
        sk_path_move_to(Path, x, y);
        _closed = closed;
    }

    public void Line(float x, float y) => sk_path_line_to(Path, x, y);

    public void ArcTo(float x, float y, float rx, float ry, bool large, bool clockwise) => sk_path_arc_to(Path, rx, ry, 0, large ? 1 : 0, clockwise ? 0 : 1, x, y);

    internal void End()
    {
        if (_closed) sk_path_close(Path);
        _closed = false;
    }
}

/// <summary>Where the views draw. Used by one thread at a time.</summary>
public sealed unsafe class Canvas : IDisposable
{
    static readonly nint Properties = sk_surfaceprops_new(0, 1 /* red, green, blue */), Paint = sk_paint_new(), Rounded = sk_rrect_new();
    static readonly Outline Path = new();

    readonly Stack<(double Scale, double X, double Y, bool Clip)> _states = new();
    nint _surface, _canvas;
    double _scale, _x, _y;
    uint* _pixels;
    int _width, _height, _stride;

    /// <summary>The pixels are right after End. "scale" is the number of pixels in a unit, "rowBytes" the size of a line of pixels in memory.</summary>
    public void Begin(uint* pixels, int width, int height, double scale, int rowBytes = 0)
    {
        End();
        _pixels = pixels;
        (_width, _height, _stride) = (width, height, rowBytes > 0 ? rowBytes / 4 : width);
        var image = new Skia.Image(width, height);
        _surface = sk_surface_new_raster_direct(&image, pixels, _stride * 4, 0, 0, Properties);
        if (_surface == 0) throw new InvalidOperationException($"No surface of {width} x {height}");
        _canvas = sk_surface_get_canvas(_surface);
        (_scale, _x, _y) = (scale, 0, 0);
        Place();
    }

    public void End()
    {
        if (_surface == 0) return;
        sk_surface_unref(_surface);
        _surface = _canvas = 0;
        _states.Clear();
        if (!RedFirst) return;
        for (int y = 0; y < _height; y++)
        {
            var row = MemoryMarshal.AsBytes(new Span<uint>(_pixels + y * _stride, _width));
            int x = 0;
            if (Vector128.IsHardwareAccelerated)
            {
                var order = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
                for (; x <= row.Length - 16; x += 16) Vector128.Shuffle(Vector128.Create<byte>(row[x..]), order).CopyTo(row[x..]);
            }
            for (; x < row.Length; x += 4) (row[x], row[x + 2]) = (row[x + 2], row[x]);
        }
    }

    public void Dispose() => End();

    void Place() => Place(_x, _y);

    void Place(double x, double y)
    {
        float* m = stackalloc float[16];
        new Span<float>(m, 16).Clear();
        (m[0], m[5], m[10], m[15]) = ((float)_scale, (float)_scale, 1, 1);
        (m[12], m[13]) = ((float)x, (float)y);
        sk_canvas_set_matrix(_canvas, m);
    }

    // ---- these three last until the matching Pop ----

    public void Move(double x, double y)
    {
        _states.Push((_scale, _x, _y, false));
        (_x, _y) = (x * _scale + _x, y * _scale + _y);
        Place();
    }

    public void Zoom(double scale)
    {
        _states.Push((_scale, _x, _y, false));
        _scale = scale * _scale;
        Place();
    }

    public void Clip(double x, double y, double w, double h, double radius)
    {
        _states.Push((_scale, _x, _y, true));
        sk_canvas_save(_canvas);
        sk_canvas_clip_rrect_with_operation(_canvas, Round(new Area(x, y, x + w, y + h), radius), 1 /* intersect */, 1);
    }

    public void Pop()
    {
        (_scale, _x, _y, bool clip) = _states.Pop();
        if (clip) sk_canvas_restore(_canvas);
        Place();
    }

    static nint Round(Area area, double radius)
    {
        Spot* radii = stackalloc Spot[4];
        for (int i = 0; i < 4; i++) radii[i] = new Spot(radius, radius);
        sk_rrect_set_rect_radii(Rounded, &area, radii);
        return Rounded;
    }

    // ---- colours ----

    static uint Number(Color c, double opacity = 1) => (uint)(byte)(c.A * opacity) << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;

    static nint Fill(Brush brush)
    {
        sk_paint_reset(Paint);
        sk_paint_set_antialias(Paint, 1);
        if (!brush.IsGradient)
        {
            sk_paint_set_color(Paint, Number(brush.Color, brush.Opacity));
            return Paint;
        }
        sk_paint_set_color(Paint, Number(new Color(255, 255, 255, 255), brush.Opacity));
        Spot* ends = stackalloc Spot[2];
        (ends[0], ends[1]) = (new Spot(0, brush.Y0), new Spot(0, brush.Y1));
        uint* colors = stackalloc uint[2];
        (colors[0], colors[1]) = (Number(brush.Color), Number(brush.End));
        float* places = stackalloc float[2];
        (places[0], places[1]) = (0, 1);
        nint shader = sk_shader_new_linear_gradient(ends, colors, places, 2, 0, 0);
        sk_paint_set_shader(Paint, shader);
        sk_shader_unref(shader);
        return Paint;
    }

    static nint Stroke(Pen pen)
    {
        Fill(pen.Brush);
        sk_paint_set_style(Paint, 1);
        sk_paint_set_stroke_width(Paint, (float)pen.Width);
        sk_paint_set_stroke_cap(Paint, pen.Round ? 1 : 0);
        sk_paint_set_stroke_join(Paint, 1);
        sk_paint_set_stroke_miter(Paint, 10);
        return Paint;
    }

    // ---- shapes ----

    public void Rectangle(Brush? fill, Pen? pen, double x, double y, double w, double h, double radius)
    {
        if (!(w > 0) || !(h > 0)) return;
        var area = new Area(x, y, x + w, y + h);
        if (radius != 0)
        {
            Round(area, radius);
            if (fill is not null) sk_canvas_draw_rrect(_canvas, Rounded, Fill(fill));
            if (pen is not null) sk_canvas_draw_rrect(_canvas, Rounded, Stroke(pen));
            return;
        }
        if (fill is not null) sk_canvas_draw_rect(_canvas, &area, Fill(fill));
        if (pen is not null) sk_canvas_draw_rect(_canvas, &area, Stroke(pen));
    }

    public void Ellipse(Brush? fill, Pen? pen, double cx, double cy, double rx, double ry)
    {
        double x = cx - rx, y = cy - ry;
        var area = new Area(x, y, x + rx * 2, y + ry * 2);
        if (fill is not null) sk_canvas_draw_oval(_canvas, &area, Fill(fill));
        if (pen is not null) sk_canvas_draw_oval(_canvas, &area, Stroke(pen));
    }

    public void Line(Pen pen, double x0, double y0, double x1, double y1) =>
        sk_canvas_draw_line(_canvas, (float)x0, (float)y0, (float)x1, (float)y1, Stroke(pen));

    /// <summary>An empty shape to fill in, for the next call of Draw.</summary>
    public Outline Shape()
    {
        Path.Clear();
        return Path;
    }

    public void Draw(Brush? fill, Pen? pen)
    {
        Path.End();
        if (fill is not null) sk_canvas_draw_path(_canvas, Path.Path, Fill(fill));
        if (pen is not null) sk_canvas_draw_path(_canvas, Path.Path, Stroke(pen));
    }

    public void Image(Picture picture, double x, double y, double w, double h)
    {
        Area from = new(0, 0, picture.Width, picture.Height), to = new(x, y, x + w, y + h);
        var sampling = new Sampling { Linear = 1 };
        sk_paint_reset(Paint);
        sk_paint_set_antialias(Paint, 1);
        sk_paint_set_color(Paint, 0xffffffff);
        sk_canvas_draw_image_rect(_canvas, picture.Image, &from, &to, &sampling, Paint);
    }

    public void Text(Line line, double x, double baseline, Brush brush)
    {
        double top = baseline - line.Baseline;
        nint paint = Fill(brush);
        foreach (var run in line.Runs)
        {
            Place(x * _scale + _x, top * _scale + _y);
            nint letters = run.Create(line.Size);
            sk_canvas_draw_text_blob(_canvas, letters, 0, (float)line.Baseline, paint);
            sk_textblob_unref(letters);
            x += run.Width;
        }
        Place();
    }
}
