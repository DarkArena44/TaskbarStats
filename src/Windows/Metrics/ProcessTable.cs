using System.IO;

namespace TaskbarStats.Metrics;

internal sealed unsafe partial class ProcessTable
{
    private nuint _size = 1 << 20;

    public double CompressedBytes { get; private set; }

    public void Update()
    {
        // Given back at once: a megabyte that is used every few seconds should not stay.
        byte* buffer = null;
        try
        {
            int needed, status;
            while (true)
            {
                buffer = (byte*)Native.VirtualAlloc(null, _size, 0x3000 /* COMMIT, RESERVE */, 4 /* READWRITE */);
                if (buffer == null) throw new OutOfMemoryException();
                status = Native.NtQuerySystemInformation(5, buffer, (int)_size, &needed);
                if (status != Native.StatusInfoLengthMismatch) break;
                Native.VirtualFree(buffer, 0, 0x8000 /* RELEASE */);
                _size = Math.Max((nuint)needed + 65536, _size * 2);
            }
            if (status != 0) throw new InvalidOperationException($"NtQuerySystemInformation 0x{status:X8}");
            Read(buffer);
        }
        finally
        {
            if (buffer != null) Native.VirtualFree(buffer, 0, 0x8000);
        }
    }

    private void Read(byte* entry)
    {
        double seconds = _clock.Lap(), compressed = 0;
        Begin();
        while (true)
        {
            int pid = (int)*(long*)(entry + 80);
            if (pid != 0)
            {
                var process = Next(pid, *(long*)(entry + 32), out bool isNew);
                if (isNew)
                {
                    var name = new ReadOnlySpan<char>(*(char**)(entry + 64), *(ushort*)(entry + 56) / 2);
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                    (process.Parent, process.Session) = ((int)*(long*)(entry + 88), *(int*)(entry + 100));
                    process.Name = name is "MemCompression" ? Compression : name.ToString();
                }
                if (process.Name == Compression) compressed = *(long*)(entry + 144); // total working set
                process.PrivateBytes = *(long*)(entry + 8);
                process.Count(*(long*)(entry + 40) + *(long*)(entry + 48), *(long*)(entry + 232), *(long*)(entry + 240), seconds, isNew);
            }
            uint offset = *(uint*)entry;
            if (offset == 0) break;
            entry += offset;
        }
        End();
        CompressedBytes = compressed;
    }

    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
    private readonly Dictionary<string, bool> _consoles = new(StringComparer.OrdinalIgnoreCase);

    private partial (string Key, string Name)? Belongs(Proc process)
    {
        // The services of Windows work together. It does not always say where they are.
        if (process.Path is not { } path) return ("Windows " + process.Name, process.Name);
        bool isWindows = path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase);
        // A part of a program was started by it, and has its name or is in its folder, or in one below. Shops keep their games there, which are programs of their own.
        if (!isWindows && !path.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase) && !path.Contains(@"\Games\", StringComparison.OrdinalIgnoreCase)
            && _processes.Find(p => p.Pid == process.Parent) is { Path: { } above } parent && parent.Created < process.Created && parent.Session == process.Session
            && !above.StartsWith(Windows, StringComparison.OrdinalIgnoreCase)
            && (parent.Name.Equals(process.Name, StringComparison.OrdinalIgnoreCase) && !IsTool(parent)
                || above.LastIndexOf('\\') is > 2 and var folder && path.StartsWith(above[..(folder + 1)], StringComparison.OrdinalIgnoreCase)))
        {
            var whole = SoftwareOf(parent);
            return (whole.Key, whole.Name);
        }
        // The same file twice is the same program, except for servers and tools, which are told apart.
        return IsTool(process) ? null : isWindows ? ("Windows " + process.Name, process.Name) : ($"{process.Session} {path.ToUpperInvariant()}", process.Name);
    }

    private bool IsTool(Proc process)
    {
        if (!_consoles.TryGetValue(process.Path!, out bool console)) _consoles.Add(process.Path!, console = IsConsole(process.Path!));
        return console;
    }

    /// <summary>Servers and tools do their work without a window.</summary>
    internal static bool IsConsole(string path)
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

    internal static string? ReadPath(int pid)
    {
        nint handle = Native.OpenProcess(0x1000, 0, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (handle == 0) return null;
        char* path = stackalloc char[1024];
        uint size = 1024;
        bool ok = Native.QueryFullProcessImageNameW(handle, 0, path, &size) != 0;
        Native.CloseHandle(handle);
        return ok ? new string(path, 0, (int)size) : null;
    }
}
