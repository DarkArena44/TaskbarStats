using System.Windows;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>Colours read from the reference screenshots, and text styles.</summary>
public static class Theme
{
    public static readonly Brush
        Background = Px.Brush("#343536"), Border = Px.Brush("#4B4C4C"),
        White = Px.Brush("#FFFFFF"), InfoValue = Px.Brush("#E0E0E0"), Label = Px.Brush("#D7D7D7"),
        Sub = Px.Brush("#A3A4A4"), Column = Px.Brush("#A3A4A4"), Section = Px.Brush("#A3A4A4"),
        Icon = Px.Brush("#ABAAAB"), Rule = Px.Brush("#4B4C4D"), FaintRule = Px.Brush("#303131"),
        Red = Px.Brush("#EB4C46"), Blue = Px.Brush("#3B86F7"), Orange = Px.Brush("#F09343"), Pink = Px.Brush("#EB445A"),
        Gray = Px.Brush("#6F7070"), Teal = Px.Brush("#58C0CD"), Purple = Px.Brush("#5F55EC"), Green = Px.Brush("#68CE67"),
        RingRed = Px.Brush("#EB534D"), RingBlue = Px.Brush("#3F8FF7"), RingOrange = Px.Brush("#F09748"), RingPink = Px.Brush("#EB4A63"),
        BarTrack = Px.Brush("#535454"), CoreTrack = Px.Brush("#2B2B2B"), Button = Px.Brush("#494A4A"), ButtonText = Px.Brush("#E3E3E3"),
        UploadTile = Px.Brush("#453637"), DownloadTile = Px.Brush("#343C48"),
        TaskbarRed = Px.Brush("#EC5D4E"), TaskbarBlue = Px.Brush("#428CF7");

    public static readonly TextStyle
        Title = new(16, FontWeights.SemiBold),
        Ring = new(19, FontWeights.SemiBold),
        InfoTitle = new(13, FontWeights.SemiBold),
        InfoSub = new(11, FontWeights.Normal),
        SectionTitle = new(12, FontWeights.Normal),
        Row = new(13, FontWeights.Normal),
        RowValue = new(13, FontWeights.SemiBold),
        ColumnTitle = new(12, FontWeights.Normal),
        TransferValue = new(12, FontWeights.SemiBold),
        ChartLabel = new(11, FontWeights.Normal),
        LoadLabel = new(12, FontWeights.Normal),
        LoadValue = new(16, FontWeights.SemiBold),
        Rate = new(21, FontWeights.SemiBold),
        RateUnit = new(13, FontWeights.SemiBold),
        RateLabel = new(12, FontWeights.Normal),
        ButtonLabel = new(12, FontWeights.Normal),
        TaskbarLabel = new(10, FontWeights.Normal),
        TaskbarValue = new(14, FontWeights.SemiBold),
        TaskbarRate = new(11, FontWeights.Normal);

    /// <summary>Vertical gradient in absolute coordinates.</summary>
    public static Brush Gradient(double y0, double y1, Color c0, Color c1)
    {
        var b = new LinearGradientBrush(c0, c1, new Point(0, y0), new Point(0, y1)) { MappingMode = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);
}
