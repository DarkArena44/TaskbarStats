using System.Windows;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>Colours and text styles, close to those of Windows 11.</summary>
public static class Theme
{
    public static readonly Brush
        Background = Px.Brush("#2C2C2C"), Border = Px.Brush("#454545"),
        White = Px.Brush("#FFFFFF"), Label = Px.Brush("#D0D0D0"),
        Sub = Px.Brush("#A6A6A6"),
        Icon = Px.Brush("#D0D0D0"),
        Red = Px.Brush("#EB4C46"), Blue = Px.Brush("#3B86F7"), Orange = Px.Brush("#F09343"), Pink = Px.Brush("#EB445A"),
        Gray = Px.Brush("#6F7070"), Teal = Px.Brush("#58C0CD"), Purple = Px.Brush("#5F55EC"), Green = Px.Brush("#68CE67"),
        RingRed = Px.Brush("#EB534D"), RingBlue = Px.Brush("#3F8FF7"), RingOrange = Px.Brush("#F09748"), RingPink = Px.Brush("#EB4A63"),
        BarTrack = Px.Brush("#535454"), CoreTrack = Px.Brush("#383838"), Button = Px.Brush("#3D3D3D"),
        UploadTile = Px.Brush("#453637"), DownloadTile = Px.Brush("#343C48"),
        TaskbarRed = Px.Brush("#EC5D4E"), TaskbarBlue = Px.Brush("#428CF7");

    // The sizes of Windows 11: 12 for captions, 14 for text, 20 for titles.
    public static readonly TextStyle
        Title = new(20, FontWeights.SemiBold),
        Text = new(14, FontWeights.Normal),
        Strong = new(14, FontWeights.SemiBold),
        Caption = new(12, FontWeights.Normal),
        TaskbarValue = new(12, FontWeights.SemiBold);

    /// <summary>Vertical gradient in absolute coordinates.</summary>
    public static Brush Gradient(double y0, double y1, Color c0, Color c1)
    {
        var b = new LinearGradientBrush(c0, c1, new Point(0, y0), new Point(0, y1)) { MappingMode = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);
}
