using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

public sealed class App : Application
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ThemeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    readonly Sampler _sampler = new();
    readonly Histories _history = Samples.Demo ? Samples.History() : new();
    readonly Updater _updater = new();
    readonly CancellationTokenSource _stop = new();
    BarWindow? _bar;
    PanelWindow? _panel;
    Snapshot? _last;
    nint _taskbar;
    (PanelKind Kind, long Time) _justClosed;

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
        return new App().Run();
    }

    static Mutex? CreateMutex()
    {
        try { return new Mutex(false, "TaskbarStats.SingleInstance"); }
        catch (UnauthorizedAccessException) { return null; /* a copy started as administrator is running */ }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // A strip that runs all day must survive one bad redraw: the next one is a second away.
        DispatcherUnhandledException += (_, a) => { Trace.WriteLine(a.Exception); a.Handled = true; };
        // Tiny redraws: the processor is enough, and a graphics driver reset cannot break the windows.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (Autostart) Autostart = true; // the exe may have moved since
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => KeepBarInPlace(), Dispatcher).Start();
        KeepBarInPlace();
        _ = Task.Run(SampleLoop);
        _updater.Changed += () => _panel?.View.InvalidateVisual();
        _updater.CleanUp();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stop.Cancel();
        _sampler.Dispose();
    }

    async Task SampleLoop()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do
            {
                try
                {
                    var data = Samples.Demo ? Samples.Data : _sampler.Sample();
                    await Dispatcher.InvokeAsync(() => Show(data));
                }
                catch (Exception e) when (e is not OperationCanceledException) { Trace.WriteLine(e); }
            }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    void Show(Snapshot data)
    {
        _last = data;
        if (!Samples.Demo) _history.Push(data);
        Icons.Prepare([.. data.Cpu.Top, .. data.Ram.Top, .. data.Disk.Top, .. data.Net.Top, .. data.Gpu.Top]);
        _bar?.View.Update(data, Registry.GetValue(ThemeKey, "SystemUsesLightTheme", 0) is 1);
        _panel?.View.Update(data);
    }

    void KeepBarInPlace()
    {
        nint taskbar = Taskbar.Find();
        if (taskbar == 0) return;
        if (_bar is null || taskbar != _taskbar)
        {
            // First start, or Explorer restarted and took the old strip with it.
            _bar?.Close();
            _taskbar = taskbar;
            var bar = _bar = new BarWindow(taskbar);
            bar.Closed += (_, _) => { if (_bar == bar) _bar = null; };
            bar.View.Clicked += Toggle;
            bar.View.MouseRightButtonUp += (_, _) => OpenMenu();
        }
        _bar.Follow();
    }

    void Toggle(PanelKind kind, double itemCentre)
    {
        // The click that opens a panel may first have closed it, by taking its focus.
        bool same = _panel?.Kind == kind || (_justClosed.Kind == kind && Environment.TickCount64 - _justClosed.Time < 300);
        _panel?.Close();
        if (same || _bar is null || _last is null) return;

        var view = new PanelView(kind, _history, new PanelActions(
            StorageSettings: () => Open("ms-settings:storagesense"),
            NetworkSettings: () => Open("ms-settings:network"),
            WifiPermission: () => Open("ms-settings:privacy-location"),
            ResetTotals: _sampler.ResetNetworkTotals,
            RefreshIp: _sampler.RefreshPublicIp,
            Elevate: RestartAsAdministrator,
            Update: _updater.Run,
            UpdateLabel: () => _updater.Label,
            CanEnd: Tasks.CanEnd,
            End: Tasks.End));
        view.Update(_last);
        var panel = _panel = new PanelWindow(kind, view);
        bool closing = false;
        panel.Closing += (_, _) => closing = true;
        panel.Closed += (_, _) => { if (_panel == panel) _panel = null; };
        panel.Deactivated += (_, _) =>
        {
            if (closing) return;
            _justClosed = (kind, Environment.TickCount64);
            panel.Close();
        };
        panel.ShowAbove(_bar, itemCentre);
    }

    void OpenMenu()
    {
        var autostart = new MenuItem { Header = "Lancer au démarrage de Windows", IsCheckable = true, IsChecked = Autostart };
        autostart.Click += (_, _) => Autostart = autostart.IsChecked;
        var quit = new MenuItem { Header = "Quitter" };
        quit.Click += (_, _) => Shutdown();
        var menu = new ContextMenu { Items = { autostart, new Separator(), quit } };
        menu.Opened += (_, _) =>
        {
            // The strip never has the focus, and without it Windows does not close the menu on an outside click.
            if (_panel is not { IsActive: true } && PresentationSource.FromVisual(menu) is HwndSource source)
                Taskbar.SetForegroundWindow(source.Handle);
        };
        menu.IsOpen = true;
    }

    static bool Autostart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("TaskbarStats") is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("TaskbarStats", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("TaskbarStats", throwOnMissingValue: false);
        }
    }

    static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Win32Exception) { /* the user declined the Windows prompt */ }
    }

    async void RestartAsAdministrator()
    {
        try
        {
            // Waits for the answer to the Windows prompt, so not on the UI thread.
            await Task.Run(() => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--takeover") { UseShellExecute = true, Verb = "runas" }));
        }
        catch (Win32Exception) { return; /* declined: keep running as before */ }
        Shutdown();
    }
}
