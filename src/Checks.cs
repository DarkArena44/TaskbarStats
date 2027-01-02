using System.Buffers.Binary;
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
    static partial void PreparePictures();
    static partial void Prepare(View view);
    static partial void Talk();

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
            if (i == 1) Talk();
            if (i == 3) Download("https://github.com/DarkArena44/TaskbarStats"); // then silent
            disk.Write(new byte[8 << 20]);
            Thread.Sleep(1000);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            s = sampler.Sample();
            written = Math.Max(written, s.Disk.WriteRate);
            times.Add(watch.Elapsed.TotalMilliseconds);
            traffic |= s.Net.Top.Any(p => p.Name == (OperatingSystem.IsMacOS() ? "curl" : "TaskbarStats") && p.Value > 0);
        }

        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }
        Check(s.Cpu.Total is >= 0 and <= 100 && Math.Abs(s.Cpu.Total - s.Cpu.System - s.Cpu.User) < 1, "cpu total = system + user");
        Check(s.Cpu.Cores.Length == Math.Min(64, Environment.ProcessorCount), "one load per core");
        Check(s.Cpu.FrequencyMHz is > 200 and < 10000 || OperatingSystem.IsMacOS(), "cpu frequency");
        Check(s.Cpu.Top.Length > 0 && s.Cpu.Top.All(p => p.Name.Length > 0 && p.Value <= 100), "cpu processes");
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
        Check(new[] { s.Cpu.Top, s.Ram.Top, s.Disk.Top, s.Net.Top }.All(top => top.Count(p => p.Name is "svchost" or "RuntimeBroker" or "mdworker_shared") == top.Where(p => p.Name is "svchost" or "RuntimeBroker" or "mdworker_shared").DistinctBy(p => p.Name).Count()), "one line for each program");
        Check(Cleaner.Leftovers(
        [
            new(1, 0, 1, "left", false), new(2, 1, 2, "left", false), // a closed program and its helper
            new(3, 0, 1, "open", true), new(4, 3, 2, "open", false), // one that is open
            new(5, 0, 1, null, true), new(6, 5, 2, "used", false), // works for a program that runs
            new(7, 0, 1, "host", false), new(8, 7, 2, null, true), // another program depends on it
            new(9, 5, 0, "reused", false), // its parent ended, and a newer program has that identifier
        ]).Select(p => p.Pid).SequenceEqual([1, 2, 9]), "what remains of closed programs");
        Check(Cleaner.Look().Where(p => p.Pid == Environment.ProcessId).All(p => p.InUse), "the cleaning keeps this app");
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
        PreparePictures();
        var bar = new BarView { Large = true };
        bar.Update(Samples.Data, lightTaskbar: false);
        Save(bar, folder, "Bar", Px.Brush("#000000"));

        var history = Samples.History();
        Icons.Prepare([.. Samples.Data.Cpu.Top, .. Samples.Data.Ram.Top, .. Samples.Data.Disk.Top, .. Samples.Data.Net.Top, .. Samples.Data.Gpu.Top]);
        Thread.Sleep(3000); // they are read in the background
        var none = new PanelActions(() => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => "MAJ", p => p.Name is not ("dwm" or "WindowServer"), _ => false, () => { }, () => "Nettoyer");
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

    static unsafe void Save(View view, string file, double scale, Brush? background)
    {
        Prepare(view);
        view.Fit(double.PositiveInfinity);
        int width = (int)Math.Ceiling(view.Width * scale), height = (int)Math.Ceiling(view.Height * scale);
        var pixels = new uint[width * height];
        fixed (uint* p = pixels)
        using (var canvas = new Canvas())
        {
            canvas.Begin(p, width, height, scale);
            if (background is not null) canvas.Rectangle(background, null, 0, 0, view.Width, view.Height, 0);
            view.Paint(canvas, scale);
        }
        WritePng(file, pixels, width, height);
    }

    /// <summary>Without compression: only the build reads these pictures.</summary>
    static void WritePng(string file, uint[] pixels, int width, int height)
    {
        int row = width * 4 + 1, size = row * height, blocks = (size + 65534) / 65535;
        var data = new byte[2 + size + blocks * 5 + 4];
        (data[0], data[1]) = (0x78, 0x01);
        uint a = 1, b = 0;
        for (int i = 0, at = 2; i < size; i++)
        {
            if (i % 65535 == 0)
            {
                int length = Math.Min(65535, size - i);
                data[at] = (byte)(i + length == size ? 1 : 0);
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at + 1), (ushort)length);
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at + 3), (ushort)~length);
                at += 5;
            }
            int x = i % row - 1;
            byte value = 0;
            if (x >= 0)
            {
                uint p = pixels[i / row * width + x / 4], alpha = p >> 24;
                value = (x & 3) == 3 ? (byte)alpha : alpha == 0 ? (byte)0 : (byte)Math.Min(255, ((p >> (16 - 8 * (x & 3))) & 255) * 255 / alpha);
            }
            data[at++] = value;
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(data.Length - 4), b << 16 | a);

        using var stream = File.Create(file);
        stream.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        Chunk("IHDR"u8, header);
        Chunk("IDAT"u8, data);
        Chunk("IEND"u8, []);

        void Chunk(ReadOnlySpan<byte> kind, ReadOnlySpan<byte> content)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
            stream.Write(number);
            stream.Write(kind);
            stream.Write(content);
            uint crc = uint.MaxValue;
            foreach (byte x in kind) crc = Next(crc, x);
            foreach (byte x in content) crc = Next(crc, x);
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            stream.Write(number);
        }

        static uint Next(uint crc, byte x)
        {
            crc ^= x;
            for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xedb88320 : crc >> 1;
            return crc;
        }
    }
}
