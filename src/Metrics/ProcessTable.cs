using System.Diagnostics;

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
    public int Parent { get; set; } // only known on Windows, as the next one
    public int Session { get; set; }
    public double Cpu;          // % of one core
    public double PrivateBytes;
    public double ReadRate;
    public double WriteRate;

    // Totals since its start, to compute the next rates.
    private long _cpuTime, _read, _written;
    internal int Round;
    private string? _path;
    private bool _pathRead;

    /// <summary>cpuTime in units of 100 ns. No rates on the first call, or when no time has passed.</summary>
    public void Count(long cpuTime, long read, long written, double seconds, bool isNew)
    {
        bool known = !isNew && seconds > 0;
        Cpu = known ? Math.Max(0, cpuTime - _cpuTime) / (seconds * 1e7) * 100 : 0;
        ReadRate = known ? Math.Max(0, read - _read) / seconds : 0;
        WriteRate = known ? Math.Max(0, written - _written) / seconds : 0;
        (_cpuTime, _read, _written) = (cpuTime, read, written);
    }

    public string? Path
    {
        get
        {
            if (!_pathRead) _path = ProcessTable.ReadPath(Pid);
            _pathRead = true;
            return _path;
        }
    }
}

/// <summary>The programs that run. Kept from one reading to the next, so that reading them again costs no memory.</summary>
internal sealed partial class ProcessTable
{
    private const string Compression = "Memory Compression";
    private readonly Clock _clock = new();
    private readonly Dictionary<(int, long), Proc> _known = [];
    private readonly List<Proc> _processes = [];
    private int _round;

    public IReadOnlyList<Proc> All => _processes;

    private void Begin()
    {
        _round++;
        _processes.Clear();
    }

    private Proc Next(int pid, long created, out bool isNew)
    {
        isNew = !_known.TryGetValue((pid, created), out var process);
        if (isNew) _known.Add((pid, created), process = new Proc { Pid = pid, Created = created });
        process!.Round = _round;
        _processes.Add(process);
        return process;
    }

    /// <summary>Forgets the programs that have ended.</summary>
    private void End()
    {
        if (_known.Count == _processes.Count) return;
        foreach (var (key, process) in _known)
            if (process.Round != _round) _known.Remove(key);
    }

    /// <summary>The highest sums first. Equal ones keep the order of the system.</summary>
    public ProcessStat[] Top(int count, Func<Proc, double> value, Func<Proc, double>? value2 = null, bool skipIdle = false)
    {
        Span<int> best = stackalloc int[count];
        Span<double> sums = stackalloc double[count];
        int found = 0;
        for (int i = 0; i < _processes.Count; i++)
        {
            var process = _processes[i];
            double sum = value(process) + (value2?.Invoke(process) ?? 0);
            if ((skipIdle && !(sum > 0)) || (found == count && !(sum > sums[^1])) || process.Name == Compression) continue;
            int at = found < count ? found++ : count - 1;
            for (; at > 0 && sum > sums[at - 1]; at--) (best[at], sums[at]) = (best[at - 1], sums[at - 1]);
            (best[at], sums[at]) = (i, sum);
        }
        var top = new ProcessStat[found];
        for (int i = 0; i < found; i++)
        {
            var process = _processes[best[i]];
            top[i] = new ProcessStat(process.Pid, process.Name, process.Path, value(process), value2?.Invoke(process) ?? 0) { Created = process.Created };
        }
        return top;
    }
}
