using System.Windows;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>Colours read from the reference screenshots, and text styles fitted to them.</summary>
public static class Theme
{
    public static readonly Brush
        Background = Px.Brush("#343536"), Border = Px.Brush("#4B4C4C"),
        White = Px.Brush("#FFFFFF"), InfoValue = Px.Brush("#E0E0E0"), Label = Px.Brush("#D7D7D7"),
        Sub = Px.Brush("#A3A4A4"), Column = Px.Brush("#8E8F8F"), Section = Px.Brush("#7E7F7F"),
        Icon = Px.Brush("#ABAAAB"), Rule = Px.Brush("#4B4C4D"), FaintRule = Px.Brush("#303131"),
        Red = Px.Brush("#EB4C46"), Blue = Px.Brush("#3B86F7"), Orange = Px.Brush("#F09343"), Pink = Px.Brush("#EB445A"),
        Gray = Px.Brush("#6F7070"), Teal = Px.Brush("#58C0CD"), Purple = Px.Brush("#5F55EC"), Green = Px.Brush("#68CE67"),
        RingRed = Px.Brush("#EB534D"), RingBlue = Px.Brush("#3F8FF7"), RingOrange = Px.Brush("#F09748"), RingPink = Px.Brush("#EB4A63"),
        BarTrack = Px.Brush("#535454"), CoreTrack = Px.Brush("#2B2B2B"), Button = Px.Brush("#494A4A"), ButtonText = Px.Brush("#E3E3E3"),
        UploadTile = Px.Brush("#453637"), DownloadTile = Px.Brush("#343C48"),
        TaskbarRed = Px.Brush("#EC5D4E"), TaskbarBlue = Px.Brush("#428CF7");

    public static readonly TextStyle
        Title = new(32, FontWeights.Medium, 0.936),
        Ring = new(38, FontWeights.SemiBold, 0.93),
        InfoTitle = new(25.2, FontWeights.Bold, 0.95),
        InfoSub = new(17, FontWeights.Medium, 0.97),
        SectionTitle = new(22.6, FontWeights.Medium, 0.974),
        Row = new(25.2, FontWeights.Medium, 0.935),
        RowValue = new(26.5, FontWeights.Bold, 0.96),
        ColumnTitle = new(22, FontWeights.SemiBold, 1.01),
        SmallValue = new(21.8, FontWeights.Bold, 0.98),
        TransferValue = new(21.4, FontWeights.SemiBold, 0.93),
        ChartLabel = new(18.2, FontWeights.Normal, 0.97),
        LoadLabel = new(19.8, FontWeights.Medium, 1.015),
        LoadValue = new(32, FontWeights.Bold, 1.02),
        Rate = new(42, FontWeights.Bold, 1.03),
        RateUnit = new(25.2, FontWeights.SemiBold, 0.93),
        RateLabel = new(22.6, FontWeights.Medium, 0.95),
        ButtonLabel = new(23.3, FontWeights.Medium, 0.935),
        TaskbarLabel = new(14, FontWeights.Normal, 1.045),
        TaskbarValue = new(24, FontWeights.Medium),
        TaskbarRate = new(18.2, FontWeights.Medium, 0.983);

    /// <summary>Vertical gradient in absolute coordinates.</summary>
    public static Brush Gradient(double y0, double y1, Color c0, Color c1)
    {
        var b = new LinearGradientBrush(c0, c1, new Point(0, y0), new Point(0, y1)) { MappingMode = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);
}
