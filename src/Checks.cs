using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

/// <summary>Two checks run by the build: real collectors, and pictures of the panels with sample data.</summary>
static class Checks
{
    public static int TestCollectors(string file)
    {
        using var sampler = new Sampler();
        Snapshot s = sampler.Sample();
        double slowest = 0, written = 0;
        string scratch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarStats.test");
        using var disk = new FileStream(scratch, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough | FileOptions.DeleteOnClose);
        for (int i = 0; i < 8; i++)
        {
            disk.Write(new byte[8 << 20]);
            Thread.Sleep(1000);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            s = sampler.Sample();
            written = Math.Max(written, s.Disk.WriteRate);
            slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
        }

        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }
        Check(s.Cpu.Total is >= 0 and <= 100 && Math.Abs(s.Cpu.Total - s.Cpu.System - s.Cpu.User) < 1, "cpu total = system + user");
        Check(s.Cpu.Cores.Length == Math.Min(64, Environment.ProcessorCount), "one load per core");
        Check(s.Cpu.FrequencyMHz is > 200 and < 10000, "cpu frequency");
        Check(s.Cpu.Top.Length > 0 && s.Cpu.Top.All(p => p.Name.Length > 0), "cpu processes");
        Check(Math.Abs(s.Ram.App + s.Ram.Wired + s.Ram.Compressed - s.Ram.Used) < 1e6, "ram parts add up");
        Check(s.Ram.UsedPercent is > 1 and < 100 && s.Ram.Top.Length == 8, "ram");
        Check(s.Disk.UsedPercent is > 1 and < 100, "disk space");
        Check(written > 4e6, $"disk write rate {written:0}");
        Check(s.Net.InterfaceUp && s.Net.LocalIp.Contains('.') && s.Net.MacAddress.Length == 17, "network interface");
        Check(s.Net.PublicIp is not null, "public ip");
        Check(s.Net.Online && s.Net.LatencyMs > 0 && s.Net.Connectivity.Length > 1, "latency");
        Check(slowest < 300, $"sampling time {slowest:0} ms");

        // Addresses stay out of public build logs.
        var shown = s with { Net = s.Net with { PublicIp = s.Net.PublicIp is null ? null : "ok", MacAddress = "ok", LocalIp = "ok" } };
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(file, JsonSerializer.Serialize(new { failures, slowest, shown }, options));
        return failures.Count;
    }

    public static int RenderPanels(string folder)
    {
        Directory.CreateDirectory(folder);
        var bar = new BarView();
        bar.Update(Sample, lightTaskbar: false);
        Save(bar, folder, "Bar", Brushes.Black);

        var history = SampleHistory();
        var none = new PanelActions(() => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { });
        foreach (var kind in Enum.GetValues<PanelKind>())
        {
            var view = new PanelView(kind, history, none);
            view.Update(Sample);
            Save(view, folder, kind.ToString(), null);
        }
        TempFonts(folder);
        return 0;
    }

    static void TempFonts(string folder)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Theme.Background, null, new Rect(0, 0, 760, 300));
            double y = 6;
            foreach (var f in new[] { "Segoe UI Variable Text", "Segoe UI Variable", "Segoe UI Variable Small", "Segoe UI Variable Display", "Segoe UI" })
            {
                foreach (var (mode, x) in new[] { (TextFormattingMode.Ideal, 8.0), (TextFormattingMode.Display, 384.0) })
                {
                    double cx = x;
                    foreach (var w in new[] { FontWeights.Normal, FontWeights.SemiBold })
                    {
                        var t = new FormattedText("Système 89.8% claude", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(f), FontStyles.Normal, w, FontStretches.Normal), 14, Theme.White, null, mode, 1);
                        dc.DrawText(t, new Point(cx, y)); cx += 170;
                    }
                }
                y += 26;
            }
        }
        var bmp = new RenderTargetBitmap(760, 140, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        using var stream = File.Create(Path.Combine(folder, "TempFonts.png"));
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(bmp) } }.Save(stream);
        File.WriteAllLines(Path.Combine(folder, "fonts.txt"), Fonts.SystemFontFamilies.Select(f => f.Source).Where(n => n.StartsWith("Segoe")));
    }

    /// <summary>Two pictures: as on a screen at 200 %, and as on a screen at 100 %.</summary>
    static void Save(FrameworkElement view, string folder, string name, Brush? background)
    {
        Save(view, Path.Combine(folder, name + ".png"), 2, background);
        Save(view, Path.Combine(folder, name + "-100.png"), 1, background);
    }

    static void Save(FrameworkElement view, string file, double scale, Brush? background)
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

    const double Mo = 1024 * 1024, Go = 1024 * Mo;

    static ProcessStat P(string name, double value, double value2 = 0) => new(0, name, null, value, value2);

    /// <summary>Sample numbers, with documentation-only network addresses.</summary>
    static readonly Snapshot Sample = new(
        new CpuStats
        {
            Total = 12, System = 5, User = 7, Uptime = new TimeSpan(12, 0, 48, 0), FrequencyMHz = 1384,
            Cores = [new(23, true), new(23, true), new(17, true), new(9, true), new(16, false), new(7, false), new(4, false), new(0, false)],
            Efficiency = new(17, 1818), Performance = new(7, 949), Load1 = 4.15, Load5 = 2.71, Load15 = 2.01,
            Top = [P("dwm", 53), P("TaskbarStats", 5.5), P("SnippingTool", 4.1), P("claude", 1.1), P("svchost", 1), P("opera", 0.9), P("SearchHost", 0.4), P("explorer", 0.2)],
        },
        new RamStats
        {
            App = 2.02 * Go, Wired = 1.4 * Go, Compressed = 2.64 * Go, Used = 6.06 * Go, Free = 1.94 * Go, Swap = 1.58 * Go,
            PressurePercent = 55, Pressure = MemoryPressure.Warning,
            Top = [P("opera", 615 * Mo), P("dwm", 524 * Mo), P("claude", 472 * Mo), P("opera", 472 * Mo), P("opera", 348 * Mo), P("opera", 283 * Mo), P("opera", 258 * Mo), P("opera", 257 * Mo)],
        },
        new DiskStats
        {
            Free = 104.7e9, Used = 140.4e9, ReadRate = 328e3, WriteRate = 0, TotalRead = 1.1e12, TotalWritten = 276.37e9, TemperatureC = 27, HealthPercent = 99,
            Top = [P("claude", 82e3), P("TaskbarStats", 66e3), P("claude", 49e3)],
        },
        new NetStats
        {
            UploadRate = 1e3, DownloadRate = 1e3, Online = true, LatencyMs = 29.92, JitterMs = 23.91, Connectivity = [.. Enumerable.Repeat(true, 90)],
            TotalUpload = 264.1e6, TotalDownload = 18.7e9, NetworkName = null, InterfaceName = "Wi-Fi", InterfaceUp = true,
            MacAddress = "00:00:5e:00:53:01", LocalIp = "192.0.2.10", PublicIp = "2001:db8:1234:5678:9abc:def0:1234:5678", CountryCode = "FR", ProcessRatesAvailable = true,
            Top = [P("TaskbarStats", 0), P("MsMpEng", 0), P("claude", 0), P("claude", 0), P("opera", 0), P("Discord", 0), P("SearchHost", 0), P("explorer", 0)],
        },
        new GpuStats
        {
            Load = 25, VideoDecodeLoad = 0, MemoryUsed = 206.4 * Mo, MemoryPercent = 40, Fps = 60,
            Top = [P("dwm", 27), P("System", 0), P("StartMenuExperienceHost", 0), P("SearchHost", 0), P("ShellExperienceHost", 0), P("Discord", 0), P("opera", 0), P("Widgets", 0)],
        });

    static Histories SampleHistory()
    {
        var random = new Random(4);
        var h = new Histories();
        for (int i = 0; i < 100; i++)
        {
            double spike = Math.Pow(random.NextDouble(), 6);
            h.Cpu.Push(12 + 70 * spike);
            h.Ram.Push(76 + 2 * random.NextDouble());
            h.DiskRead.Push(430e6 * Math.Pow(random.NextDouble(), 9));
            h.DiskWrite.Push(65.9e6 * Math.Pow(random.NextDouble(), 14));
            h.Upload.Push(837e3 * Math.Pow(random.NextDouble(), 18));
            h.Download.Push(2e6 * Math.Pow(random.NextDouble(), 14));
            h.Gpu.Push(12 + 50 * spike);
            h.GpuMemory.Push(38 + 30 * spike);
        }
        return h;
    }
}
