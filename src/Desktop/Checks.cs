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
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        using (var dc = bitmap.CreateDrawingContext())
        // Not with the resolution of the picture: Avalonia then draws at the wrong scale after a clip.
        using (dc.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            if (background is not null) dc.FillRectangle(background, new Rect(view.Bounds.Size));
            view.Render(dc);
        }
        bitmap.Save(file, new PngBitmapEncoderOptions());
    }
}
