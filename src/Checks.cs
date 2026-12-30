using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

/// <summary>Two checks run by the build: real collectors, and pictures of the panels with sample data.</summary>
static partial class Checks
{
    static partial void Prepare(Sampler sampler);

    public static int TestCollectors(string file)
    {
        using var sampler = new Sampler();
        Prepare(sampler);
        Snapshot s = sampler.Sample();
        double written = 0;
        var times = new List<double>();
        bool traffic = false;
        string scratch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarStats.test");
        using var disk = new FileStream(scratch, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough | FileOptions.DeleteOnClose);
        for (int i = 0; i < 8; i++)
        {
            if (i == 3) Download("https://github.com/DarkArena44/TaskbarStats"); // then silent
            disk.Write(new byte[8 << 20]);
            Thread.Sleep(1000);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            s = sampler.Sample();
            written = Math.Max(written, s.Disk.WriteRate);
            times.Add(watch.Elapsed.TotalMilliseconds);
            traffic |= s.Net.Top.Any(p => p.Name == "TaskbarStats" && p.Value > 0);
        }

        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }
        Check(s.Cpu.Total is >= 0 and <= 100 && Math.Abs(s.Cpu.Total - s.Cpu.System - s.Cpu.User) < 1, "cpu total = system + user");
        Check(s.Cpu.Cores.Length == Math.Min(64, Environment.ProcessorCount), "one load per core");
        Check(s.Cpu.FrequencyMHz is > 200 and < 10000 || OperatingSystem.IsMacOS(), "cpu frequency");
        Check(s.Cpu.Top.Length > 0 && s.Cpu.Top.All(p => p.Name.Length > 0), "cpu processes");
        Check(Math.Abs(s.Ram.App + s.Ram.Wired + s.Ram.Compressed - s.Ram.Used) < 1e6, "ram parts add up");
        Check(s.Ram.UsedPercent is > 1 and < 100 && s.Ram.Top.Length == 8, "ram");
        Check(s.Disk.UsedPercent is > 1 and < 100, "disk space");
        Check(written > 4e6, $"disk write rate {written:0}");
        Check(s.Net.InterfaceUp && s.Net.LocalIp.Contains('.') && s.Net.MacAddress.Length == 17, "network interface");
        Check(s.Net.PublicIp is not null, "public ip");
        Check(s.Net.Online && s.Net.LatencyMs > 0 && s.Net.Connectivity.Length > 1, "latency");
        Check(s.Cpu.Name is not null && s.Ram.Name is not null && (s.Disk.Name is not null || s.Cpu.Name.Contains("Virtual")) && s.Net.Name is not null, "hardware names");
        Check(!s.Net.ProcessRatesAvailable || traffic, "network of this process");
        Check(!Tasks.CanEnd(new ProcessStat(OperatingSystem.IsMacOS() ? 1 : 4, "system", null, 0)), "the system cannot be ended");
        Check(!Tasks.CanEnd(new ProcessStat(Environment.ProcessId, "reused", null, 0) { Created = 1 }), "nor a program that took the identifier of another");
        // One slow sample can come from a busy machine, two come from the app.
        times.Sort();
        double slowest = times[^1];
        Check(times[^2] < 300, $"sampling time {times[^2]:0} ms");

        // Addresses stay out of public build logs.
        var shown = s with { Net = s.Net with { PublicIp = s.Net.PublicIp is null ? null : "ok", MacAddress = "ok", LocalIp = "ok" } };
        var context = new Json(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        File.WriteAllText(file, JsonSerializer.Serialize(new Report(failures, slowest, shown), context.Report));
        return failures.Count;
    }

    internal sealed record Report(List<string> failures, double slowest, Snapshot shown);

    [JsonSerializable(typeof(Report))]
    sealed partial class Json : JsonSerializerContext;

    static void Download(string address)
    {
        using var web = Web.Get(address, 30);
        var buffer = new byte[1 << 16];
        while (web.Read(buffer) > 0) { }
    }

    public static int RenderPanels(string folder)
    {
        Directory.CreateDirectory(folder);
        var bar = new BarView { Large = true };
        bar.Update(Samples.Data, lightTaskbar: false);
        Save(bar, folder, "Bar", Px.Brush("#000000"));

        var history = Samples.History();
        Icons.Prepare([.. Samples.Data.Cpu.Top, .. Samples.Data.Ram.Top, .. Samples.Data.Disk.Top, .. Samples.Data.Net.Top, .. Samples.Data.Gpu.Top]);
        Thread.Sleep(3000); // they are read in the background
        var none = new PanelActions(() => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => "MAJ", p => p.Name is not ("dwm" or "WindowServer"), _ => false);
        foreach (var kind in Enum.GetValues<PanelKind>())
        {
            var view = new PanelView(kind, history, none);
            view.Update(Samples.Data);
            Save(view, folder, kind.ToString(), null);
            view.PointAt(row: 1);
            Save(view, folder, kind + "-hover", null);
        }
        return 0;
    }

    /// <summary>Two pictures: as on a screen at 200 %, and as on a screen at 100 %.</summary>
    static void Save(View view, string folder, string name, Brush? background)
    {
        Save(view, Path.Combine(folder, name + ".png"), 2, background);
        Save(view, Path.Combine(folder, name + "-100.png"), 1, background);
    }
}
