using System.Globalization;
using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

/// <summary>A picture with premultiplied alpha.</summary>
public sealed class Picture(uint[] pixels, int width, int height)
{
    public readonly uint[] Pixels = pixels;
    public readonly int Width = width, Height = height;
}

/// <summary>Where the views draw. Used by one thread at a time.</summary>
public sealed unsafe class Canvas : IDisposable
{
    readonly Raster _raster = new();
    readonly Stroker _stroker = new();
    readonly Outline _shape = new();
    readonly Gradient _gradient = new();
    readonly Texture _texture = new();
    readonly Stack<(Place Place, Layer? Layer)> _states = new();
    Surface _target = null!;
    Place _place;

    /// <summary>Pixels drawn apart, because they are cut by a shape at the end.</summary>
    sealed class Layer(Surface behind, Outline shape) : ISource
    {
        public readonly Surface Behind = behind;
        public readonly Outline Shape = shape;
        public Surface Front = null!;
        public nint Memory;

        public void Row(int x, int y, Span<uint> colors)
        {
            uint* row = Front.Row(Math.Clamp(y, Front.Y, Front.Y + Front.Height - 1));
            for (int i = 0; i < colors.Length; i++) colors[i] = row[Math.Clamp(x + i, Front.X, Front.X + Front.Width - 1)];
        }
    }

    /// <summary>Starts a drawing. scale: pixels for one unit of 1/96 inch.</summary>
    public void Begin(uint* pixels, int width, int height, double scale)
    {
        while (_states.Count > 0) Pop();
        _target = new Surface(pixels, 0, 0, width, height);
        _place = new Place((float)scale, 0, 0);
    }

    public void Dispose()
    {
        while (_states.Count > 0) Pop();
    }

    // ---- places ----

    public void Move(double x, double y)
    {
        _states.Push((_place, null));
        _place = _place.Move((float)x, (float)y);
    }

    public void Zoom(double scale)
    {
        _states.Push((_place, null));
        _place = _place.Zoom((float)scale);
    }

    public void Clip(double x, double y, double w, double h, double radius)
    {
        // In pixels at once: what is inside may have another place.
        var shape = new Outline();
        shape.Rectangle((float)x, (float)y, (float)x + (float)w, (float)y + (float)h, (float)radius);
        for (int i = 0; i < shape.Count; i++)
        {
            shape.X[i] = shape.X[i] * _place.Scale + _place.X;
            shape.Y[i] = shape.Y[i] * _place.Scale + _place.Y;
        }
        float left = (float)x * _place.Scale + _place.X, top = (float)y * _place.Scale + _place.Y;
        float right = ((float)x + (float)w) * _place.Scale + _place.X, bottom = ((float)y + (float)h) * _place.Scale + _place.Y;
        var layer = new Layer(_target, shape);
        int x0 = Math.Max(_target.X, (int)MathF.Floor(left - 1)), y0 = Math.Max(_target.Y, (int)MathF.Floor(top - 1));
        int x1 = Math.Min(_target.X + _target.Width, (int)MathF.Ceiling(right + 1)), y1 = Math.Min(_target.Y + _target.Height, (int)MathF.Ceiling(bottom + 1));
        int width = Math.Max(1, x1 - x0), height = Math.Max(1, y1 - y0);
        layer.Memory = (nint)NativeMemory.AllocZeroed((nuint)(width * height), 4);
        layer.Front = _target = new Surface((uint*)layer.Memory, x0, y0, width, height);
        _states.Push((_place, layer));
    }

    public void Pop()
    {
        (_place, var layer) = _states.Pop();
        if (layer is null) return;
        _target = layer.Behind;
        _raster.Fill(_target, layer.Shape, new Place(1, 0, 0), false, 0, layer);
        NativeMemory.Free((void*)layer.Memory);
    }

    // ---- shapes ----

    /// <summary>The place counted from the corner of the layer, as WPF does: 32 bits round differently far from it.</summary>
    Place Local => new(_place.Scale, _place.X - _target.X, _place.Y - _target.Y);

    void Fill(Outline shape, Place place, bool winding, Brush brush)
    {
        if (brush.IsGradient) _raster.Fill(_target, shape, place, winding, 0, _gradient.For(brush, Local, _target.Y));
        else if (Raster.Solid(brush.Color, brush.Opacity) is not 0 and var color) _raster.Fill(_target, shape, place, winding, color);
    }

    void Stroke(Pen pen) => Fill(_stroker.Widen(_shape, _place, pen.Width, pen.Round), new Place(1, 0, 0), true, pen.Brush);

    public void Rectangle(Brush? fill, Pen? pen, double x, double y, double w, double h, double radius)
    {
        float left = (float)x, top = (float)y, right = left + (float)w, bottom = top + (float)h, r = (float)radius;
        if (fill is not null)
        {
            _shape.Clear();
            _shape.Rectangle(left, top, right, bottom, r);
            Fill(_shape, _place, false, fill);
        }
        if (pen is null) return;
        float width = (float)pen.Width, half = width / 2;
        _shape.Clear();
        _shape.Rectangle(left - half, top - half, right + half, bottom + half, r + half);
        if (width < right - left && width < bottom - top)
            _shape.Rectangle(left + half, top + half, right - half, bottom - half, Math.Max(r - half, 0));
        for (int i = 0; i < _shape.Count; i++)
        {
            _shape.X[i] = _shape.X[i] * _place.Scale + _place.X;
            _shape.Y[i] = _shape.Y[i] * _place.Scale + _place.Y;
        }
        Fill(_shape, new Place(1, 0, 0), false, pen.Brush);
    }

    public void Ellipse(Brush? fill, Pen? pen, double cx, double cy, double rx, double ry)
    {
        _shape.Clear();
        _shape.Ellipse((float)cx, (float)cy, (float)rx, (float)ry);
        if (fill is not null) Fill(_shape, _place, false, fill);
        if (pen is not null) Stroke(pen);
    }

    public void Line(Pen pen, double x0, double y0, double x1, double y1)
    {
        _shape.Clear();
        _shape.Start((float)x0, (float)y0, false);
        _shape.Line((float)x1, (float)y1);
        Stroke(pen);
    }

    /// <summary>An empty shape to fill or stroke with Draw.</summary>
    public Outline Shape()
    {
        _shape.Clear();
        return _shape;
    }

    public void Draw(Brush? fill, Pen? pen)
    {
        if (fill is not null) Fill(_shape, _place, false, fill);
        if (pen is not null) Stroke(pen);
    }

    public void Image(Picture picture, double x, double y, double w, double h)
    {
        float left = (float)x, top = (float)y, right = left + (float)w, bottom = top + (float)h;
        _shape.Clear();
        _shape.Rectangle(left, top, right, bottom, 0);
        _raster.Fill(_target, _shape, _place, false, 0, _texture.For(picture, left, top, right, bottom, Local, _target));
    }

    public void Text(Line line, double x, double baseline, Brush brush) =>
        Letters.Draw(_target, line, x, baseline, _place, Raster.Solid(brush.Color, brush.Opacity));

    /// <summary>Fills a rectangle with black that fades away from a line or a point.</summary>
    public void Shade(ReadOnlySpan<byte> alphas, ReadOnlySpan<float> places, double x, double y, double w, double h, double fromX, double fromY, double reachX, double reachY)
    {
        _shape.Clear();
        _shape.Rectangle((float)x, (float)y, (float)x + (float)w, (float)y + (float)h, 0);
        _raster.Fill(_target, _shape, _place, false, 0, new Fade(alphas, places, Local, _target, (float)fromX, (float)fromY, (float)reachX, (float)reachY));
    }

    // ---- colours that change ----

    /// <summary>One of the two distances is 0: the shade follows one direction. Otherwise it goes around a point.</summary>
    sealed class Fade : ISource
    {
        readonly uint[] _texels;
        readonly bool _round;
        readonly int _left, _top, _stepX, _stepY, _start;
        readonly float _scale, _shiftX, _shiftY;

        public Fade(ReadOnlySpan<byte> alphas, ReadOnlySpan<float> places, Place place, Surface target, float fromX, float fromY, float reachX, float reachY)
        {
            (_left, _top, _round) = (target.X, target.Y, reachX != 0 && reachY != 0);
            float distance = Math.Abs(reachX != 0 ? reachX : reachY) * place.Scale;
            int first = _round ? 0 : 1, count = 1;
            while (count < (int)distance + 1 + first) count <<= 1;
            int span = count - 1 - first;
            _texels = new uint[count];
            _texels[0] = (uint)alphas[0] << 24;
            Table(alphas, places, _texels.AsSpan(first, span));
            _texels[count - 1] = (uint)alphas[^1] << 24;
            float x = fromX * place.Scale + place.X, y = fromY * place.Scale + place.Y;
            if (_round)
            {
                _scale = span / distance;
                (_shiftX, _shiftY) = ((0.5f - x) * _scale, (0.5f - y) * _scale);
                return;
            }
            float wayX = reachX * place.Scale, wayY = reachY * place.Scale, much = span / (wayX * wayX + wayY * wayY);
            float dx = wayX * much, dy = wayY * much, shift = 1 - (x * wayX + y * wayY) * much + (dx + dy) * 0.5f - 0.5f;
            (_stepX, _stepY, _start) = (Fixed(dx), Fixed(dy), Fixed(shift));
        }

        static int Fixed(float v) => (int)MathF.Floor(v * 65536f + 0.5f);

        /// <summary>An entry of the table that sees several colours holds their average.</summary>
        static void Table(ReadOnlySpan<byte> alphas, ReadOnlySpan<float> places, Span<uint> texels)
        {
            float width = 1f / texels.Length;
            float Place(ReadOnlySpan<float> all, int stop) => stop < 0 ? 0 : all[stop];
            float Mix(ReadOnlySpan<byte> values, ReadOnlySpan<float> all, int stop, float at)
            {
                float from = Place(all, stop - 1), right = (at - from) / (all[stop] - from), left = 1f - right;
                return values[Math.Max(0, stop - 1)] / 255f * left + values[stop] / 255f * right;
            }
            int stop = 0;
            for (int i = 0; i < texels.Length; i++)
            {
                float alpha = 0;
                if (i < (int)(places[stop] * texels.Length)) alpha = Mix(alphas, places, stop, i * width + width / 2f);
                else
                    while (true)
                    {
                        float from = Math.Max(i * width, Place(places, stop - 1)), to = Math.Min((i + 1) * width, places[stop]), part = to - from;
                        if (part > 1e-6f) alpha += Mix(alphas, places, stop, from + part / 2f) * (part * texels.Length);
                        if (stop == places.Length - 1 || places[stop] >= (i + 1) * width) break;
                        stop++;
                    }
                texels[i] = (uint)MathF.Floor(alpha * 255f + 0.5f) << 24;
            }
        }

        public void Row(int x, int y, Span<uint> colors)
        {
            for (int i = 0; i < colors.Length; i++)
            {
                int px = x + i - _left, py = y - _top, at;
                if (_round)
                {
                    float dx = px * _scale + _shiftX, dy = py * _scale + _shiftY;
                    at = (int)MathF.Round(Math.Min(MathF.Sqrt(dx * dx + dy * dy) - 0.5f, 32767) * 65536f);
                }
                else at = px * _stepX + py * _stepY + _start;
                int texel = at >> 16;
                uint w = (uint)(at >> 8) & 255;
                if (texel < 0) (texel, w) = (0, 0);
                else if (texel >= _texels.Length - 1) (texel, w) = (_texels.Length - 1, 0);
                uint a = _texels[texel] >> 24, b = w == 0 ? 0 : _texels[texel + 1] >> 24;
                colors[i] = (a * (256 - w) + b * w + 0x80) >> 8 << 24;
            }
        }
    }

    sealed class Gradient : ISource
    {
        uint[] _texels = new uint[256];
        int _count, _step, _start, _top;

        public Gradient For(Brush brush, Place place, int top)
        {
            _top = top;
            float start = (float)brush.Y0 * place.Scale + place.Y, end = (float)brush.Y1 * place.Scale + place.Y, way = end - start, distance = Math.Abs(way);
            int span = distance >= 1 ? (int)distance : 1;
            _count = 2;
            while (_count < span + 2) _count <<= 1;
            _count = Math.Min(_count, 1024);
            span = _count - 2;
            if (_texels.Length < _count) _texels = new uint[_count];
            _texels[0] = Mix(brush, 0);
            _texels[_count - 1] = Mix(brush, 1);
            if (distance < 1)
            {
                // Less than a pixel: the two colours of the table are the averages of the halves of one pixel.
                _texels[1] = Mix(brush, 0.25f * distance);
                _texels[2] = Mix(brush, 1 - 0.25f * distance);
                way = way < 0 ? -1 : 1;
                start -= way * 0.5f * (1 - distance);
            }
            else
            {
                float width = 1f / span, half = width / 2f;
                for (int i = 0; i < span; i++) _texels[i + 1] = Mix(brush, i * width + half);
            }

            // From a pixel to its place in the table, in 1/65536.
            float scale = span / (way * way), y = way * scale, shift = 1 - start * way * scale;
            shift += y * 0.5f;
            _step = Fixed(y);
            _start = Fixed(shift - 0.5f);
            return this;
        }

        static int Fixed(float v) => (int)Math.Clamp(MathF.Floor(v * 65536f + 0.5f), int.MinValue, int.MaxValue);

        static uint Mix(Brush brush, float right)
        {
            float left = 1f - right, opacity = (float)brush.Opacity;
            float Channel(byte a, byte b) => Math.Min(1f, a / 255f * left + b / 255f * right);
            float alpha = Channel(brush.Color.A, brush.End.A);
            uint Byte(float v) => (uint)MathF.Floor(v * 255f + 0.5f);
            return Byte(alpha * opacity) << 24 | Byte(Channel(brush.Color.R, brush.End.R) * alpha) << 16
                | Byte(Channel(brush.Color.G, brush.End.G) * alpha) << 8 | Byte(Channel(brush.Color.B, brush.End.B) * alpha);
        }

        public void Row(int x, int y, Span<uint> colors)
        {
            int at = (y - _top) * _step + _start, i = at >> 16;
            uint color;
            if (i < 0) color = _texels[0];
            else if (i >= _count - 1) color = _texels[_count - 1];
            else
            {
                uint w = (uint)(at >> 8) & 255, a = _texels[i], b = _texels[i + 1];
                uint low = ((a & 0xff00ff) * (256 - w) + (b & 0xff00ff) * w + 0x800080) >> 8 & 0xff00ff;
                uint high = (((a >> 8) & 0xff00ff) * (256 - w) + ((b >> 8) & 0xff00ff) * w + 0x800080) & 0xff00ff00;
                color = low | high;
            }
            colors.Fill(color);
        }
    }

    sealed class Texture : ISource
    {
        Picture _picture = null!;
        int _stepX, _stepY, _startX, _startY, _left, _top;

        public Texture For(Picture picture, float left, float top, float right, float bottom, Place place, Surface target)
        {
            (_left, _top) = (target.X, target.Y);
            _picture = picture;
            float scaleX = (float)(((double)right - left) / picture.Width) * place.Scale, scaleY = (float)(((double)bottom - top) / picture.Height) * place.Scale;
            float determinant = 1f / (scaleX * scaleY);
            (_stepX, _startX) = Axis(scaleY, left * place.Scale + place.X);
            (_stepY, _startY) = Axis(scaleX, top * place.Scale + place.Y);
            return this;

            // The inverse of the matrix, in 1/65536.
            (int, int) Axis(float other, float start)
            {
                float step = other * determinant, shift = -(start * other) * determinant;
                shift += step * 0.5f;
                shift -= 0.5f;
                return ((int)MathF.Floor(step * 65536f + 0.5f), (int)MathF.Floor(shift * 65536f + 0.5f));
            }
        }

        public void Row(int x, int y, Span<uint> colors)
        {
            int v = (y - _top) * _stepY + _startY, h = _picture.Height, w = _picture.Width, fy = (v >> 8) & 255;
            int y0 = Math.Clamp(v >> 16, 0, h - 1) * w, y1 = Math.Clamp((v >> 16) + 1, 0, h - 1) * w;
            var pixels = _picture.Pixels;
            for (int i = 0; i < colors.Length; i++)
            {
                int u = (x + i - _left) * _stepX + _startX, fx = (u >> 8) & 255;
                int x0 = Math.Clamp(u >> 16, 0, w - 1), x1 = Math.Clamp((u >> 16) + 1, 0, w - 1);
                uint a = pixels[y0 + x0], b = pixels[y0 + x1], c = pixels[y1 + x0], d = pixels[y1 + x1], color = 0;
                for (int s = 0; s < 32; s += 8)
                {
                    int p = (int)(a >> s) & 255, q = (int)(b >> s) & 255, r = (int)(c >> s) & 255, t = (int)(d >> s) & 255;
                    color |= (uint)(((256 - fy) * ((p << 8) + (q - p) * fx) + fy * ((r << 8) + (t - r) * fx) + 0x8000) >> 16) << s;
                }
                colors[i] = color;
            }
        }
    }

    /// <summary>Adds "M0,1 L2,3 H4 V5 A6,7 0 1 1 8,9" to a shape.</summary>
    public static void Parse(string data, Outline shape)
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
}
