using System.Globalization;

namespace TaskbarStats.UI;

/// <summary>Number formats, in French.</summary>
public static class Format
{
    static readonly NumberFormatInfo Fr = new() { NumberDecimalSeparator = "," };

    public static string Percent(double v) => Math.Round(v).ToString("0", Fr) + "%";

    public static string Percent1(double v) => Math.Min(v, 100).ToString("0.0", Fr) + "%";

    public static string Number(double v) => v.ToString("0.00", Fr);

    public static string Rate(double bytesPerSecond)
    {
        double kb = bytesPerSecond / 1e3;
        if (kb < 999.5) return kb.ToString("0", Fr) + " Ko/s";
        double mb = kb / 1e3;
        if (mb < 99.95) return mb.ToString("0.0", Fr) + " Mo/s";
        if (mb < 999.5) return mb.ToString("0", Fr) + " Mo/s";
        return (mb / 1e3).ToString("0.0", Fr) + " Go/s";
    }

    /// <summary>1.5 Go style. Memory counts in 1024, disks and network in 1000.</summary>
    public static string Size(double bytes, double unit = 1000)
    {
        double mb = bytes / (unit * unit);
        if (mb < unit - 0.05) return mb.ToString("0.#", Fr) + " Mo";
        double gb = mb / unit;
        if (gb < unit - 0.005) return gb.ToString("0.##", Fr) + " Go";
        return (gb / unit).ToString("0.##", Fr) + " To";
    }

    public static string ProcessMemory(double bytes)
    {
        double mb = bytes / (1024 * 1024);
        return mb < 1023.5 ? mb.ToString("0", Fr) + " Mo" : (mb / 1024).ToString("0.##", Fr) + " Go";
    }

    public static string DiskSpace(double bytes) =>
        bytes < 999.95e9 ? (bytes / 1e9).ToString("0.0", Fr) + " Go" : (bytes / 1e12).ToString("0.00", Fr) + " To";

    /// <summary>The two largest units: 12 j 4 h, 4 h 31 min, 31 min.</summary>
    public static string Uptime(TimeSpan t) =>
        t.Days > 0 ? $"{t.Days} j {t.Hours} h" : t.Hours > 0 ? $"{t.Hours} h {t.Minutes} min" : $"{t.Minutes} min";
}
