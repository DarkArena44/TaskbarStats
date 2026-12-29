using System.Globalization;

namespace TaskbarStats.UI;

/// <summary>Same number formats as the macOS app in French.</summary>
public static class Format
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Percent(double v) => Math.Round(v).ToString("0", Inv) + "%";

    public static string Percent1(double v) => v.ToString("0.0", Inv) + "%";

    public static string Rate(double bytesPerSecond)
    {
        double kb = bytesPerSecond / 1e3;
        if (kb < 999.5) return kb.ToString("0", Inv) + " KB/s";
        double mb = kb / 1e3;
        if (mb < 99.95) return mb.ToString("0.0", Inv) + " MB/s";
        if (mb < 999.5) return mb.ToString("0", Inv) + " MB/s";
        return (mb / 1e3).ToString("0.0", Inv) + " GB/s";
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
        bytes < 999.95e9 ? (bytes / 1e9).ToString("0.0", Inv) + " GB" : (bytes / 1e12).ToString("0.00", Inv) + " TB";

    /// <summary>The two largest non-zero units, as macOS does.</summary>
    public static string Uptime(TimeSpan t)
    {
        static string Unit(int n, string name) => $"{n} {name}{(n > 1 ? "s" : "")}";
        var parts = new List<string>();
        if (t.Days > 0) parts.Add(Unit(t.Days, "jour"));
        if (t.Hours > 0) parts.Add(Unit(t.Hours, "heure"));
        if (t.Minutes > 0) parts.Add(Unit(t.Minutes, "minute"));
        return parts.Count == 0 ? "0 minute" : string.Join(" et ", parts.Take(2));
    }
}
