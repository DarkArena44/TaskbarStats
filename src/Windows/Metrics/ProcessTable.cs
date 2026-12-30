using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

internal sealed partial class ProcessTable : IDisposable
{
    private Dictionary<(int, long), (long Cpu, long Read, long Write)> _previous = [];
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
        Keep(list);
        CompressedBytes = compressed;
    }

    private static string? ReadPath(int pid)
    {
        string? path = null;
        nint handle = Native.OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (handle != 0)
        {
            var chars = new char[1024];
            uint size = (uint)chars.Length;
            if (Native.QueryFullProcessImageNameW(handle, 0, chars, ref size)) path = new string(chars, 0, (int)size);
            Native.CloseHandle(handle);
        }
        return path;
    }

    public void Dispose()
    {
        if (_buffer != 0) Marshal.FreeHGlobal(_buffer);
        _buffer = 0;
    }
}
