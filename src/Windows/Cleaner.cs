using System.IO;
using System.Runtime.InteropServices;
using TaskbarStats.Metrics;

namespace TaskbarStats;

public sealed unsafe partial class Cleaner
{
    static readonly HashSet<int> Shown = [];

    internal static partial List<Running> Look()
    {
        var table = new ProcessTable();
        table.Update();
        Thread.Sleep(1000);
        table.Update();
        Shown.Clear();
        Native.EnumWindows(&Found, 0);
        int session = table.All.First(p => p.Pid == Environment.ProcessId).Session;
        long recent = DateTime.UtcNow.AddMinutes(-1).ToFileTimeUtc();
        // Explorer starts programs, it does not use them.
        var launchers = table.All.Where(p => p.Name.Equals("explorer", StringComparison.OrdinalIgnoreCase)).Select(p => p.Pid).ToHashSet();
        return [.. table.All.Select(p =>
        {
            string? home = Home(p.Path);
            var program = new ProcessStat(p.Pid, p.Name, p.Path, 0) { Created = p.Created };
            // Those of another session are services.
            bool inUse = home is null || p.Session != session || Shown.Contains(p.Pid) || p.Created > recent || Works(p) || IsConsole(p.Path!) || !Tasks.CanEnd(program);
            return new Running(p.Pid, launchers.Contains(p.Parent) ? 0 : p.Parent, p.Created, home, inUse) { Program = program };
        })];
    }

    static readonly string[] Roots = [.. new[]
    {
        Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
    }.Select(Environment.GetFolderPath).Where(root => root != "")];

    /// <summary>The name of its folder, among those where programs are installed. Null elsewhere, as in the folder of Windows.</summary>
    static string? Home(string? path)
    {
        if (path is null || Roots.FirstOrDefault(root => path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) is not { } root) return null;
        var parts = path[(root.Length + 1)..].ToUpperInvariant().Split('\\');
        int at = parts[0] == "PROGRAMS" ? 1 : 0;
        // Windows itself looks after the programs of its store. Installers run from Temp.
        return parts.Length < at + 2 || parts.Contains("WINDOWSAPPS") || parts[0] is "TEMP" or "PACKAGES" ? null : parts[at];
    }

    /// <summary>Servers and tools do their work without a window.</summary>
    static bool IsConsole(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0);
            var head = new byte[4096];
            int length = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false), at = BitConverter.ToInt32(head, 60) + 92;
            return at < 0 || at + 2 > length || BitConverter.ToUInt16(head, at) != 2; // IMAGE_SUBSYSTEM_WINDOWS_GUI
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Hidden windows count too: a program needs one for its icon near the clock.</summary>
    [UnmanagedCallersOnly]
    static int Found(nint window, nint data)
    {
        char* name = stackalloc char[64];
        int length = Native.GetClassNameW(window, name, 64), pid;
        // Windows adds these by itself.
        if (new ReadOnlySpan<char>(name, length) is "IME" or "MSCTFIME UI" or "GDI+ Hook Window Class") return 1;
        Native.GetWindowThreadProcessId(window, &pid);
        Shown.Add(pid);
        return 1;
    }

    private static partial double Used()
    {
        var memory = new Native.MemoryStatusEx { Length = (uint)sizeof(Native.MemoryStatusEx) };
        return Native.GlobalMemoryStatusEx(&memory) != 0 ? memory.TotalPhys - memory.AvailPhys : 0;
    }

    private static partial void Squeeze()
    {
        var table = new ProcessTable();
        table.Update();
        Thread.Sleep(500);
        table.Update();
        foreach (var p in table.All)
        {
            // One that works would take its memory back at once, and slow down meanwhile.
            if (p.Cpu > 5) continue;
            nint handle = Native.OpenProcess(0x1100, 0, p.Pid); // PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION
            if (handle == 0) continue;
            _ = Native.K32EmptyWorkingSet(handle);
            Native.CloseHandle(handle);
        }
        // The cache of files, which Windows already counts as free. Only an administrator may empty it.
        byte before;
        int command = 4; // MemoryPurgeStandbyList
        if (Native.IsUserAnAdmin() != 0 && Native.RtlAdjustPrivilege(13 /* SeProfileSingleProcessPrivilege */, 1, 0, &before) == 0)
            _ = Native.NtSetSystemInformation(80 /* SystemMemoryListInformation */, &command, sizeof(int));
        Thread.Sleep(1500); // Windows compresses what was taken back
    }
}
