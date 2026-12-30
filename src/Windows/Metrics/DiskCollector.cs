using System.Diagnostics;

namespace TaskbarStats.Metrics;

internal sealed unsafe class DiskCollector : IDisposable
{
    private const uint DiskPerformance = 0x70020;
    private const uint GetDeviceNumber = 0x2D1080;
    private const uint QueryProperty = 0x2D1400;
    private const nint Invalid = -1;

    private sealed record Smart(double? Temperature, double? Health, double? Read, double? Written);

    private readonly string _root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
    private readonly Pdh _pdh;
    private Pdh.Counter? _reads, _writes;
    private readonly nint _volume;
    private readonly string? _name;
    private readonly Clock _clock = new();
    private (long Read, long Written)? _previous;
    private volatile Smart? _smart;
    private Thread? _reading;
    private long _nextSmart;
    private ProcessStat[] _top = [];

    public DiskCollector(Pdh pdh)
    {
        _pdh = pdh;
        _volume = Open(@"\\.\" + _root.TrimEnd('\\'));
        var model = new byte[1024];
        fixed (byte* m = model)
        {
            var query = stackalloc byte[12]; // StorageDeviceProperty = 0
            if (Control(_volume, QueryProperty, query, 12, m, model.Length)) _name = Hardware.Disk(model);
        }
    }

    // Access 0 is enough for these queries and needs no admin rights.
    private static nint Open(string path) => Native.CreateFileW(path, 0, 3, 0, 3, 0, 0);

    private static bool Control(nint device, uint code, void* input, int inputSize, void* output, int size)
    {
        int returned;
        return device != Invalid && Native.DeviceIoControl(device, code, input, inputSize, output, size, &returned, 0) != 0;
    }

    public DiskStats Sample(ProcessTable processes, bool details)
    {
        ulong available, size, free;
        if (Native.GetDiskFreeSpaceExW(_root, &available, &size, &free) == 0) throw new IOException("GetDiskFreeSpaceEx failed");

        double readRate = 0, writeRate = 0;
        var buffer = stackalloc long[32];
        (long Read, long Written)? counters = null;
        if (Control(_volume, DiskPerformance, null, 0, buffer, 256)) counters = (buffer[0], buffer[1]);
        double seconds = _clock.Lap();
        if (counters is { } now && _previous is { } before && seconds > 0)
        {
            readRate = Math.Max(0, now.Read - before.Read) / seconds;
            writeRate = Math.Max(0, now.Written - before.Written) / seconds;
        }
        _previous = counters;
        if (counters is null)
        {
            string volume = $@"\LogicalDisk({_root.TrimEnd('\\')})\Disk ";
            readRate = (_reads ??= _pdh.Add(volume + "Read Bytes/sec")).First() ?? 0;
            writeRate = (_writes ??= _pdh.Add(volume + "Write Bytes/sec")).First() ?? 0;
        }

        if (Environment.TickCount64 >= _nextSmart && _reading is not { IsAlive: true })
        {
            _nextSmart = Environment.TickCount64 + 30_000;
            _reading = Background.Run(ReadSmart); // a drive can take its time
        }
        if (details) Tops(processes);

        var smart = _smart;
        return new DiskStats
        {
            Name = _name,
            Free = free,
            Used = size - (double)free,
            ReadRate = readRate,
            WriteRate = writeRate,
            TotalRead = smart?.Read,
            TotalWritten = smart?.Written,
            TemperatureC = smart?.Temperature,
            HealthPercent = smart?.Health,
            Top = _top,
        };
    }

    public ProcessStat[] Tops(ProcessTable processes) => _top = processes.Top(5, p => p.ReadRate, p => p.WriteRate, skipIdle: true);

    private void ReadSmart()
    {
        var number = stackalloc int[3];
        if (!Control(_volume, GetDeviceNumber, null, 0, number, 12)) return;
        nint disk = Open($@"\\.\PhysicalDrive{number[1]}");
        if (disk == Invalid) return;
        try
        {
            _smart = ReadNvme(disk)
                ?? (_smart?.Read is not null ? _smart : new Smart(ReadTemperature(disk), null, null, null));
        }
        finally { Native.CloseHandle(disk); }
    }

    private static Smart? ReadNvme(nint disk)
    {
        // STORAGE_PROPERTY_QUERY header (8), STORAGE_PROTOCOL_SPECIFIC_DATA (40), log page (512).
        const int size = 8 + 40 + 512;
        var buffer = stackalloc byte[size];
        new Span<byte>(buffer, size).Clear();
        *(int*)buffer = 50;          // StorageDeviceProtocolSpecificProperty
        *(int*)(buffer + 8) = 3;     // ProtocolTypeNvme
        *(int*)(buffer + 12) = 2;    // NVMeDataTypeLogPage
        *(int*)(buffer + 16) = 2;    // health information log
        *(int*)(buffer + 24) = 40;   // ProtocolDataOffset
        *(int*)(buffer + 28) = 512;  // ProtocolDataLength
        if (!Control(disk, QueryProperty, buffer, size, buffer, size)) return null;
        int offset = 8 + *(int*)(buffer + 24);
        if (offset < 48 || offset + 512 > size) return null;

        byte* data = buffer + offset;
        int kelvin = *(ushort*)(data + 1);
        static double Bytes(byte* p) => (*(ulong*)p + *(ulong*)(p + 8) * 18446744073709551616.0) * 512000;
        return new Smart(kelvin > 0 ? kelvin - 273 : null, Math.Max(0, 100 - data[5]), Bytes(data + 32), Bytes(data + 48));
    }

    private static double? ReadTemperature(nint disk)
    {
        var query = stackalloc int[3] { 52, 0, 0 }; // StorageDeviceTemperatureProperty
        var result = stackalloc byte[512];
        // STORAGE_TEMPERATURE_DATA_DESCRIPTOR: InfoCount 12, first entry 24 (Index, Temperature).
        if (!Control(disk, QueryProperty, query, 12, result, 512) || *(ushort*)(result + 12) == 0) return null;
        short celsius = *(short*)(result + 26);
        return celsius is > 0 and < 200 ? celsius : null;
    }

    public void Dispose()
    {
        _reading?.Join(2000);
        if (_volume != Invalid) Native.CloseHandle(_volume);
    }
}
