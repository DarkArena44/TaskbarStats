using System.Runtime.InteropServices;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

static unsafe class App
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    static readonly Sampler Sampler = new();
    static readonly Histories History = Samples.Demo ? Samples.History() : new();
    static readonly Updater Updater = new();
    static readonly Cleaner Cleaner = new();
    static readonly ManualResetEventSlim Ended = new();
    static BarWindow? _bar;
    static PanelWindow? _panel;
    static MenuWindow? _menu;
    static Snapshot? _last, _prepared;
    static nint _taskbar;
    static (PanelKind Kind, long Time) _justClosed;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--snapshot", var folder]) return Checks.RenderPanels(folder);
        if (args is ["--selftest", var file]) return Checks.TestCollectors(file);
        Samples.Demo = args.Contains("--demo");

        using var single = CreateMutex();
        if (single is null) return 0;
        try
        {
            // After "run as administrator" the old copy needs a moment to close.
            if (!single.WaitOne(args.Contains("--takeover") ? 5000 : 0)) return 0;
        }
        catch (AbandonedMutexException) { }
        Run();
        return 0;
    }

    static Mutex? CreateMutex()
    {
        try { return new Mutex(false, "TaskbarStats.SingleInstance"); }
        catch (UnauthorizedAccessException) { return null; /* a copy started as administrator is running */ }
    }

    static void Run()
    {
        if (Autostart) Ui.Guard(() => Autostart = true); // the exe may have moved since
        Ui.Root.Tick += () => Ui.Guard(KeepBarInPlace);
        Win32.SetTimer(Ui.Root.Handle, 1, 250, 0);
        Ui.Guard(KeepBarInPlace);
        new Thread(SampleLoop, 256 << 10) { IsBackground = true }.Start();
        Updater.Changed += () => _panel?.View.InvalidateVisual();
        Cleaner.Changed += () => _panel?.View.InvalidateVisual();
        Updater.CleanUp();
        Icons.Loaded += () => Ui.Post(() => _panel?.View.InvalidateVisual());
        Ui.Run();
        Ended.Set();
        Sampler.Dispose();
    }

    static void SampleLoop()
    {
        long next = Environment.TickCount64;
        do
        {
            Ui.Guard(() =>
            {
                var data = Samples.Demo ? Samples.Data : Sampler.Sample();
                Ui.Post(() => Show(data));
            });
            next = Math.Max(next + 1000, Environment.TickCount64);
        }
        while (!Ended.Wait((int)(next - Environment.TickCount64)));
    }

    static void Show(Snapshot data)
    {
        if (!Samples.Demo) History.Push(data);
        PrepareIcons(data);
        _last = data;
        _bar?.View.Update(data, Registry.Number(Registry.CurrentUser, ThemeKey, "SystemUsesLightTheme") == 1);
        _panel?.View.Update(data);
    }

    /// <summary>Finding an icon costs more than all the rest: only when a panel is open, or may open soon.</summary>
    static void PrepareIcons(Snapshot data)
    {
        if (_panel is null && !Sampler.IsNear)
        {
            _prepared = null;
            return;
        }
        if (data.Cpu.Top != _prepared?.Cpu.Top) Icons.Prepare(data.Cpu.Top);
        if (data.Ram.Top != _prepared?.Ram.Top) Icons.Prepare(data.Ram.Top);
        if (data.Disk.Top != _prepared?.Disk.Top) Icons.Prepare(data.Disk.Top);
        if (data.Net.Top != _prepared?.Net.Top) Icons.Prepare(data.Net.Top);
        if (data.Gpu.Top != _prepared?.Gpu.Top) Icons.Prepare(data.Gpu.Top);
        _prepared = data;
    }

    static void KeepBarInPlace()
    {
        nint taskbar = Taskbar.Find();
        if (taskbar == 0) return;
        if (_bar is null || taskbar != _taskbar)
        {
            // First start, or Explorer restarted and took the old strip with it.
            _bar?.Close();
            _taskbar = taskbar;
            var bar = _bar = new BarWindow(taskbar);
            bar.Closed += () => { if (_bar == bar) _bar = null; };
            bar.View.Clicked += Toggle;
            bar.MenuWanted += OpenMenu;
        }
        _bar.Follow();
        Sampler.IsNear = _bar.IsNear;
    }

    static void ClosePanel()
    {
        var panel = _panel;
        _panel = null;
        panel?.Close();
    }

    static void Toggle(PanelKind kind, double itemCentre)
    {
        // The click that opens a panel may first have closed it, by taking its focus.
        bool same = _panel?.Kind == kind || (_justClosed.Kind == kind && Environment.TickCount64 - _justClosed.Time < 300);
        ClosePanel();
        if (same || _bar is null || _last is null) return;

        Sampler.IsWatched = true;
        if (!Samples.Demo)
        {
            // The programs were read up to five seconds ago.
            var now = Sampler.Refresh();
            Sampler.IsNear = true;
            PrepareIcons(now);
            _last = now;
        }
        var view = new PanelView(kind, History, new PanelActions(
            StorageSettings: () => Open("ms-settings:storagesense"),
            NetworkSettings: () => Open("ms-settings:network"),
            WifiPermission: () => Open("ms-settings:privacy-location"),
            ResetTotals: Sampler.ResetNetworkTotals,
            RefreshIp: Sampler.RefreshPublicIp,
            Elevate: RestartAsAdministrator,
            Update: Updater.Run,
            UpdateLabel: () => Updater.Label,
            CanEnd: Tasks.CanEnd,
            End: Tasks.End,
            Clean: Cleaner.Run,
            CleanLabel: () => Cleaner.Label)) { Wanted = PanelWindow.Zoom(_bar) };
        view.Update(_last);
        var panel = _panel = new PanelWindow(kind, view);
        panel.Closed += () =>
        {
            if (_panel == panel) _panel = null;
            Sampler.IsWatched = _panel is not null;
        };
        panel.Deactivated += () =>
        {
            _menu?.Leave();
            _justClosed = (kind, Environment.TickCount64);
            panel.Close();
        };
        panel.ShowAbove(_bar, itemCentre);
    }

    static void OpenMenu()
    {
        _menu?.Leave();
        var menu = _menu = new MenuWindow(Autostart);
        menu.Closed += () => { if (_menu == menu) _menu = null; };
        menu.AutostartChanged += on => Autostart = on;
        menu.QuitWanted += Ui.Stop;
        // The strip never has the focus, and without it Windows does not close the menu on an outside click.
        menu.Open(takeFocus: _panel is null || Win32.GetForegroundWindow() != _panel.Handle);
    }

    static bool Autostart
    {
        get => Registry.Text(Registry.CurrentUser, RunKey, "TaskbarStats") is not null;
        set
        {
            if (value) Registry.Set(Registry.CurrentUser, RunKey, "TaskbarStats", $"\"{Environment.ProcessPath}\"");
            else Registry.Remove(Registry.CurrentUser, RunKey, "TaskbarStats");
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern nint ShellExecuteW(nint window, string? verb, string file, string? arguments, string? folder, int show);

    static void Open(string target) => Background.Run(() => ShellExecuteW(0, null, target, null, null, 1), forShell: true);

    static void RestartAsAdministrator() => Background.Run(() =>
    {
        // Waits for the answer to the Windows prompt. Declined: keep running as before.
        if (ShellExecuteW(0, "runas", Environment.ProcessPath!, "--takeover", null, 1) > 32) Ui.Post(Ui.Stop);
    }, forShell: true);
}
