using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

internal sealed class Pdh : IDisposable
{
    private const uint Format = 0x200 | 0x8000; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
    private const int ItemSize = 24;            // name pointer, CStatus + padding, double
    private readonly Dictionary<string, (nint Counter, long NextTry)> _counters = [];
    private nint _query;

    public Pdh()
    {
        if (Native.PdhOpenQueryW(null, 0, out _query) != 0) _query = 0;
    }

    /// <summary>Counters may appear late after logon, so a missing one is tried again every 30 s.</summary>
    private nint Counter(string englishPath)
    {
        if (_counters.TryGetValue(englishPath, out var known) && (known.Counter != 0 || Environment.TickCount64 < known.NextTry))
            return known.Counter;
        if (_query == 0 || Native.PdhAddEnglishCounterW(_query, englishPath, 0, out nint counter) != 0) counter = 0;
        _counters[englishPath] = (counter, Environment.TickCount64 + 30_000);
        return counter;
    }

    public void Collect()
    {
        if (_query != 0) _ = Native.PdhCollectQueryData(_query);
    }

    /// <summary>All instances of an English counter path; empty when it does not exist or has no data yet.</summary>
    public List<(string Name, double Value)> Read(string englishPath)
    {
        nint counter = Counter(englishPath);
        var result = new List<(string Name, double Value)>();
        if (counter == 0) return result;
        uint size = 0;
        if (Native.PdhGetFormattedCounterArrayW(counter, Format, ref size, out _, 0) != Native.PdhMoreData) return result;
        nint buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (Native.PdhGetFormattedCounterArrayW(counter, Format, ref size, out uint count, buffer) != 0) return result;
            for (int i = 0; i < (int)count; i++)
            {
                nint item = buffer + i * ItemSize;
                if ((uint)Marshal.ReadInt32(item, 8) > 1) continue; // neither VALID_DATA nor NEW_DATA
                result.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "",
                    BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    public void Dispose()
    {
        if (_query != 0) _ = Native.PdhCloseQuery(_query);
        _query = 0;
    }
}
