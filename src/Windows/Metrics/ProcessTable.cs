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
