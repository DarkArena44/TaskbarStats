using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TaskbarStats.Metrics;

/// <summary>Names of the parts of this PC, short enough for the top of a panel. Null when Windows does not know.</summary>
internal static class Hardware
{
    public static string? Cpu() =>
        Clean(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string);

    /// <summary>"12th Gen Intel(R) Core(TM) i7-12700K CPU @ 3.60GHz" becomes "Intel Core i7-12700K".</summary>
    public static string? Clean(string? name)
    {
        if (name is null) return null;
        name = Regex.Replace(name.Trim('\0', ' '), @"\((R|TM|C)\)|[®™]", " ", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"^\d+th Gen | @ .*$| (with|w/) Radeon.*$|( \d+-Core)? Processor\b.*$| \d+-Cores\b| CPU\b| #\d+$", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"( (Family|Network|Ethernet))* (Controller|Adapter)\s*$", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\s+", " ").Trim();
        return name.Length > 0 ? name : null;
    }

    /// <summary>For example "32 Go DDR5 6000 MHz", from the table the motherboard gives to Windows.</summary>
    public static string? Ram()
    {
        const uint Smbios = 0x52534D42; // 'RSMB'
        uint size = Native.GetSystemFirmwareTable(Smbios, 0, null, 0);
        if (size == 0) return null;
        var table = new byte[size];
        return Native.GetSystemFirmwareTable(Smbios, 0, table, size) == size ? DescribeRam(table) : null;
    }

    public static string? DescribeRam(byte[] table)
    {
        double megabytes = 0;
        int type = 0, speed = 0;
        // RawSMBIOSData: 8 bytes, then structures (type, length, handle, data) followed by texts and two zeros.
        for (int i = 8; i + 4 <= table.Length;)
        {
            int length = table[i + 1];
            if (length < 4 || i + length > table.Length) break;
            if (table[i] == 17 && length >= 0x15) // Memory Device
            {
                int size = BitConverter.ToUInt16(table, i + 0x0C);
                double module = size switch
                {
                    0 or 0xFFFF => 0,
                    0x7FFF when length >= 0x20 => BitConverter.ToUInt32(table, i + 0x1C) & 0x7FFFFFFF,
                    >= 0x8000 => (size & 0x7FFF) / 1024.0,
                    _ => size,
                };
                if (module > 0)
                {
                    megabytes += module;
                    type = table[i + 0x12];
                    int rated = length >= 0x17 ? BitConverter.ToUInt16(table, i + 0x15) : 0;
                    int configured = length >= 0x22 ? BitConverter.ToUInt16(table, i + 0x20) : 0;
                    speed = configured is > 0 and < 0xFFFF ? configured : rated is < 0xFFFF ? rated : 0;
                }
            }
            i += length;
            while (i + 1 < table.Length && (table[i] != 0 || table[i + 1] != 0)) i++;
            i += 2;
        }
        if (megabytes == 0) return null;
        string kind = type switch
        {
            0x18 => " DDR3", 0x1A => " DDR4", 0x1D => " LPDDR3", 0x1E => " LPDDR4", 0x22 => " DDR5", 0x23 => " LPDDR5", _ => "",
        };
        return $"{Math.Round(megabytes / 1024)} Go{kind}{(kind != "" && speed > 0 ? $" {speed} MHz" : "")}";
    }

    /// <summary>Reads the model out of a STORAGE_DEVICE_DESCRIPTOR.</summary>
    public static string? Disk(byte[] descriptor)
    {
        int start = BitConverter.ToInt32(descriptor, 16); // ProductIdOffset
        if (start <= 0 || start >= descriptor.Length) return null;
        int end = Array.IndexOf(descriptor, (byte)0, start);
        return Clean(Encoding.ASCII.GetString(descriptor, start, (end < 0 ? descriptor.Length : end) - start));
    }
}
