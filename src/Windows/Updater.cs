using System.Runtime.InteropServices;
using TaskbarStats.Metrics;

namespace TaskbarStats;

public sealed unsafe partial class Updater
{
    const string Installer = "TaskbarStats-Setup.exe";
    static readonly string Folder = Path.Combine(Path.GetTempPath(), "TaskbarStats-update");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int CreateProcessW(string file, char* command, nint process, nint thread, int inherit, uint flags, nint environment, string folder, void* startup, nint* information);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(nint handle, uint milliseconds);

    /// <summary>The installer closes this copy and starts the new one.</summary>
    static void Install(string file)
    {
        byte* startup = stackalloc byte[104]; // STARTUPINFOW
        new Span<byte>(startup, 104).Clear();
        *(int*)startup = 104;
        nint* information = stackalloc nint[3]; // process, thread, and their numbers
        fixed (char* command = $"\"{file}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART")
            if (CreateProcessW(file, command, 0, 0, 0, 0, 0, Folder, startup, information) == 0)
                throw new IOException($"CreateProcess {Marshal.GetLastSystemError()}");
        _ = WaitForSingleObject(information[0], uint.MaxValue);
        Native.CloseHandle(information[1]);
        Native.CloseHandle(information[0]);
    }
}
