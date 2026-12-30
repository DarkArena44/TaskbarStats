using System.Diagnostics;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace TaskbarStats.Metrics;

internal sealed class DiskCollector : IDisposable
{
    private const uint DiskPerformance = 0x70020;
    private const uint GetDeviceNumber = 0x2D1080;
    private const uint QueryProperty = 0x2D1400;

    private sealed record Smart(double? Temperature, double? Health, double? Read, double? Written);

    private readonly string _root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
    private readonly Pdh _pdh;
    private readonly SafeFileHandle _volume;
    private readonly string? _name;
    private readonly Clock _clock = new();
    private readonly Timer _timer;
    private (long Read, long Written)? _previous;
    private volatile Smart? _smart;

    public DiskCollector(Pdh pdh)
    {
        _pdh = pdh;
        _volume = Open(@"\\.\" + _root.TrimEnd('\\'));
        var model = new byte[1024];
        if (Control(_volume, QueryProperty, new byte[12], model)) _name = Hardware.Disk(model); // StorageDeviceProperty = 0
        _timer = new Timer(_ => ReadSmart(), null, TimeSpan.Zero, TimeSpan.FromSeconds(30));
    }

    // Access 0 is enough for these queries and needs no admin rights.
    private static SafeFileHandle Open(string path) => Native.CreateFileW(path, 0, 3, 0, 3, 0, 0);

    private static bool Control(SafeFileHandle device, uint code, byte[]? input, byte[] output) =>
        !device.IsInvalid && Native.DeviceIoControl(device, code, input, input?.Length ?? 0, output, output.Length, out _, 0);

    public DiskStats Sample(ProcessTable processes)
    {
        var drive = new DriveInfo(_root);
        double free = drive.TotalFreeSpace;

        double readRate = 0, writeRate = 0;
        var buffer = new byte[256];
        (long Read, long Written)? counters = null;
        if (Control(_volume, DiskPerformance, null, buffer))
            counters = (BitConverter.ToInt64(buffer, 0), BitConverter.ToInt64(buffer, 8));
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
            readRate = _pdh.Read(volume + "Read Bytes/sec").Select(x => x.Value).FirstOrDefault();
            writeRate = _pdh.Read(volume + "Write Bytes/sec").Select(x => x.Value).FirstOrDefault();
        }

        var smart = _smart;
        return new DiskStats
        {
            Name = _name,
            Free = free,
            Used = drive.TotalSize - free,
            ReadRate = readRate,
            WriteRate = writeRate,
            TotalRead = smart?.Read,
            TotalWritten = smart?.Written,
            TemperatureC = smart?.Temperature,
            HealthPercent = smart?.Health,
            Top = processes.Top(5, p => p.ReadRate, p => p.WriteRate, skipIdle: true),
        };
    }

    private void ReadSmart()
    {
        try
        {
            var number = new byte[12];
            if (!Control(_volume, GetDeviceNumber, null, number)) return;
            using var disk = Open($@"\\.\PhysicalDrive{BitConverter.ToInt32(number, 4)}");
            _smart = ReadNvme(disk)
                ?? (_smart?.Read is not null ? _smart : new Smart(ReadTemperature(disk), null, null, null));
        }
        catch (Exception e) { Trace.WriteLine($"SMART: {e.Message}"); }
    }

    private static Smart? ReadNvme(SafeFileHandle disk)
    {
        // STORAGE_PROPERTY_QUERY header (8), STORAGE_PROTOCOL_SPECIFIC_DATA (40), log page (512).
        var buffer = new byte[8 + 40 + 512];
        void Set(int offset, int value) => BitConverter.GetBytes(value).CopyTo(buffer, offset);
        Set(0, 50);   // StorageDeviceProtocolSpecificProperty
        Set(8, 3);    // ProtocolTypeNvme
        Set(12, 2);   // NVMeDataTypeLogPage
        Set(16, 2);   // health information log
        Set(24, 40);  // ProtocolDataOffset
        Set(28, 512); // ProtocolDataLength
        if (!Control(disk, QueryProperty, buffer, buffer)) return null;
        int data = 8 + BitConverter.ToInt32(buffer, 24);
        if (data < 48 || data + 512 > buffer.Length) return null;

        int kelvin = BitConverter.ToUInt16(buffer, data + 1);
        double Bytes(int offset) =>
            (BitConverter.ToUInt64(buffer, data + offset) + BitConverter.ToUInt64(buffer, data + offset + 8) * 18446744073709551616.0) * 512000;
        return new Smart(kelvin > 0 ? kelvin - 273 : null, Math.Max(0, 100 - buffer[data + 5]), Bytes(32), Bytes(48));
    }

    private static double? ReadTemperature(SafeFileHandle disk)
    {
        var query = new byte[12];
        BitConverter.GetBytes(52).CopyTo(query, 0); // StorageDeviceTemperatureProperty
        var result = new byte[512];
        // STORAGE_TEMPERATURE_DATA_DESCRIPTOR: InfoCount 12, first entry 24 (Index, Temperature).
        if (!Control(disk, QueryProperty, query, result) || BitConverter.ToUInt16(result, 12) == 0) return null;
        short celsius = BitConverter.ToInt16(result, 26);
        return celsius is > 0 and < 200 ? celsius : null;
    }

    public void Dispose()
    {
        using var done = new ManualResetEvent(false);
        if (_timer.Dispose(done)) done.WaitOne(2000);
        _volume.Dispose();
    }
}
