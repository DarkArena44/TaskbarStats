namespace TaskbarStats.Linux;

/// <summary>Icons of programs, found as the menus of the desktop do: by the .desktop file that starts the program.</summary>
internal static class AppIcon
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string[] Shares =
        [Home + "/.local/share", Home + "/.local/share/flatpak/exports/share", "/usr/local/share", "/usr/share", "/var/lib/flatpak/exports/share", "/var/lib/snapd/desktop"];
    private static readonly Lazy<Dictionary<string, string>> Names = new(ReadMenus);

    private static Dictionary<string, string> ReadMenus()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in Shares.Select(s => s + "/applications").Where(Directory.Exists))
            foreach (string file in Directory.EnumerateFiles(folder, "*.desktop"))
            {
                var lines = File.ReadLines(file).ToList();
                string? Get(string key) => lines.Find(l => l.StartsWith(key))?[key.Length..].Trim();
                if (Get("Icon=") is not { Length: > 0 } icon) continue;
                foreach (string? name in (string?[])[Path.GetFileNameWithoutExtension(file), Get("StartupWMClass="), Program(Get("Exec="))])
                    if (!string.IsNullOrEmpty(name)) names.TryAdd(name, icon);
            }
        return names;
    }

    /// <summary>"env X=1 /usr/bin/firefox %u" is "firefox".</summary>
    private static string? Program(string? exec) =>
        exec?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('"')).FirstOrDefault(w => w != "env" && !w.Contains('=')) is { } word ? Path.GetFileName(word) : null;

    public static Stream? Read(string path)
    {
        string name = Path.GetFileName(path);
        if (!Names.Value.TryGetValue(name, out string? icon) && !Names.Value.TryGetValue(Path.GetFileName(Path.GetDirectoryName(path)) ?? "", out icon)) return null;
        if (icon.StartsWith('/')) return icon.EndsWith(".png") && File.Exists(icon) ? File.OpenRead(icon) : null;
        foreach (string share in Shares)
        {
            foreach (string size in (string[])["48x48", "64x64", "128x128", "256x256", "512x512", "32x32"])
                if (share + $"/icons/hicolor/{size}/apps/{icon}.png" is var file && File.Exists(file)) return File.OpenRead(file);
            if (share + $"/pixmaps/{icon}.png" is var old && File.Exists(old)) return File.OpenRead(old);
        }
        return null;
    }
}
