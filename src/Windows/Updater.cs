using System.Diagnostics;
using System.IO;

namespace TaskbarStats;

public sealed partial class Updater
{
    const string Installer = "TaskbarStats-Setup.exe";
    static readonly string Folder = Path.Combine(Path.GetTempPath(), "TaskbarStats-update");

    /// <summary>The installer closes this copy and starts the new one.</summary>
    static async Task Install(string file)
    {
        using var setup = Process.Start(new ProcessStartInfo(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") { WorkingDirectory = Folder })!;
        await setup.WaitForExitAsync();
    }
}
