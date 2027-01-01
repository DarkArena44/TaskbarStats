using TaskbarStats.Mac;

namespace TaskbarStats;

/// <summary>Ends a program. Work that is not saved is lost.</summary>
static unsafe class Tasks
{
    /// <summary>Only the programs of this user, except the one whose end closes the session.</summary>
    public static bool CanEnd(ProcessStat program) =>
        Samples.Demo || program.Pid > 1 && program.Created != 0 && program.Name != "loginwindow" && Same(program) && Native.kill(program.Pid, 0) == 0;

    public static bool End(ProcessStat program)
    {
        if (Samples.Demo || !CanEnd(program) || Native.kill(program.Pid, 15) != 0) return false;
        // Asked first, then forced if it does not answer. An app ends its other processes by itself.
        Background.Run(() =>
        {
            Thread.Sleep(3000);
            foreach (var process in (ProcessStat[])[program, .. program.Others])
                if (Same(process)) Native.kill(process.Pid, 9);
        });
        return true;
    }

    static bool Same(ProcessStat program)
    {
        byte* usage = stackalloc byte[256];
        return Native.proc_pid_rusage(program.Pid, 2, usage) == 0 && *(long*)(usage + 80) == program.Created;
    }
}
