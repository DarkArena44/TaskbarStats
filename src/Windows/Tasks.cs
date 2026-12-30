using TaskbarStats.Metrics;

namespace TaskbarStats;

/// <summary>Ends a program at once, as the task manager does. Work that is not saved is lost.</summary>
static class Tasks
{
    /// <summary>Without them Windows stops, or closes the session.</summary>
    static readonly HashSet<string> Vital = new(StringComparer.OrdinalIgnoreCase)
        { "System", "Registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "dwm", "fontdrvhost", "LogonUI" };

    public static bool CanEnd(ProcessStat program)
    {
        if (Samples.Demo) return true;
        nint handle = Open(program);
        if (handle == 0) return false;
        Native.CloseHandle(handle);
        return true;
    }

    public static bool End(ProcessStat program)
    {
        if (Samples.Demo) return false;
        nint handle = Open(program);
        if (handle == 0) return false;
        // Windows starts Explorer again after this exit code, but not after 1.
        bool ended = Native.TerminateProcess(handle, -1);
        Native.CloseHandle(handle);
        return ended;
    }

    /// <summary>0 when this user may not end it, or when Windows needs it.</summary>
    static nint Open(ProcessStat program)
    {
        if (Vital.Contains(program.Name)) return 0;
        nint handle = Native.OpenProcess(0x1001, false, program.Pid); // PROCESS_TERMINATE | PROCESS_QUERY_LIMITED_INFORMATION
        if (handle == 0) return 0;
        if (Native.GetProcessTimes(handle, out long created, out _, out _, out _) && created == program.Created
            && Native.IsProcessCritical(handle, out bool critical) && !critical) return handle;
        Native.CloseHandle(handle);
        return 0;
    }
}
