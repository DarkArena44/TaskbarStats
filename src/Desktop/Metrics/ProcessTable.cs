namespace TaskbarStats.Metrics;

internal sealed partial class ProcessTable
{
    public void Update() => Keep(Machine.Current.Processes(_clock.Lap()));

    private static string? ReadPath(int pid) => Machine.Current.PathOf(pid);
}
