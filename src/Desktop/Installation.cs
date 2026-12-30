using System.ComponentModel;
using System.Diagnostics;
using System.Security;

namespace TaskbarStats;

/// <summary>Where the app lives on this computer, and its start with the session.</summary>
static class Installation
{
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly bool Mac = OperatingSystem.IsMacOS();

    static readonly string Share = Path.GetDirectoryName(App.DataFolder)!;

    // ---- Linux: the downloaded file copies itself into the folder of the app ----

    static readonly string? Image = Environment.GetEnvironmentVariable("APPIMAGE");
    static readonly string Installed = Path.Combine(App.DataFolder, "TaskbarStats.AppImage"),
        MenuEntry = Share + "/applications/taskbarstats.desktop", MenuIcon = Share + "/icons/hicolor/256x256/apps/taskbarstats.png";

    // ---- macOS ----

    /// <summary>"/Applications/TaskbarStats.app", or null outside an application.</summary>
    static readonly string? Bundle = Mac && Environment.ProcessPath is { } exe && exe.IndexOf(".app/Contents/", StringComparison.Ordinal) is > 0 and var end ? exe[..(end + 4)] : null;

    /// <summary>What an update replaces; null when this copy cannot be replaced.</summary>
    public static string? Target => Mac ? Bundle : Image is null ? null : Installed;

    static readonly string AutostartFile = Mac ? Home + "/Library/LaunchAgents/io.github.darkarena44.taskbarstats.plist" : (Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } config ? config : Home + "/.config") + "/autostart/taskbarstats.desktop";

    /// <summary>On the first start, installs the app and starts it with the session, as the Windows installer does.</summary>
    public static void Prepare()
    {
        try
        {
            if (Image is not null && Path.GetFullPath(Image) != Installed) Replace(Image, move: false);
            if (Image is not null) WriteMenuEntry();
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
            File.WriteAllText(AutostartFile, Mac ? $"""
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

                """ : Entry(Target ?? Environment.ProcessPath!));
        }
    }

    static string Entry(string program) => $"""
        [Desktop Entry]
        Type=Application
        Name=TaskbarStats
        Comment=Processeur, mémoire, disque, réseau et carte graphique
        Exec="{program}"
        Icon=taskbarstats
        Categories=System;Monitor;

        """;

    static void WriteMenuEntry()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MenuEntry)!);
        File.WriteAllText(MenuEntry, Entry(Installed));
        Directory.CreateDirectory(Path.GetDirectoryName(MenuIcon)!);
        string icon = Path.Combine(AppContext.BaseDirectory, "taskbarstats.png");
        if (File.Exists(icon)) File.Copy(icon, MenuIcon, overwrite: true);
    }

    /// <summary>Puts a new version in place. The running one keeps its files until it ends.</summary>
    public static void Replace(string file, bool move)
    {
        string next = Installed + ".new";
        if (move) File.Move(file, next, overwrite: true);
        else File.Copy(file, next, overwrite: true);
        File.SetUnixFileMode(next, (UnixFileMode)0b111_101_101);
        File.Move(next, Installed, overwrite: true);
    }

    public static void Remove()
    {
        foreach (string file in (string[])[AutostartFile, MenuEntry, MenuIcon])
            if (File.Exists(file)) File.Delete(file);
        Directory.Delete(App.DataFolder, recursive: true);
    }

    // ---- settings of the system ----

    public static void OpenStorageSettings() => Open(["open", "x-apple.systempreferences:com.apple.settings.Storage"],
        ["gnome-disks"], ["partitionmanager"], ["baobab"], ["filelight"]);

    public static void OpenNetworkSettings() => Open(["open", "x-apple.systempreferences:com.apple.Network-Settings.extension"],
        ["gnome-control-center", "network"], ["systemsettings", "kcm_networkmanagement"], ["cinnamon-settings", "network"], ["nm-connection-editor"]);

    /// <summary>The first of these programs that this desktop has.</summary>
    static void Open(string[] mac, params string[][] linux)
    {
        foreach (string[] command in Mac ? [mac] : linux)
            try
            {
                Process.Start(command[0], command[1..])?.Dispose();
                return;
            }
            catch (Win32Exception) { /* not installed */ }
    }
}
