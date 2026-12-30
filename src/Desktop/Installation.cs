using System.Diagnostics;
using TaskbarStats.Mac;
using System.Security;

namespace TaskbarStats;

/// <summary>Where the app lives on this computer, and its start with the session.</summary>
static class Installation
{
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>"/Applications/TaskbarStats.app", which an update replaces, or null outside an application.</summary>
    public static readonly string? Target = Environment.ProcessPath is { } exe && exe.IndexOf(".app/Contents/", StringComparison.Ordinal) is > 0 and var end ? exe[..(end + 4)] : null;

    static readonly string AutostartFile = Home + "/Library/LaunchAgents/io.github.darkarena44.taskbarstats.plist";

    /// <summary>On the first start, makes the app start with the session, as the Windows installer does.</summary>
    public static void Prepare()
    {
        try
        {
            string known = Path.Combine(App.DataFolder, "installed");
            // A copy opened from the disk image is only a visit.
            if (Target is null || Target.StartsWith("/Volumes/") || Target.Contains("/AppTranslocation/")) return;
            if (!File.Exists(known))
            {
                Autostart = true;
                File.WriteAllText(known, "");
            }
            else if (Autostart) Autostart = true; // the app may have moved since
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine(e); }
    }

    public static bool Autostart
    {
        get => File.Exists(AutostartFile);
        set
        {
            if (!value) { File.Delete(AutostartFile); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(AutostartFile)!);
            File.WriteAllText(AutostartFile, $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key><string>io.github.darkarena44.taskbarstats</string>
                    <key>ProgramArguments</key><array><string>{SecurityElement.Escape(Environment.ProcessPath)}</string></array>
                    <key>RunAtLoad</key><true/>
                    <key>ProcessType</key><string>Interactive</string>
                </dict>
                </plist>

                """);
        }
    }

    public static void OpenStorageSettings() => Open("x-apple.systempreferences:com.apple.settings.Storage");

    public static void OpenNetworkSettings() => Open("x-apple.systempreferences:com.apple.Network-Settings.extension");

    static void Open(string settings) => Background.Run(() => Tool.Do("/usr/bin/open", settings));
}
