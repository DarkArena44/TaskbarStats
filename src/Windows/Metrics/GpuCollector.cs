namespace TaskbarStats.Metrics;

internal sealed class GpuCollector
{
    private readonly Pdh _pdh;
    // The card with the most video memory, so that a PC with two GPUs shows the gaming one.
    private Adapter? _adapter;
    private long _nextLook;

    private sealed record Adapter(string? Name, string Luid, double Dedicated, double Shared);

    public GpuCollector(Pdh pdh) => _pdh = pdh;

    private static unsafe Adapter? FindAdapter()
    {
        var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        if (Native.CreateDXGIFactory1(ref iid, out nint factory) != 0) return null;
        Adapter? best = null;
        // Slot 12 = IDXGIFactory1::EnumAdapters1, slot 10 = IDXGIAdapter1::GetDesc1, slot 2 = Release.
        var enumerate = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)(*(nint**)factory)[12];
        nint adapter;
        byte* description = stackalloc byte[312]; // DXGI_ADAPTER_DESC1
        for (uint i = 0; enumerate(factory, i, &adapter) == 0; i++)
        {
            nint* methods = *(nint**)adapter;
            bool ok = ((delegate* unmanaged[Stdcall]<nint, byte*, int>)methods[10])(adapter, description) == 0;
            ((delegate* unmanaged[Stdcall]<nint, uint>)methods[2])(adapter);
            bool software = (*(uint*)(description + 304) & 2) != 0;
            double dedicated = *(ulong*)(description + 272);
            if (!ok || software || dedicated <= (best?.Dedicated ?? -1)) continue;
            best = new Adapter(Hardware.Clean(new string((char*)description, 0, 128).Split('\0')[0]), $"luid_0x{*(uint*)(description + 300):X8}_0x{*(uint*)(description + 296):X8}", dedicated, *(ulong*)(description + 288));
        }
        ((delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)factory)[2])(factory);
        return best;
    }

    private bool IsShown(string instance) => _adapter is null || instance.Contains(_adapter.Luid, StringComparison.OrdinalIgnoreCase);

    public GpuStats Sample(ProcessTable processes)
    {
        // Its identifier changes when the driver restarts, and it can be late at logon.
        if (Environment.TickCount64 >= _nextLook)
        {
            _nextLook = Environment.TickCount64 + 30_000;
            _adapter = FindAdapter();
        }

        var engines = new Dictionary<string, (double Load, bool Decode)>();
        var perProcess = new Dictionary<int, double>();
        // pid_1234_luid_0x00000000_0x0000ABCD_phys_0_eng_3_engtype_3D
        foreach (var (name, value) in _pdh.Read(@"\GPU Engine(*)\Utilization Percentage"))
        {
            if (!IsShown(name)) continue;
            int luid = name.IndexOf("_luid_", StringComparison.Ordinal);
            int type = name.IndexOf("_engtype_", StringComparison.Ordinal);
            if (!name.StartsWith("pid_") || luid < 4 || type < luid || !int.TryParse(name.AsSpan(4, luid - 4), out int pid)) continue;
            string key = name[luid..type];
            string kind = name[(type + 9)..].Replace(" ", "");
            bool decode = kind.StartsWith("VideoDecode") || kind.StartsWith("VideoCodec"); // AMD has one engine for both ways
            engines[key] = (engines.GetValueOrDefault(key).Load + value, decode);
            perProcess[pid] = Math.Min(100, Math.Max(perProcess.GetValueOrDefault(pid), value));
        }

        double dedicated = _pdh.Read(@"\GPU Adapter Memory(*)\Dedicated Usage").Where(x => IsShown(x.Name)).Sum(x => x.Value);
        double used = dedicated + _pdh.Read(@"\GPU Adapter Memory(*)\Shared Usage").Where(x => IsShown(x.Name)).Sum(x => x.Value);
        // An integrated GPU only has a small reserved block: its real memory is the shared part.
        double percent = _adapter switch
        {
            { Dedicated: >= 1 << 30 } card => 100 * dedicated / card.Dedicated,
            { Shared: > 0 } card => 100 * used / (card.Dedicated + card.Shared),
            _ => 0,
        };

        return new GpuStats
        {
            Name = _adapter?.Name,
            Load = Math.Min(100, engines.Values.Select(e => e.Load).DefaultIfEmpty().Max()),
            VideoDecodeLoad = Math.Min(100, engines.Values.Where(e => e.Decode).Select(e => e.Load).DefaultIfEmpty().Max()),
            MemoryUsed = used,
            MemoryPercent = Math.Min(100, percent),
            RefreshRate = ReadRefreshRate(),
            Top = processes.Top(8, p => perProcess.GetValueOrDefault(p.Pid), skipIdle: true),
        };
    }

    /// <summary>Refresh rate of the screen. The frame rate of a game would need admin tracing.</summary>
    private static double ReadRefreshRate()
    {
        var info = new byte[292];
        BitConverter.GetBytes(info.Length).CopyTo(info, 0);
        if (Native.DwmGetCompositionTimingInfo(0, info) != 0) return 0;
        double numerator = BitConverter.ToUInt32(info, 4), denominator = BitConverter.ToUInt32(info, 8); // rateRefresh
        return denominator > 0 ? Math.Round(numerator / denominator) : 0;
    }
}
