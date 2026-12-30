using System.Text.RegularExpressions;

namespace TaskbarStats.Metrics;

/// <summary>Names of the parts of this computer, short enough for the top of a panel. Null when the system does not know.</summary>
internal static partial class Hardware
{
    [GeneratedRegex(@"\((R|TM|C)\)|[®™]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Marks();
    [GeneratedRegex(@"^\d+th Gen | @ .*$| (with|w/) Radeon.*$|( \d+-Core)? Processor\b.*$| \d+-Cores\b| CPU\b| #\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Details();
    [GeneratedRegex(@"( (Family|Network|Ethernet))* (Controller|Adapter)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Kind();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    /// <summary>"12th Gen Intel(R) Core(TM) i7-12700K CPU @ 3.60GHz" becomes "Intel Core i7-12700K".</summary>
    public static string? Clean(string? name)
    {
        if (name is null) return null;
        name = Marks().Replace(name.Trim('\0', ' '), " ");
        name = Details().Replace(name, "");
        name = Kind().Replace(name, "");
        name = Spaces().Replace(name, " ").Trim();
        return name.Length > 0 ? name : null;
    }
}
