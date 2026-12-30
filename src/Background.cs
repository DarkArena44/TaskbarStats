namespace TaskbarStats;

/// <summary>Short work that would block the windows. A thread that ends costs less memory than one that waits.</summary>
static class Background
{
    public static Thread Run(Action work, bool forShell = false)
    {
        var thread = new Thread(() =>
        {
            try { work(); }
            catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
        }, 256 << 10) { IsBackground = true };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(forShell ? ApartmentState.STA : ApartmentState.MTA);
        thread.Start();
        return thread;
    }
}
