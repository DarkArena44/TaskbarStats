namespace TaskbarStats;

/// <summary>A program: one line of a "Processus principaux" list. Value2 is only used by lists with two columns.</summary>
public sealed record ProcessStat(int Pid, string Name, string? Path, double Value, double Value2 = 0)
{
    /// <summary>When it started, in a unit of the system: identifiers are used again after a while. 0 when unknown.</summary>
    public long Created { get; init; }
    public (int, long) Id => (Pid, Created);
    /// <summary>The other processes of the same program, which the values count too.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public ProcessStat[] Others { get; init; } = [];
}

/// <summary>Percentages are 0-100. Null means "this PC does not expose the value".</summary>
public sealed record CpuStats
{
    /// <summary>For the top of the panel, null when unknown.</summary>
    public string? Name { get; init; }
    public double Total { get; init; }
    public double System { get; init; }
    public double User { get; init; }
    public TimeSpan Uptime { get; init; }
    /// <summary>One entry per logical processor, efficiency cores first.</summary>
    public CoreLoad[] Cores { get; init; } = [];
    /// <summary>0 when unknown.</summary>
    public double FrequencyMHz { get; init; }
    /// <summary>Null on CPUs with a single kind of core.</summary>
    public CoreGroup? Efficiency { get; init; }
    public CoreGroup? Performance { get; init; }
    /// <summary>Value = % of ONE core (can exceed 100), highest first, at most 8.</summary>
    public ProcessStat[] Top { get; init; } = [];
}

public readonly record struct CoreLoad(double Load, bool IsEfficiency);

public sealed record CoreGroup(double Load, double FrequencyMHz);

public enum MemoryPressure { Normal, Warning, Critical }

/// <summary>All sizes in bytes. App + Wired + Compressed = Used; Used + Free = physical total.</summary>
public sealed record RamStats
{
    public string? Name { get; init; }
    public double Used { get; init; }
    public double App { get; init; }
    public double Wired { get; init; }
    public double Compressed { get; init; }
    public double Free { get; init; }
    public double Swap { get; init; }
    public double PressurePercent { get; init; }
    public MemoryPressure Pressure { get; init; }
    /// <summary>Value = private working set in bytes, highest first, at most 8.</summary>
    public ProcessStat[] Top { get; init; } = [];
    public double UsedPercent => Used + Free > 0 ? 100 * Used / (Used + Free) : 0;
}

/// <summary>System drive. Sizes in bytes, rates in bytes per second.</summary>
public sealed record DiskStats
{
    public string? Name { get; init; }
    public double Free { get; init; }
    public double Used { get; init; }
    public double ReadRate { get; init; }
    public double WriteRate { get; init; }
    /// <summary>Lifetime totals, temperature and health come from the drive itself (NVMe); null on most SATA drives.</summary>
    public double? TotalRead { get; init; }
    public double? TotalWritten { get; init; }
    public double? TemperatureC { get; init; }
    public double? HealthPercent { get; init; }
    /// <summary>Value = read rate, Value2 = write rate, highest sum first, at most 5, idle processes left out.</summary>
    public ProcessStat[] Top { get; init; } = [];
    public double UsedPercent => Used + Free > 0 ? 100 * Used / (Used + Free) : 0;
}

public sealed record NetStats
{
    public string? Name { get; init; }
    public double UploadRate { get; init; }
    public double DownloadRate { get; init; }
    public bool Online { get; init; }
    public double? LatencyMs { get; init; }
    public double? JitterMs { get; init; }
    /// <summary>Result of each ping, oldest first, at most 90.</summary>
    public bool[] Connectivity { get; init; } = [];
    /// <summary>Bytes since the app started or since ResetNetworkTotals().</summary>
    public double TotalUpload { get; init; }
    public double TotalDownload { get; init; }
    /// <summary>Wi-Fi SSID or Ethernet profile name. Null when Windows refuses to give the SSID (location permission).</summary>
    public string? NetworkName { get; init; }
    /// <summary>For example "Wi-Fi" or "Ethernet 2".</summary>
    public string InterfaceName { get; init; } = "–";
    public bool InterfaceUp { get; init; }
    /// <summary>Lower case, colon separated.</summary>
    public string MacAddress { get; init; } = "–";
    public string LocalIp { get; init; } = "–";
    public string? PublicIp { get; init; }
    /// <summary>ISO 3166 alpha-2, upper case.</summary>
    public string? CountryCode { get; init; }
    /// <summary>False when the app is not elevated: per-process rates are then unknown and Top is empty.</summary>
    public bool ProcessRatesAvailable { get; init; }
    /// <summary>Value = download rate, Value2 = upload rate over the last ten seconds, highest sum first, at most 8.</summary>
    public ProcessStat[] Top { get; init; } = [];
}

public sealed record GpuStats
{
    public string? Name { get; init; }
    public double Load { get; init; }
    public double? VideoDecodeLoad { get; init; }
    /// <summary>Bytes of GPU memory in use (dedicated + shared).</summary>
    public double MemoryUsed { get; init; }
    public double MemoryPercent { get; init; }
    /// <summary>Refresh rate of the main screen.</summary>
    public double RefreshRate { get; init; }
    /// <summary>Value = GPU %, highest first, at most 8.</summary>
    public ProcessStat[] Top { get; init; } = [];
}

public sealed record Snapshot(CpuStats Cpu, RamStats Ram, DiskStats Disk, NetStats Net, GpuStats Gpu);
