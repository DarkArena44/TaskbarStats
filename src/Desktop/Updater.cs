using System.Runtime.InteropServices;
using TaskbarStats.Mac;
using TaskbarStats.UI;

namespace TaskbarStats;

public sealed partial class Updater
{
    static readonly string Installer = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "TaskbarStats-macOS.dmg" : "TaskbarStats-macOS-Intel.dmg";
    static readonly string Folder = Path.Combine(App.DataFolder, "update");

    /// <summary>The new version is in place and starting: this one must end.</summary>
    public event Action? Replaced;

    void Install(string file)
    {
        if (Installation.Target is not { } target) throw new IOException("This copy is not installed");
        if (InstallBundle(file, target) is { } error) throw new IOException(error);
        Tool.Do("/usr/bin/open", "-n", target, "--args", "--takeover");
        Ui.Post(() => Replaced?.Invoke());
    }

    static string? InstallBundle(string file, string target)
    {
        string disk = Path.Combine(Folder, "disk"), next = target + ".new", old = Path.Combine(Folder, "old.app");
        if (Directory.Exists(next)) Directory.Delete(next, recursive: true);
        if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
        if (!Tool.Do("/usr/bin/hdiutil", "attach", "-nobrowse", "-readonly", "-quiet", "-mountpoint", disk, file)) return "The disk image does not open";
        bool copied = Tool.Do("/usr/bin/ditto", Path.Combine(disk, "TaskbarStats.app"), next);
        Tool.Do("/usr/bin/hdiutil", "detach", "-quiet", "-force", disk);
        // The signature also shows that nothing is missing.
        if (!copied || !Tool.Do("/usr/bin/codesign", "--verify", "--deep", "--strict", next)) return "The copy failed";
        if (!Tool.Do("/bin/mv", target, old)) return "The old version cannot be moved";
        if (Tool.Do("/bin/mv", next, target)) return null;
        Tool.Do("/bin/mv", old, target);
        return "The new version cannot be moved";
    }
}
