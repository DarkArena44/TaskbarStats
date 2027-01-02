using System.Globalization;
using System.Text;
using TaskbarStats.Mac;

namespace TaskbarStats.Metrics;

internal sealed unsafe partial class ProcessTable
{
    private readonly double _hundredNanoseconds = Timebase() / 100;
    private readonly Clock _othersClock = new();
    private long _othersRead;
    private Dictionary<int, (double Cpu, double Memory, double Seconds, string Name)> _others = [];
    private int[] _pids = new int[1024];

    private static double Timebase()
    {
        uint* t = stackalloc uint[2];
        Native.mach_timebase_info(t);
        return (double)t[0] / t[1];
    }

    /// <summary>"othersEvery": in milliseconds. macOS only lets a program measure the processes of its user. The tool "ps" may see the others, but is slower.</summary>
    public void Update(int othersEvery)
    {
        double seconds = _clock.Lap();
        int count;
        while (true)
        {
            fixed (int* p = _pids) count = Native.proc_listallpids(p, _pids.Length * sizeof(int));
            if (count < _pids.Length) break;
            _pids = new int[_pids.Length * 2];
        }
        long now = Environment.TickCount64;
        if (_othersRead == 0 || now - _othersRead >= othersEvery)
        {
            _othersRead = now;
            ReadOthers();
        }

        byte* usage = stackalloc byte[256];
        Begin();
        foreach (int pid in _pids.AsSpan(0, Math.Max(0, count)))
        {
            if (pid == 0) continue;
            bool mine = Native.proc_pid_rusage(pid, 2, usage) == 0;
            if (!_others.TryGetValue(pid, out var other) && !mine) continue;
            var process = Next(pid, mine ? *(long*)(usage + 80) : 0, out bool isNew);
            if (isNew) process.Name = Path.GetFileName(process.Path) ?? "";
            if (mine)
            {
                process.Count((long)((*(ulong*)(usage + 16) + *(ulong*)(usage + 24)) * _hundredNanoseconds), *(long*)(usage + 144), *(long*)(usage + 152), seconds, isNew);
                process.PrivateBytes = *(ulong*)(usage + 72); // the "memory" of Activity Monitor
            }
            else
            {
                (process.Cpu, process.PrivateBytes) = (other.Cpu, other.Memory);
                if (process.Path is null) process.Name = other.Name;
            }
            if (process.Name == "") process.Name = other.Name ?? pid.ToString(CultureInfo.InvariantCulture);
        }
        End();
    }

    private partial (string Key, string Name)? Belongs(Proc process)
    {
        string? path = process.Path;
        // The pages of Safari, and of the other apps that show some, are processes of macOS.
        if (path is not null && path.Contains("/WebKit.framework/", StringComparison.Ordinal)) path = ReadPath(Native.responsibility_get_pid_responsible_for_pid(process.Pid));
        int end = path?.IndexOf(".app/", StringComparison.Ordinal) ?? -1;
        // An app that was updated while it runs is no longer where its other processes are.
        if (end < 0 && process.Name != "" && _processes.Find(p => p.Path?.Contains($"/{process.Name}.app/", StringComparison.Ordinal) == true) is { } part)
            end = (path = part.Path!).IndexOf(".app/", StringComparison.Ordinal);
        if (end >= 0) return (path![..end], Path.GetFileName(path[..end]));
        // The services of macOS work together. Servers and tools of the user are told apart.
        return process.Path is { } service && (service.StartsWith("/System/", StringComparison.Ordinal) || service.StartsWith("/usr/libexec/", StringComparison.Ordinal)) ? (service, process.Name) : null;
    }

    private void ReadOthers()
    {
        double seconds = _othersClock.Lap();
        var next = new Dictionary<int, (double, double, double, string)>();
        // "  123  45678  12:34.56 launchd"
        foreach (var row in Tool.Run("/bin/ps", "-Axo", "pid=,rss=,time=,ucomm=").AsSpan().EnumerateLines())
        {
            var line = row;
            if (!int.TryParse(Word(ref line), out int pid) || !double.TryParse(Word(ref line), CultureInfo.InvariantCulture, out double memory)) continue;
            double time = 0;
            var spent = Word(ref line);
            foreach (var part in spent.SplitAny(':', '-'))
                time = time * 60 + (double.TryParse(spent[part], CultureInfo.InvariantCulture, out double v) ? v : 0);
            var name = line.Trim();
            if (name.IsEmpty) continue;
            bool known = _others.TryGetValue(pid, out var before);
            double load = seconds > 0 && known ? Math.Max(0, time - before.Seconds) / (seconds * Environment.ProcessorCount) * 100 : 0;
            next[pid] = (load, memory * 1024, time, known && name.SequenceEqual(before.Name) ? before.Name : name.ToString());
        }
        _others = next;
    }

    private static ReadOnlySpan<char> Word(ref ReadOnlySpan<char> line)
    {
        line = line.TrimStart(' ');
        int end = line.IndexOf(' ');
        if (end < 0) end = line.Length;
        var word = line[..end];
        line = line[end..];
        return word;
    }

    internal static string? ReadPath(int pid)
    {
        byte* text = stackalloc byte[4096];
        int length = Native.proc_pidpath(pid, text, 4096);
        return length > 0 ? Encoding.UTF8.GetString(text, length) : null;
    }
}
