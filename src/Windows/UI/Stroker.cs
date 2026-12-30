namespace TaskbarStats.UI;

/// <summary>
/// Turns lines and curves into the shape that a pen covers, in pixels, as WPF does (see Raster.cs).
/// The two sides of the line are built at the same time, then joined.
/// </summary>
public sealed class Stroker
{
    const double Arc = 0.5522847498307933984, Fuzz = 1e-6, Tolerance = 0.25, LengthFuzz = Tolerance * 1e-4;

    readonly record struct Vector(double X, double Y)
    {
        public static Vector operator +(Vector a, Vector b) => new(a.X + b.X, a.Y + b.Y);
        public static Vector operator -(Vector a, Vector b) => new(a.X - b.X, a.Y - b.Y);
        public static Vector operator -(Vector a) => new(-a.X, -a.Y);
        public static Vector operator *(Vector a, double k) => new(a.X * k, a.Y * k);
        public static double operator *(Vector a, Vector b) => a.X * b.X + a.Y * b.Y;
        public Vector Right => new(-Y, X);
        public double Max => Math.Max(Math.Abs(X), Math.Abs(Y));
        public static double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;
    }

    /// <summary>One side of the line.</summary>
    sealed class Rail(Outline result)
    {
        public readonly Outline Points = new();

        public void Start(Vector p)
        {
            Points.Clear();
            Points.Start((float)p.X, (float)p.Y, true);
        }

        public void Line(Vector p) => Points.Line((float)p.X, (float)p.Y);

        public void Curve(Vector a, Vector b, Vector c) => Points.Curve((float)a.X, (float)a.Y, (float)b.X, (float)b.Y, (float)c.X, (float)c.Y);

        public void Replace(Vector p) => (Points.X[Points.Count - 1], Points.Y[Points.Count - 1]) = ((float)p.X, (float)p.Y);

        /// <summary>A line that would go back along a tight curve goes through the middle instead.</summary>
        public void Extend(Vector to, Vector along, Vector a, Vector b, Vector spine)
        {
            float x = Points.X[Points.Count - 1], y = Points.Y[Points.Count - 1];
            if ((to - new Vector(x, y)) * along < 0)
            {
                result.Start(x, y, true);
                result.Line((float)a.X, (float)a.Y);
                result.Line((float)b.X, (float)b.Y);
                result.Line(x, y);
                Line(spine);
            }
            Line(to);
        }
    }

    readonly Outline _result = new();
    readonly Rail _left, _right;
    double _radius, _threshold;
    bool _round, _down;
    Vector _previous, _along, _ahead, _offset, _currentLeft, _currentRight, _firstPoint, _firstAlong;

    public Stroker() => (_left, _right) = (new(_result), new(_result));

    /// <summary>The result is in pixels, to fill where the winding is not zero. It lasts until the next call.</summary>
    public Outline Widen(Outline shape, Place place, double width, bool round)
    {
        _result.Clear();
        _radius = (float)(width / 2) * (double)place.Scale;
        double t = _radius < Tolerance ? -2 : 1 - Tolerance / _radius;
        _threshold = (_radius < Tolerance ? t : 2 * t * t - 1) * _radius * _radius;
        _round = round;
        Vector At(int i) => new(shape.X[i] * (double)place.Scale + place.X, shape.Y[i] * (double)place.Scale + place.Y);

        for (int i = 0; i < shape.Count;)
        {
            bool closed = shape.Steps[i] == Outline.Step.Closed;
            Vector first = At(i), last = first, along = default;
            _down = false;
            for (i++; i < shape.Count && shape.Steps[i] >= Outline.Step.Line;)
                if (shape.Steps[i] == Outline.Step.Line)
                {
                    var to = At(i++);
                    if (Segment(last, to, closed, ref along)) last = to;
                }
                else
                {
                    Vector a = At(i), b = At(i + 1), c = At(i + 2);
                    i += 3;
                    var start = a - last;
                    if (start * start < LengthFuzz * Tolerance) start = b - last;
                    if (start * start < LengthFuzz * Tolerance) start = c - last;
                    if (start * start < LengthFuzz * Tolerance) continue;
                    Begin(last, along, start, closed);
                    along = Curve(last, a, b, c);
                    last = c;
                }
            if (closed) Segment(last, first, closed, ref along);
            if (closed && _down)
            {
                Corner(_firstPoint, along, _firstAlong);
                Flat(1);
            }
            else
            {
                if (!_down)
                {
                    along = new(place.Scale, 0);
                    StartFigure(first, along);
                }
                Cap(1);
            }
            AddFigure();
        }
        return _result;
    }

    bool Segment(Vector from, Vector to, bool closed, ref Vector along)
    {
        var way = to - from;
        if (way * way < LengthFuzz) return false;
        Begin(from, along, way, closed);
        SetSides(to);
        _left.Line(_currentLeft);
        _right.Line(_currentRight);
        _previous = to;
        _along = along = way;
        return true;
    }

    void Begin(Vector at, Vector along, Vector next, bool closed)
    {
        if (_down)
        {
            Corner(at, along, next);
            return;
        }
        StartFigure(at, next, closed);
        (_firstPoint, _firstAlong) = (at, next);
    }

    void SetAhead(Vector way)
    {
        _ahead = way * (_radius / Math.Sqrt(way * way));
        _offset = _ahead.Right;
    }

    void SetSides(Vector centre) => (_currentLeft, _currentRight) = (centre - _offset, centre + _offset);

    void StartFigure(Vector at, Vector way, bool flat = false)
    {
        _down = true;
        SetAhead(way);
        SetSides(at);
        (_previous, _along) = (at, way);
        _left.Start(_currentRight);
        _right.Start(_currentRight);
        if (flat) Flat(0);
        else Cap(0);
    }

    /// <summary>side: 0 at the start, 1 at the end.</summary>
    void Flat(int side)
    {
        _left.Replace(side == 0 ? _currentRight : _currentLeft);
        _left.Line(side == 0 ? _currentLeft : _currentRight);
    }

    void Cap(int side)
    {
        if (!_round)
        {
            Flat(side);
            return;
        }
        var (start, end) = side == 0 ? (_currentRight, _currentLeft) : (_currentLeft, _currentRight);
        var centre = _previous;
        var across = (end - centre) * Arc;
        var along = side == 0 ? -_ahead : _ahead;
        var middle = centre + along;
        along *= Arc;
        _left.Curve(start + along, middle - across, middle);
        _left.Curve(middle + across, end + along, end);
    }

    void Corner(Vector centre, Vector from, Vector to)
    {
        var (oldAhead, oldOffset) = (_ahead, _offset);
        SetAhead(to);
        var (ahead, offset) = (_ahead, _offset);
        double cross = Vector.Cross(from, to), dot = from * to;
        bool left;
        if (Math.Abs(cross) <= Math.Abs(dot) * 1e-4)
        {
            if (dot > 0)
            {
                (_ahead, _offset) = (oldAhead, oldOffset);
                return;
            }
            left = false;
        }
        else left = cross > 0;

        Vector nextLeft = centre - offset, nextRight = centre + offset;
        var inner = left ? _right : _left;
        inner.Line(centre);
        inner.Line(left ? nextRight : nextLeft);
        _ahead = oldAhead;
        RoundCorner(centre, left ? _currentLeft : _currentRight, left ? nextLeft : nextRight, ahead, left);
        (_ahead, _offset, _previous, _along) = (ahead, offset, centre, to);
    }

    void RoundCorner(Vector centre, Vector from, Vector to, Vector ahead, bool left)
    {
        var rail = left ? _left : _right;
        double dot = ahead * _ahead;
        if (dot > _threshold)
        {
            rail.Line(to);
            if (left) _currentLeft = to;
            else _currentRight = to;
            return;
        }
        if (dot >= 0)
        {
            double d = CurveDistance(dot, _radius);
            rail.Curve(from + _ahead * d, to - ahead * d, to);
        }
        else
        {
            double real = ahead.X * _ahead.X - ahead.Y * _ahead.Y, imaginary = ahead.X * _ahead.Y + ahead.Y * _ahead.X, square = _radius * _radius;
            var middle = new Vector(Math.Sqrt(Math.Abs(0.5 * (square + real))), Math.Sqrt(Math.Abs(0.5 * (square - real))) * (imaginary > 0 ? 1 : -1));
            var direction = left ? -ahead.Right : ahead.Right;
            if (middle * direction < 0) middle = -middle;
            double d = CurveDistance(Math.Abs(ahead * middle), _radius);
            var point = (left ? -middle.Right : middle.Right) + centre;
            rail.Curve(from + _ahead * d, point - middle * d, point);
            rail.Curve(point + middle * d, to - ahead * d, to);
        }
        if (left) _currentLeft = to;
        else _currentRight = to;
    }

    // ---- curves ----

    /// <summary>Returns the direction at the end.</summary>
    Vector Curve(Vector b0, Vector b1, Vector b2, Vector b3)
    {
        const double fuzz = LengthFuzz * Tolerance / 8, tolerance = Tolerance * 6, quarter = tolerance * 0.25;
        var final = b3 - b2;
        if (final * final < fuzz) final = b3 - b1;
        if (final * final < fuzz) final = b3 - b0;

        Vector e0 = b0, e1 = b3 - b0, e2 = (b1 - b2 * 2 + b3) * 6, e3 = (b0 - b1 * 2 + b2) * 6;
        int steps = 1;
        double size = 1;
        void Halve()
        {
            e2 = (e2 + e3) * 0.125;
            e1 = (e1 - e2) * 0.5;
            e3 *= 0.25;
            steps <<= 1;
            size *= 0.5;
        }
        while ((e2.Max > tolerance || e3.Max > tolerance) && size > 1e-3) Halve();
        while (steps > 1)
        {
            e0 += e1;
            var p = e2;
            e1 += p;
            e2 += p - e3;
            e3 = p;
            CurvePoint(e0, e1 * 6 - e2 - e3 * 2, false);
            steps--;
            if (e2.Max > tolerance && size > 1e-3) Halve();
            else
                while ((steps & 1) == 0)
                {
                    var t = e2 * 2 - e3;
                    if (e3.Max > quarter || t.Max > quarter) break;
                    e1 = e1 * 2 + e2;
                    e3 *= 4;
                    e2 = t * 4;
                    steps >>= 1;
                    size *= 2;
                }
        }
        CurvePoint(b3, final, true);
        return final;
    }

    void CurvePoint(Vector point, Vector tangent, bool last)
    {
        const double fuzz = Fuzz * Fuzz;
        var way = point - _previous;
        var ahead = tangent * tangent >= fuzz ? tangent * (_radius / Math.Sqrt(tangent * tangent)) : _ahead;
        if (_ahead * ahead < _threshold && way * way >= fuzz)
        {
            RoundTo(way * (_radius / Math.Sqrt(way * way)), _previous, _along, way);
            Extend(point, way);
            RoundTo(ahead, point, way, tangent);
            if (last) Extend(point, tangent);
        }
        else
        {
            _ahead = ahead;
            _offset = ahead.Right;
            Extend(point, tangent);
        }
        (_along, _previous) = (tangent, point);
    }

    void RoundTo(Vector ahead, Vector centre, Vector from, Vector to)
    {
        var offset = ahead.Right;
        bool left = Vector.Cross(from, to) > 0;
        RoundCorner(centre, left ? _currentLeft : _currentRight, left ? centre - offset : centre + offset, ahead, left);
        (_ahead, _offset, _previous) = (ahead, offset, centre);
    }

    void Extend(Vector point, Vector along)
    {
        SetSides(point);
        _left.Extend(_currentLeft, along, _previous, _currentLeft, point);
        _right.Extend(_currentRight, along, _currentRight, _previous, point);
    }

    void AddFigure()
    {
        var (left, right) = (_left.Points, _right.Points);
        for (int i = 0; i < left.Count; i++)
            switch (left.Steps[i])
            {
                case Outline.Step.Line:
                    _result.Line(left.X[i], left.Y[i]);
                    break;
                case Outline.Step.Curve:
                    _result.Curve(left.X[i], left.Y[i], left.X[i + 1], left.Y[i + 1], left.X[i + 2], left.Y[i + 2]);
                    i += 2;
                    break;
                default:
                    _result.Start(left.X[i], left.Y[i], true);
                    break;
            }
        for (int i = right.Count - 1; i > 0;)
            if (right.Steps[i] == Outline.Step.Line)
            {
                i--;
                _result.Line(right.X[i], right.Y[i]);
            }
            else
            {
                _result.Curve(right.X[i - 1], right.Y[i - 1], right.X[i - 2], right.Y[i - 2], right.X[i - 3], right.Y[i - 3]);
                i -= 3;
            }
    }

    /// <summary>How far the control points of the curve that replaces a piece of circle are, for the scalar product of its two radii.</summary>
    public static double CurveDistance(double dot, double radius)
    {
        double square = radius * radius, a = 0.5 * (square + dot);
        if (a < 0) return 0;
        double b = square - a;
        if (b <= 0) return 0;
        b = Math.Sqrt(b);
        a = 4.0 / 3 * (radius - Math.Sqrt(a));
        return a <= b * Fuzz ? 0 : a / b;
    }
}
