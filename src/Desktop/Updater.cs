using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TaskbarStats;

public sealed partial class Updater
{
    static readonly string Installer = OperatingSystem.IsLinux() ? "TaskbarStats-Linux.AppImage"
        : RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "TaskbarStats-macOS.dmg" : "TaskbarStats-macOS-Intel.dmg";
    static readonly string Folder = Path.Combine(App.DataFolder, "update");

    /// <summary>The new version is in place and starting: this one must end.</summary>
    public event Action? Replaced;

    async Task Install(string file)
    {
        if (Installation.Target is not { } target) throw new IOException("This copy is not installed");
        string? error = await Task.Run(() => OperatingSystem.IsLinux() ? InstallImage(file) : InstallBundle(file, target));
        if (error is not null) throw new IOException(error);
        if (OperatingSystem.IsLinux()) Process.Start(target, ["--takeover"]).Dispose();
        else Process.Start("/usr/bin/open", ["-n", target, "--args", "--takeover"]).Dispose();
        Replaced?.Invoke();
    }

    static string? InstallImage(string file)
    {
        Installation.Replace(file, move: true);
        return null;
    }

    static string? InstallBundle(string file, string target)
    {
        string disk = Path.Combine(Folder, "disk"), next = target + ".new", old = Path.Combine(Folder, "old.app");
        if (Directory.Exists(next)) Directory.Delete(next, recursive: true);
        if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
        if (!Run("/usr/bin/hdiutil", "attach", "-nobrowse", "-readonly", "-quiet", "-mountpoint", disk, file)) return "The disk image does not open";
        bool copied = Run("/usr/bin/ditto", Path.Combine(disk, "TaskbarStats.app"), next);
        Run("/usr/bin/hdiutil", "detach", "-quiet", "-force", disk);
        // The signature also shows that nothing is missing.
        if (!copied || !Run("/usr/bin/codesign", "--verify", "--deep", "--strict", next)) return "The copy failed";
        if (!Run("/bin/mv", target, old)) return "The old version cannot be moved";
        if (Run("/bin/mv", next, target)) return null;
        Run("/bin/mv", old, target);
        return "The new version cannot be moved";
    }

    static bool Run(string program, params string[] arguments)
    {
        using var process = Process.Start(program, arguments);
        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
