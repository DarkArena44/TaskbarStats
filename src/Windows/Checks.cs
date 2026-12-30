using System.IO;
using System.Windows.Media.Imaging;

namespace TaskbarStats;

static partial class Checks
{
    static void Save(View view, string file, double scale, Brush? background)
    {
        VisualTreeHelper.SetRootDpi(view, new DpiScale(scale, scale));
        view.InvalidateVisual();
        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));
        view.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale), (int)Math.Ceiling(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        if (background is not null)
        {
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen()) dc.DrawRectangle(background, null, new Rect(view.RenderSize));
            bitmap.Render(back);
        }
        bitmap.Render(view);
        using var stream = File.Create(file);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        png.Save(stream);
    }
}
