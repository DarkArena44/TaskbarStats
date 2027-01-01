using System.Diagnostics;
using System.Runtime.InteropServices;
using TaskbarStats.Mac;
using TaskbarStats.Metrics;

namespace TaskbarStats;

public sealed unsafe partial class Cleaner
{
    internal static partial List<Running> Look()
    {
        var table = new ProcessTable();
        table.Update(int.MaxValue);
        Thread.Sleep(1000);
        table.Update(int.MaxValue);
        long recent = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
        byte* info = stackalloc byte[136];
        var all = new List<Running>();
        foreach (var p in table.All)
        {
            bool known = Native.proc_pidinfo(p.Pid, 3 /* PROC_PIDTBSDINFO */, 0, info, 136) == 136;
            int parent = known ? *(int*)(info + 16) : 0;
            string? home = Home(p.Path);
            var program = new ProcessStat(p.Pid, p.Name, p.Path, 0) { Created = p.Created };
            bool inUse = home is null || !known || *(long*)(info + 120) > recent || Works(p) || !IsPart(p.Path!) || Cocoa.IsApp(p.Pid, p.Path!) || !Tasks.CanEnd(program);
            // launchd starts programs, it does not use them.
            all.Add(new Running(p.Pid, parent == 1 ? 0 : parent, p.Created, home, inUse) { Program = program });
        }
        return all;
    }

    static readonly string[] Roots = ["/Applications/", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "/Applications/"];

    /// <summary>The app that holds it, when the user installed that app.</summary>
    static string? Home(string? path)
    {
        if (path is null || !Roots.Any(path.StartsWith)) return null;
        int end = path.IndexOf(".app/", StringComparison.Ordinal);
        return end < 0 ? null : path[..(end + 4)];
    }

    /// <summary>Not a server or a tool that the app contains, nor an extension (a widget, a VPN…), which macOS ends by itself.</summary>
    static bool IsPart(string path) => Path.GetDirectoryName(path) is { } folder && (folder.EndsWith(".app/Contents/MacOS", StringComparison.Ordinal) || folder.EndsWith("/Helpers", StringComparison.Ordinal));

    private static partial double Used() => Machine.Memory().Used;

    /// <summary>
    /// Only macOS can take memory from other programs. It empties its cache of files and compresses what is idle when a program
    /// needs a lot: this one does, until macOS says that memory gets short or has to use the disk, and gives everything back.
    /// </summary>
    private static partial void Squeeze()
    {
        const int size = 32 << 20;
        var held = new List<nint>();
        var watch = Stopwatch.StartNew();
        double swap = Swap(), most = Native.SysctlNumber("hw.memsize") * 0.6;
        ulong x = 88172645463325252;
        try
        {
            while ((double)held.Count * size < most && watch.ElapsedMilliseconds < 4000 && Native.SysctlNumber("kern.memorystatus_vm_pressure_level") < 2 && Swap() < swap + (48 << 20))
            {
                nint block = Native.mmap(0, size, 3 /* read, write */, 0x1002 /* anonymous, private */, -1, 0);
                if (block == -1) break;
                held.Add(block);
                // Random, or macOS would compress this rather than what is idle.
                for (ulong* p = (ulong*)block, end = p + size / sizeof(ulong); p < end; p++)
                {
                    x ^= x << 13;
                    x ^= x >> 7;
                    x ^= x << 17;
                    *p = x;
                }
            }
        }
        finally
        {
            foreach (nint block in held) _ = Native.munmap(block, size);
        }
        Thread.Sleep(3500); // macOS sorts it out

        static double Swap() => Native.Sysctl("vm.swapusage") is { Length: >= 24 } swap ? BitConverter.ToUInt64(swap, 16) : 0;
    }
}
