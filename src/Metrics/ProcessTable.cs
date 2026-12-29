using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

/// <summary>Seconds since the previous call, 0 on the first one.</summary>
internal sealed class Clock
{
    private long _last;

    public double Lap()
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = _last == 0 ? 0 : (now - _last) / (double)Stopwatch.Frequency;
        _last = now;
        return seconds;
    }
}

internal sealed class Proc
{
    public int Pid;
    public long Created;
    public string Name = "";
    public double Cpu;          // % of one core
    public double PrivateBytes;
    public double ReadRate;
    public double WriteRate;
}

internal sealed class ProcessTable : IDisposable
{
    private const string Compression = "Memory Compression";
    private readonly Clock _clock = new();
    private Dictionary<(int, long), (long Cpu, long Read, long Write)> _previous = [];
    private readonly Dictionary<(int, long), string?> _paths = [];
    private List<Proc> _processes = [];
    private int _size = 1 << 20;
    private nint _buffer;

    public double CompressedBytes { get; private set; }

    public void Update()
    {
        if (_buffer == 0) _buffer = Marshal.AllocHGlobal(_size);
        int status;
        while ((status = Native.NtQuerySystemInformation(5, _buffer, _size, out int needed)) == Native.StatusInfoLengthMismatch)
        {
            _size = Math.Max(needed + 65536, _size * 2);
            Marshal.FreeHGlobal(_buffer);
            _buffer = 0;
            _buffer = Marshal.AllocHGlobal(_size);
        }
        if (status != 0) throw new InvalidOperationException($"NtQuerySystemInformation 0x{status:X8}");

        double seconds = _clock.Lap();
        var next = new Dictionary<(int, long), (long Cpu, long Read, long Write)>(_previous.Count);
        var list = new List<Proc>(_previous.Count);
        double compressed = 0;
        nint entry = _buffer;
        while (true)
        {
            int pid = (int)Marshal.ReadInt64(entry, 80);
            if (pid != 0)
            {
                long created = Marshal.ReadInt64(entry, 32);
                int length = (ushort)Marshal.ReadInt16(entry, 56);
                nint text = Marshal.ReadIntPtr(entry, 64);
                string name = text == 0 ? "" : Marshal.PtrToStringUni(text, length / 2);
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                if (name == "MemCompression") name = Compression;
                if (name == Compression) compressed = Marshal.ReadInt64(entry, 144); // total working set

                var now = (Cpu: Marshal.ReadInt64(entry, 40) + Marshal.ReadInt64(entry, 48),
                    Read: Marshal.ReadInt64(entry, 232), Write: Marshal.ReadInt64(entry, 240));
                var process = new Proc { Pid = pid, Created = created, Name = name, PrivateBytes = Marshal.ReadInt64(entry, 8) };
                if (seconds > 0 && _previous.TryGetValue((pid, created), out var before))
                {
                    process.Cpu = Math.Max(0, now.Cpu - before.Cpu) / (seconds * 1e7) * 100;
                    process.ReadRate = Math.Max(0, now.Read - before.Read) / seconds;
                    process.WriteRate = Math.Max(0, now.Write - before.Write) / seconds;
                }
                next[(pid, created)] = now;
                list.Add(process);
            }
            int offset = Marshal.ReadInt32(entry);
            if (offset == 0) break;
            entry += offset;
        }

        _previous = next;
        _processes = list;
        CompressedBytes = compressed;
        foreach (var key in _paths.Keys.Where(k => !next.ContainsKey(k)).ToList()) _paths.Remove(key);
    }

    public ProcessStat[] Top(int count, Func<Proc, double> value, Func<Proc, double>? value2 = null, bool skipIdle = false) =>
        _processes
            .Where(p => p.Name != Compression)
            .Select(p => (Process: p, Value: value(p), Value2: value2?.Invoke(p) ?? 0))
            .Where(x => !skipIdle || x.Value + x.Value2 > 0)
            .OrderByDescending(x => x.Value + x.Value2)
            .Take(count)
            .Select(x => new ProcessStat(x.Process.Pid, x.Process.Name, PathOf(x.Process), x.Value, x.Value2))
            .ToArray();

    private string? PathOf(Proc process)
    {
        var key = (process.Pid, process.Created);
        if (_paths.TryGetValue(key, out string? path)) return path;
        nint handle = Native.OpenProcess(0x1000, false, process.Pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (handle != 0)
        {
            var chars = new char[1024];
            uint size = (uint)chars.Length;
            if (Native.QueryFullProcessImageNameW(handle, 0, chars, ref size)) path = new string(chars, 0, (int)size);
            Native.CloseHandle(handle);
        }
        _paths[key] = path;
        return path;
    }

    public void Dispose()
    {
        if (_buffer != 0) Marshal.FreeHGlobal(_buffer);
        _buffer = 0;
    }
}
