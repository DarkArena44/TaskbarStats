namespace TaskbarStats.Metrics;

internal sealed unsafe class GpuCollector(Pdh pdh)
{
    private sealed record Card(string? Name, string Luid, double Dedicated, double Shared);

    private struct Engine
    {
        public int Key;
        public double Load;
        public bool Decodes;
    }

    private readonly Pdh.Counter _use = pdh.Add(@"\GPU Engine(*)\Utilization Percentage");
    private readonly Pdh.Counter _dedicated = pdh.Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
    private readonly Pdh.Counter _shared = pdh.Add(@"\GPU Adapter Memory(*)\Shared Usage");
    private readonly Dictionary<int, double> _perProcess = [];
    private Engine[] _engines = new Engine[16];
    // The card with the most video memory, so that a PC with two GPUs shows the gaming one.
    private Card? _card;
    private long _nextLook;
    private double _refreshRate;
    private ProcessStat[] _top = [];

    private static Card? FindCard()
    {
        var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        nint factory;
        if (Native.CreateDXGIFactory1(&iid, &factory) != 0) return null;
        Card? best = null;
        // Slot 12 = IDXGIFactory1::EnumAdapters1, slot 10 = IDXGIAdapter1::GetDesc1, slot 2 = Release.
        var enumerate = (delegate* unmanaged<nint, uint, nint*, int>)(*(nint**)factory)[12];
        nint adapter;
        byte* description = stackalloc byte[312]; // DXGI_ADAPTER_DESC1
        for (uint i = 0; enumerate(factory, i, &adapter) == 0; i++)
        {
            nint* methods = *(nint**)adapter;
            bool ok = ((delegate* unmanaged<nint, byte*, int>)methods[10])(adapter, description) == 0;
            ((delegate* unmanaged<nint, uint>)methods[2])(adapter);
            bool software = (*(uint*)(description + 304) & 2) != 0;
            double dedicated = *(ulong*)(description + 272);
            if (!ok || software || dedicated <= (best?.Dedicated ?? -1)) continue;
            best = new Card(Hardware.Clean(new string((char*)description, 0, 128).Split('\0')[0]), $"luid_0x{*(uint*)(description + 300):X8}_0x{*(uint*)(description + 296):X8}", dedicated, *(ulong*)(description + 288));
        }
        ((delegate* unmanaged<nint, uint>)(*(nint**)factory)[2])(factory);
        return best;
    }

    private bool IsShown(ReadOnlySpan<char> instance) => _card is null || instance.Contains(_card.Luid, StringComparison.OrdinalIgnoreCase);

    private double Sum(Pdh.Counter memory)
    {
        double sum = 0;
        foreach (ref readonly var item in memory.Read())
            if (item.IsValid && IsShown(item.Instance)) sum += item.Value;
        return sum;
    }

    public GpuStats Sample(ProcessTable processes, bool details)
    {
        // Its identifier changes when the driver restarts, and it can be late at logon.
        if (Environment.TickCount64 >= _nextLook)
        {
            _nextLook = Environment.TickCount64 + 30_000;
            _card = FindCard();
        }

        _perProcess.Clear();
        int engines = 0;
        // pid_1234_luid_0x00000000_0x0000ABCD_phys_0_eng_3_engtype_3D
        foreach (ref readonly var item in _use.Read())
        {
            if (!item.IsValid) continue;
            var name = item.Instance;
            if (!IsShown(name)) continue;
            int luid = name.IndexOf("_luid_"), type = name.IndexOf("_engtype_");
            if (!name.StartsWith("pid_") || luid < 4 || type < luid || !int.TryParse(name[4..luid], out int pid)) continue;

            int key = string.GetHashCode(name[luid..type]), at = 0;
            while (at < engines && _engines[at].Key != key) at++;
            if (at == engines)
            {
                if (engines == _engines.Length) Array.Resize(ref _engines, engines * 2);
                _engines[engines++] = new Engine { Key = key };
            }
            var kind = name[(type + 9)..];
            _engines[at].Load += item.Value;
            // AMD has one engine for both ways.
            _engines[at].Decodes = kind.StartsWith("VideoDecode") || kind.StartsWith("Video Decode") || kind.StartsWith("VideoCodec") || kind.StartsWith("Video Codec");
            _perProcess[pid] = Math.Min(100, Math.Max(_perProcess.GetValueOrDefault(pid), item.Value));
        }
        double load = 0, decoding = 0;
        foreach (var engine in _engines.AsSpan(0, engines))
        {
            load = Math.Max(load, engine.Load);
            if (engine.Decodes) decoding = Math.Max(decoding, engine.Load);
        }

        double dedicated = Sum(_dedicated), used = dedicated + Sum(_shared);
        // An integrated GPU only has a small reserved block: its real memory is the shared part.
        double percent = _card switch
        {
            { Dedicated: >= 1 << 30 } card => 100 * dedicated / card.Dedicated,
            { Shared: > 0 } card => 100 * used / (card.Dedicated + card.Shared),
            _ => 0,
        };

        if (details)
        {
            _refreshRate = ReadRefreshRate();
            Tops(processes);
        }
        return new GpuStats
        {
            Name = _card?.Name,
            Load = Math.Min(100, load),
            VideoDecodeLoad = Math.Min(100, decoding),
            MemoryUsed = used,
            MemoryPercent = Math.Min(100, percent),
            RefreshRate = _refreshRate,
            Top = _top,
        };
    }

    public ProcessStat[] Tops(ProcessTable processes) => _top = processes.Top(8, p => _perProcess.GetValueOrDefault(p.Pid), skipIdle: true);

    /// <summary>Refresh rate of the screen. The frame rate of a game would need admin tracing.</summary>
    private static double ReadRefreshRate()
    {
        const int size = 292; // DWM_TIMING_INFO, without padding
        var info = stackalloc byte[size];
        *(int*)info = size;
        if (Native.DwmGetCompositionTimingInfo(0, info) != 0) return 0;
        double numerator = *(uint*)(info + 4), denominator = *(uint*)(info + 8); // rateRefresh
        return denominator > 0 ? Math.Round(numerator / denominator) : 0;
    }
}
