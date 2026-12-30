using System.Globalization;

namespace TaskbarStats.UI;

public readonly record struct Point(double X, double Y);

public readonly record struct Size(double Width, double Height);

public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Left => X;

    public bool Contains(Point p) => p.X >= X && p.X - Width <= X && p.Y >= Y && p.Y - Height <= Y;
}

public readonly record struct Color(byte A, byte R, byte G, byte B)
{
    /// <summary>"#RRGGBB" or "#AARRGGBB".</summary>
    public static Color Parse(string hex)
    {
        uint v = uint.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new(hex.Length > 7 ? (byte)(v >> 24) : (byte)255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}

/// <summary>One colour, or a vertical gradient from Y0 to Y1.</summary>
public sealed record Brush(Color Color, double Opacity = 1)
{
    public Color End { get; init; }
    public double Y0 { get; init; }
    public double Y1 { get; init; }
    public bool IsGradient { get; init; }
}

/// <summary>A line. Its corners are always round.</summary>
public sealed record Pen(Brush Brush, double Width, bool Round = true);
