using Avalonia.Media.Imaging;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

static partial class Checks
{
    static partial void Prepare(Sampler sampler) => sampler.WatchTraffic = true;

    static void Save(View view, string file, double scale, Brush? background)
    {
        Scaling.Forced = scale;
        view.InvalidateMeasure();
        view.Measure(Size.Infinity);
        view.Arrange(new Rect(view.DesiredSize));
        var size = new PixelSize((int)Math.Ceiling(view.Bounds.Width * scale), (int)Math.Ceiling(view.Bounds.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        using (var dc = bitmap.CreateDrawingContext())
        {
            if (background is not null) dc.FillRectangle(background, new Rect(view.Bounds.Size));
            view.Render(dc);
        }
        bitmap.Save(file, new PngBitmapEncoderOptions());
    }
}
