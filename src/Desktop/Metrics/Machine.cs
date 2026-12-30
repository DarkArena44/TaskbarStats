using System.Diagnostics;
using System.Net.NetworkInformation;

namespace TaskbarStats.Metrics;

/// <summary>What macOS and Linux each measure in their own way. Used from one thread at a time, except the network members.</summary>
internal abstract class Machine : IDisposable
{
    public static readonly Machine Current = OperatingSystem.IsMacOS() ? new Mac.MacMachine() : new Linux.LinuxMachine();

    /// <summary>All processes, with their rates since the previous call.</summary>
    public abstract List<Proc> Processes(double seconds);
    public abstract string? PathOf(int pid);

    /// <summary>These leave Top empty: it is the same work on every system.</summary>
    public abstract CpuStats Cpu();
    public abstract RamStats Ram();
    public abstract DiskStats Disk();
    /// <summary>With the load of each process, by identifier.</summary>
    public abstract (GpuStats Stats, Dictionary<int, double> Load) Gpu();

    public abstract string? NetworkModel(NetworkInterface nic);
    public abstract string InterfaceName(NetworkInterface nic);
    public abstract bool IsWifi(NetworkInterface nic);
    public abstract string? Ssid(NetworkInterface nic);
    /// <summary>Bytes moved by each process since the previous call. The first call only prepares the next one.</summary>
    public abstract Dictionary<int, (long Down, long Up)> Traffic();

    public virtual void Dispose() { }

    /// <summary>Runs a tool of the system and returns what it wrote, or "" when it is missing, fails or hangs.</summary>
    public static string Run(string file, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            start.Environment["LC_ALL"] = "C";
            using var process = Process.Start(start)!;
            process.StandardInput.Close();
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            var output = process.StandardOutput.ReadToEndAsync();
            if (output.Wait(15_000) && process.WaitForExit(1_000)) return process.ExitCode == 0 ? output.Result : "";
            process.Kill();
        }
        catch (Exception e) { Trace.WriteLine($"{file}: {e.Message}"); }
        return "";
    }
}

/// <summary>A value that is slow to read, refreshed in the background. "giveUp": when there is none, do not look again.</summary>
internal sealed class Slow<T>(TimeSpan period, Func<T> read, bool giveUp = false) where T : class?
{
    private long _next;
    private int _busy;
    private volatile T? _value;

    public T? Value
    {
        get
        {
            if (Environment.TickCount64 >= _next && Interlocked.Exchange(ref _busy, 1) == 0)
                Task.Run(() =>
                {
                    try { _value = read(); }
                    catch (Exception e) { Trace.WriteLine(e); }
                    _next = giveUp && _value is null ? long.MaxValue : Environment.TickCount64 + (long)period.TotalMilliseconds;
                    _busy = 0;
                });
            return _value;
        }
    }
}
