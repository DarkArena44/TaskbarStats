using System.Runtime.CompilerServices;

namespace TaskbarStats.UI;

// Software drawing with 64 levels per pixel. It follows the rasterizer, the curves and the pens of Windows Presentation
// Foundation (github.com/dotnet/wpf, MIT licence) step by step: versions up to 1.7.0 drew with it, and every pixel is the same.

/// <summary>Scale and shift from the units of a drawing to pixels.</summary>
public readonly record struct Place(float Scale, float X, float Y)
{
    public Place Move(float x, float y) => this with { X = x * Scale + X, Y = y * Scale + Y };
    public Place Zoom(float scale) => this with { Scale = scale * Scale };
}

/// <summary>Figures made of lines and curves.</summary>
public sealed class Outline
{
    public enum Step : byte { Open, Closed, Line, Curve }

    const double Arc = 0.5522847498307933984;

    public float[] X = new float[512], Y = new float[512];
    public Step[] Steps = new Step[512];
    public int Count;

    public void Clear() => Count = 0;

    void Add(Step step, float x, float y)
    {
        if (Count == X.Length)
        {
            Array.Resize(ref X, Count * 2);
            Array.Resize(ref Y, Count * 2);
            Array.Resize(ref Steps, Count * 2);
        }
        (X[Count], Y[Count], Steps[Count]) = (x, y, step);
        Count++;
    }

    public void Start(float x, float y, bool closed) => Add(closed ? Step.Closed : Step.Open, x, y);

    public void Line(float x, float y) => Add(Step.Line, x, y);

    public void Curve(float x1, float y1, float x2, float y2, float x3, float y3)
    {
        Add(Step.Curve, x1, y1);
        Add(Step.Curve, x2, y2);
        Add(Step.Curve, x3, y3);
    }

    public void Rectangle(float left, float top, float right, float bottom, float radius)
    {
        if (radius <= 0)
        {
            Start(left, top, true);
            Line(right, top);
            Line(right, bottom);
            Line(left, bottom);
            return;
        }
        float rx = Math.Min(radius, (right - left) / 2), ry = Math.Min(radius, (bottom - top) / 2);
        float bx = (float)((1.0 - Arc) * rx), by = (float)((1.0 - Arc) * ry);
        Start(left, top + ry, true);
        Curve(left, top + by, left + bx, top, left + rx, top);
        Line(right - rx, top);
        Curve(right - bx, top, right, top + by, right, top + ry);
        Line(right, bottom - ry);
        Curve(right, bottom - by, right - bx, bottom, right - rx, bottom);
        Line(left + rx, bottom);
        Curve(left + bx, bottom, left, bottom - by, left, bottom - ry);
    }

    public void Ellipse(float cx, float cy, float rx, float ry)
    {
        float mx = (float)(rx * Arc), my = (float)(ry * Arc);
        Start(cx + rx, cy, true);
        Curve(cx + rx, cy + my, cx + mx, cy + ry, cx, cy + ry);
        Curve(cx - mx, cy + ry, cx - rx, cy + my, cx - rx, cy);
        Curve(cx - rx, cy - my, cx - mx, cy - ry, cx, cy - ry);
        Curve(cx + mx, cy - ry, cx + rx, cy - my, cx + rx, cy);
    }

    /// <summary>Part of a circle or an ellipse, from the last point.</summary>
    public void ArcTo(float xEnd, float yEnd, float rx, float ry, bool large, bool clockwise)
    {
        float xStart = X[Count - 1], yStart = Y[Count - 1];
        float x = 0.5f * (xEnd - xStart), y = 0.5f * (yEnd - yStart);
        float half = x * x + y * y;
        if (half < 1e-12f * 0.25f) return;
        x /= rx;
        y /= ry;
        half = x * x + y * y;
        float cx, cy;
        if (half > 1)
        {
            float t = MathF.Sqrt(half);
            rx *= t;
            ry *= t;
            x /= t;
            y /= t;
            (cx, cy) = (0, 0);
        }
        else
        {
            float t = MathF.Sqrt((1 - half) / half);
            (cx, cy) = large != clockwise ? (-t * y, t * x) : (t * y, -t * x);
        }
        float sx = -x - cx, sy = -y - cy, ex = x - cx, ey = y - cy;
        float mx = 0.5f * (xEnd + xStart) + rx * cx, my = 0.5f * (yEnd + yStart) + ry * cy;

        float cos = sx * ex + sy * ey, sin = sx * ey - sy * ex;
        int pieces = 1;
        if (cos >= 0)
        {
            if (large) pieces = 4;
        }
        else pieces = large ? 3 : 2;
        if (pieces > 1)
        {
            float angle = MathF.Atan2(sin, cos);
            if (clockwise)
            {
                if (angle < 0) angle += (float)(2 * Math.PI);
            }
            else if (angle > 0) angle -= (float)(2 * Math.PI);
            angle /= pieces;
            cos = MathF.Cos(angle);
            sin = MathF.Sin(angle);
        }

        float d = (float)Stroker.CurveDistance(cos, 1);
        if (!clockwise) d = -d;
        float v1x = -d * sy, v1y = d * sx;
        for (int i = 1; i < pieces; i++)
        {
            float nx = sx * cos - sy * sin, ny = sx * sin + sy * cos, v2x = -d * ny, v2y = d * nx;
            Curve((sx + v1x) * rx + mx, (sy + v1y) * ry + my, (nx - v2x) * rx + mx, (ny - v2y) * ry + my, nx * rx + mx, ny * ry + my);
            (sx, sy, v1x, v1y) = (nx, ny, v2x, v2y);
        }
        float wx = -d * ey, wy = d * ex;
        Curve((sx + v1x) * rx + mx, (sy + v1y) * ry + my, (ex - wx) * rx + mx, (ey - wy) * ry + my, xEnd, yEnd);
    }
}

/// <summary>Pixels with premultiplied alpha, 0xAARRGGBB. X and Y are the place of the first one in the whole drawing.</summary>
public sealed unsafe class Surface(uint* pixels, int x, int y, int width, int height)
{
    public readonly int X = x, Y = y, Width = width, Height = height;

    public uint* Row(int y) => pixels + (y - Y) * Width - X;
}

/// <summary>Colours of a filled shape, one row at a time.</summary>
public interface ISource
{
    void Row(int x, int y, Span<uint> colors);
}

/// <summary>Fills shapes. Used by one thread at a time.</summary>
public sealed unsafe class Raster
{
    struct Edge
    {
        public int X, Step, Error, ErrorUp, ErrorDown, StartY, EndY, Winding;
    }

    Edge[] _edges = new Edge[1024];
    int[] _order = new int[1024], _active = new int[64];
    long[] _keys = new long[1024];
    int[] _cover = [], _full = [];
    uint[] _colors = [];
    int _count;
    int _x, _y; // last point of the current figure

    // ---- shapes to edges ----

    public void Fill(Surface target, Outline shape, Place place, bool winding, uint color, ISource? source = null)
    {
        float scale = place.Scale * 16f, dx = (place.X - 0.5f) * 16f, dy = (place.Y - 0.5f) * 16f;
        _count = 0;
        int startX = 0, startY = 0;
        for (int i = 0; i < shape.Count;)
        {
            int x = Fixed(shape.X[i] * scale + dx), y = Fixed(shape.Y[i] * scale + dy);
            switch (shape.Steps[i])
            {
                case Outline.Step.Line:
                    LineTo(x, y);
                    i++;
                    break;
                case Outline.Step.Curve:
                    CurveTo(x, y, Fixed(shape.X[i + 1] * scale + dx), Fixed(shape.Y[i + 1] * scale + dy),
                        Fixed(shape.X[i + 2] * scale + dx), Fixed(shape.Y[i + 2] * scale + dy));
                    i += 3;
                    break;
                default:
                    if (i > 0) LineTo(startX, startY);
                    (startX, startY) = (_x, _y) = (x, y);
                    i++;
                    break;
            }
        }
        if (shape.Count > 0) LineTo(startX, startY);
        Scan(target, winding, color, source);
    }

    /// <summary>Halves go up.</summary>
    static int Fixed(float v) => (int)MathF.Floor(v + 0.5f);

    void LineTo(int x, int y)
    {
        int x0 = (_x + 8) << 3, y0 = (_y + 8) << 3, x1 = (x + 8) << 3, y1 = (y + 8) << 3;
        (_x, _y) = (x, y);
        int winding = 1;
        if (y1 < y0)
        {
            (x0, y0, x1, y1) = (x1, y1, x0, y0);
            winding = -1;
        }
        int start = (y0 + 15) >> 4, end = (y1 + 15) >> 4;
        if (end <= start) return;
        int dM = x1 - x0, dN = y1 - y0, step, errorUp;
        if (dM < 0)
        {
            int m = -dM;
            if (m < dN) (step, errorUp) = (-1, dN - m);
            else
            {
                int q = m / dN, r = m - q * dN;
                (step, errorUp) = r > 0 ? (-q - 1, dN - r) : (-q, r);
            }
        }
        else if (dM < dN) (step, errorUp) = (0, dM);
        else
        {
            step = dM / dN;
            errorUp = dM - step * dN;
        }
        int error = -1, px = x0;
        if ((y0 & 15) != 0)
            for (int i = 16 - (y0 & 15); i > 0; i--)
            {
                px += step;
                error += errorUp;
                if (error >= 0)
                {
                    error -= dN;
                    px++;
                }
            }
        if ((px & 15) != 0)
        {
            error -= dN * (16 - (px & 15));
            px += 15;
        }
        if (_count == _edges.Length)
        {
            Array.Resize(ref _edges, _count * 2);
            Array.Resize(ref _order, _count * 2);
            Array.Resize(ref _keys, _count * 2);
        }
        _edges[_count++] = new Edge
        {
            X = px >> 4, Step = step, Error = error >> 4, ErrorUp = errorUp, ErrorDown = dN, StartY = start, EndY = end, Winding = winding,
        };
    }

    // ---- curves to lines ----

    struct Axis32
    {
        public int E0, E1, E2, E3;

        public bool Init(int p1, int p2, int p3, int p4)
        {
            E0 = p1 << 10;
            E1 = (p4 - p1) << 10;
            E2 = 6 * (p2 - p3 - p3 + p4);
            E3 = 6 * (p1 - p2 - p2 + p3);
            if (Error >= 24 << 6) return false;
            E2 <<= 10;
            E3 <<= 10;
            return true;
        }

        public readonly int Error => Math.Max(Math.Abs(E2), Math.Abs(E3));
        public readonly int ParentError => Math.Max(Math.Abs(E3), Math.Abs(E2 + E2 - E3));
        public readonly int Value => (E0 + 4096) >> 13;

        public void LazyHalve(int shift)
        {
            E2 = (E2 + E3) >> 1;
            E1 = (E1 - (E2 >> shift)) >> 1;
        }

        public void Steady(int shift)
        {
            E0 <<= 3;
            E1 <<= 3;
            int l = shift - 3;
            if (l < 0)
            {
                E2 <<= -l;
                E3 <<= -l;
            }
            else
            {
                E2 >>= l;
                E3 >>= l;
            }
        }

        public void Halve()
        {
            E2 = (E2 + E3) >> 3;
            E1 = (E1 - E2) >> 1;
            E3 >>= 2;
        }

        public void Double()
        {
            E1 += E1 + E2;
            E3 <<= 2;
            E2 = (E2 << 3) - E3;
        }

        public void Step()
        {
            E0 += E1;
            int t = E2;
            E1 += t;
            E2 += t - E3;
            E3 = t;
        }
    }

    struct Axis64
    {
        public long E0, E1, E2, E3;

        public void Init(int p1, int p2, int p3, int p4)
        {
            E0 = (long)p1 << 28;
            E1 = (long)(p4 - p1) << 28;
            E2 = 3 * (long)(p2 - 2 * p3 + p4) << 29;
            E3 = 3 * (long)(p1 - 2 * p2 + p3) << 29;
        }

        public readonly long Error => Math.Max(Math.Abs(E2), Math.Abs(E3));
        public readonly long ParentError => Math.Max(Math.Abs(E3 << 2), Math.Abs((E2 << 3) - (E3 << 2)));
        public readonly int Value => (int)((E0 + (1L << 27)) >> 28);

        /// <summary>The control points of the next step.</summary>
        public readonly (int, int, int, int) Points()
        {
            const long half = 1L << 27;
            long p2 = (E1 * 6 - E2 - E3 * 2) / 18, p3 = (E1 * 12 - E2 * 2 - E3) / 18;
            return ((int)((E0 + half) >> 28), (int)((E0 + p2 + half) >> 28), (int)((E0 + p3 + half) >> 28), (int)((E0 + E1 + half) >> 28));
        }

        public void Halve()
        {
            E2 = (E2 + E3) >> 3;
            E1 = (E1 - E2) >> 1;
            E3 >>= 2;
        }

        public void Double()
        {
            E1 = (E1 << 1) + E2;
            E3 <<= 2;
            E2 = (E2 << 3) - E3;
        }

        public void Step()
        {
            E0 += E1;
            long t = E2;
            E1 += t;
            E2 += t - E3;
            E3 = t;
        }
    }

    void CurveTo(int x2, int y2, int x3, int y3, int x4, int y4)
    {
        int left = Math.Min(Math.Min(_x, x2), Math.Min(x3, x4)) - 16, top = Math.Min(Math.Min(_y, y2), Math.Min(y3, y4)) - 16;
        int ax = _x - left, bx = x2 - left, cx = x3 - left, dx = x4 - left, ay = _y - top, by = y2 - top, cy = y3 - top, dy = y4 - top;
        Axis32 x = default, y = default;
        if (((ax | bx | cx | dx | ay | by | cy | dy) & 0xffffc000) != 0 || !x.Init(ax, bx, cx, dx) || !y.Init(ay, by, cy, dy))
        {
            LongCurveTo(x2, y2, x3, y3, x4, y4);
            return;
        }
        int steps = 1, shift = 0;
        while (x.Error > (24 << 10) << shift || y.Error > (24 << 10) << shift)
        {
            shift += 2;
            x.LazyHalve(shift);
            y.LazyHalve(shift);
            steps <<= 1;
        }
        x.Steady(shift);
        y.Steady(shift);
        x.Step();
        y.Step();
        steps--;
        const int limit = 24 << 13;
        while (true)
        {
            LineTo(x.Value + left, y.Value + top);
            if (steps == 0) return;
            if (Math.Max(x.Error, y.Error) > limit)
            {
                x.Halve();
                y.Halve();
                steps <<= 1;
            }
            while ((steps & 1) == 0 && x.ParentError <= limit >> 2 && y.ParentError <= limit >> 2)
            {
                x.Double();
                y.Double();
                steps >>= 1;
            }
            steps--;
            x.Step();
            y.Step();
        }
    }

    void LongCurveTo(int x2, int y2, int x3, int y3, int x4, int y4)
    {
        const long high = (6L * (1 << 15) >> 4) << 32, low = 3L << 31;
        Axis64 hx = default, hy = default;
        hx.Init(_x, x2, x3, x4);
        hy.Init(_y, y2, y3, y4);
        int steps = 1;
        while (hx.Error > high || hy.Error > high)
        {
            hx.Halve();
            hy.Halve();
            steps <<= 1;
        }
        while (steps > 0)
        {
            var (ax, bx, cx, dx) = hx.Points();
            var (ay, by, cy, dy) = hy.Points();
            Axis64 x = default, y = default;
            x.Init(ax, bx, cx, dx);
            y.Init(ay, by, cy, dy);
            int small = 1;
            while (x.Error > low || y.Error > low)
            {
                x.Halve();
                y.Halve();
                small <<= 1;
            }
            if (--steps != 0)
            {
                hx.Step();
                hy.Step();
                if (hx.Error > high || hy.Error > high)
                {
                    hx.Halve();
                    hy.Halve();
                    steps <<= 1;
                }
                while ((steps & 1) == 0 && hx.ParentError <= high && hy.ParentError <= high)
                {
                    hx.Double();
                    hy.Double();
                    steps >>= 1;
                }
            }
            while (true)
            {
                x.Step();
                y.Step();
                LineTo(x.Value, y.Value);
                if (--small == 0) break;
                if (x.Error > low || y.Error > low)
                {
                    x.Halve();
                    y.Halve();
                    small <<= 1;
                }
                while ((small & 1) == 0 && x.ParentError <= low && y.ParentError <= low)
                {
                    x.Double();
                    y.Double();
                    small >>= 1;
                }
            }
        }
    }

    // ---- edges to pixels ----

    void Scan(Surface target, bool winding, uint color, ISource? source)
    {
        int top = target.Y << 3, bottom = (target.Y + target.Height) << 3, left = target.X << 3, right = (target.X + target.Width) << 3;
        int count = 0, last = int.MinValue;
        for (int i = 0; i < _count; i++)
        {
            ref var e = ref _edges[i];
            if (e.EndY <= top || e.StartY >= bottom) continue;
            if (e.StartY < top)
            {
                long all = (long)(e.Step * (long)e.ErrorDown + e.ErrorUp) * (top - e.StartY) + (e.Error + e.ErrorDown);
                long q = Math.DivRem(all, e.ErrorDown, out long r);
                if (r < 0)
                {
                    q--;
                    r += e.ErrorDown;
                }
                e.X += (int)q;
                e.Error = (int)r - e.ErrorDown;
                e.StartY = top;
            }
            last = Math.Max(last, e.EndY);
            _keys[count] = ((long)e.StartY << 32) + e.X;
            _order[count++] = i;
        }
        if (count == 0) return;
        Array.Sort(_keys, _order, 0, count);
        last = Math.Min(last, bottom);
        if (_cover.Length < target.Width + 2)
        {
            _cover = new int[target.Width + 2];
            _full = new int[target.Width + 2];
        }

        int next = 0, active = 0, y = _edges[_order[0]].StartY, min = int.MaxValue, max = -1;
        while (y < last)
        {
            if (active == 0)
            {
                if (next == count) break;
                int start = _edges[_order[next]].StartY;
                if (start > y)
                {
                    if (start >> 3 != y >> 3) Flush(target, y >> 3, ref min, ref max, color, source);
                    y = start;
                }
            }
            while (next < count && _edges[_order[next]].StartY == y)
            {
                if (active == _active.Length) Array.Resize(ref _active, active * 2);
                int id = _order[next++], x = _edges[id].X, at = active++;
                while (at > 0 && _edges[_active[at - 1]].X >= x)
                {
                    _active[at] = _active[at - 1];
                    at--;
                }
                _active[at] = id;
            }

            if (winding)
                for (int i = 0; i < active;)
                {
                    int from = _edges[_active[i]].X, sum = _edges[_active[i]].Winding;
                    i++;
                    while (i < active && (sum += _edges[_active[i]].Winding) != 0) i++;
                    if (i >= active) break;
                    Cover(from, _edges[_active[i]].X, left, right, ref min, ref max);
                    i++;
                }
            else
                for (int i = 0; i + 1 < active; i += 2)
                    Cover(_edges[_active[i]].X, _edges[_active[i + 1]].X, left, right, ref min, ref max);

            y++;
            int kept = 0;
            for (int i = 0; i < active; i++)
            {
                int id = _active[i];
                ref var e = ref _edges[id];
                if (e.EndY <= y) continue;
                e.X += e.Step;
                e.Error += e.ErrorUp;
                if (e.Error >= 0)
                {
                    e.Error -= e.ErrorDown;
                    e.X++;
                }
                int at = kept++;
                while (at > 0 && _edges[_active[at - 1]].X > e.X)
                {
                    _active[at] = _active[at - 1];
                    at--;
                }
                _active[at] = id;
            }
            active = kept;
            if ((y & 7) == 0) Flush(target, (y - 1) >> 3, ref min, ref max, color, source);
        }
        if ((y & 7) != 0) Flush(target, y >> 3, ref min, ref max, color, source);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void Cover(int from, int to, int left, int right, ref int min, ref int max)
    {
        from = Math.Max(from, left) - left;
        to = Math.Min(to, right) - left;
        if (from >= to) return;
        int a = from >> 3, b = to >> 3;
        min = Math.Min(min, a);
        max = Math.Max(max, b);
        if (a == b)
        {
            _cover[a] += to - from;
            return;
        }
        _cover[a] += 8 - (from & 7);
        _full[a + 1] += 8;
        _full[b] -= 8;
        _cover[b] += to & 7;
    }

    void Flush(Surface target, int y, ref int min, ref int max, uint color, ISource? source)
    {
        if (max < 0) return;
        uint* row = target.Row(y);
        int left = target.X, full = 0;
        if (source is not null)
        {
            if (_colors.Length < target.Width + 2) _colors = new uint[target.Width + 2];
            source.Row(left + min, y, _colors.AsSpan(min, Math.Min(max, target.Width - 1) - min + 1));
        }
        for (int i = min; i <= max; i++)
        {
            full += _full[i];
            int cover = _cover[i] + full;
            _full[i] = _cover[i] = 0;
            if (cover == 0 || i >= target.Width) continue;
            uint c = source is null ? color : _colors[i];
            Over(ref row[left + i], cover >= 64 ? c : Scale(c, (uint)cover * 4));
        }
        (min, max) = (int.MaxValue, -1);
    }

    static uint Scale(uint c, uint scale) =>
        (((((c >> 8) & 0xff00ff) * scale) + 0x800080) & 0xff00ff00) | (((((c & 0xff00ff) * scale) + 0x800080) >> 8) & 0xff00ff);

    /// <summary>Draws one premultiplied colour over a pixel.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Over(ref uint pixel, uint c)
    {
        uint a = c >> 24;
        if (a == 255)
        {
            pixel = c;
            return;
        }
        if (c == 0) return;
        uint d = pixel, rest = 255 - a;
        if (d == 0)
        {
            pixel = c;
            return;
        }
        uint low = (d & 0xff00ff) * rest + 0x800080, high = ((d >> 8) & 0xff00ff) * rest + 0x800080;
        low = ((low + ((low >> 8) & 0xff00ff)) >> 8) & 0xff00ff;
        high = ((high + ((high >> 8) & 0xff00ff)) >> 8) & 0xff00ff;
        low += c & 0xff00ff;
        high += (c >> 8) & 0xff00ff;
        // No channel goes past 255.
        uint over = low & 0x1000100;
        low = (low | (over - (over >> 8))) & 0xff00ff;
        over = high & 0x1000100;
        high = (high | (over - (over >> 8))) & 0xff00ff;
        pixel = low | high << 8;
    }

    public static uint Premultiply(uint argb)
    {
        uint a = argb >> 24;
        if (a == 255) return argb;
        if (a == 0) return 0;
        uint low = (argb & 0xff00ff) * a + 0x800080, high = ((argb >> 8) & 0xff) * a + 0x80;
        low = ((low + ((low >> 8) & 0xff00ff)) >> 8) & 0xff00ff;
        high = (high + (high >> 8)) >> 8;
        return a << 24 | low | high << 8;
    }

    public static uint Solid(Color c, double opacity) =>
        Premultiply((uint)Math.Floor(255 * (c.A / 255f * (float)opacity) + 0.5f) << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B);
}
