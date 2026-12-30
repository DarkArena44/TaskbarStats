using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

public sealed class App : Application
{
    internal static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "TaskbarStats");

    readonly Sampler _sampler = new();
    readonly Histories _history = new();
    readonly Updater _updater = new();
    readonly CancellationTokenSource _stop = new();
    readonly List<BarWindow> _bars = []; // one for each screen of a Mac. A window made before the start of the framework never receives the mouse
    PopupWindow? _popup;
    PanelView? _panel;
    PanelKind _kind;
    Snapshot? _last;
    bool _light;
    (PanelKind Kind, long Time) _justClosed;

    static int Main(string[] args)
    {
        Trace.Listeners.Add(new ConsoleTraceListener(useErrorStream: true));
        if (args is ["--snapshot", var folder])
        {
            Build<Application>().SetupWithoutStarting();
            return Checks.RenderPanels(folder);
        }
        if (args is ["--selftest", var file]) return Checks.TestCollectors(file);
        if (args is ["--probe", var name]) return OperatingSystem.IsMacOS() ? Mac.Probes.Run(name) : 1;

        Directory.CreateDirectory(DataFolder);
        // After an update the old copy needs a moment to close.
        using var single = TakeLock(args.Contains("--takeover") ? 50 : 1);
        if (single is null) return 0;
        Installation.Prepare();
        using var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Build<App>().SetupWithLifetime(lifetime);
        return lifetime.Start();
    }

    static FileStream? TakeLock(int tries)
    {
        while (true)
        {
            try { return new FileStream(Path.Combine(DataFolder, "running"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (--tries > 0) { Thread.Sleep(200); }
            catch (IOException) { return null; }
        }
    }

    // Tiny redraws: the processor is enough, and nothing depends on a graphics driver.
    static AppBuilder Build<T>() where T : Application, new() => AppBuilder.Configure<T>().UsePlatformDetect()
        .With(new FontManagerOptions { DefaultFamilyName = "avares://TaskbarStats/Fonts/Regular#Selawik" })
        .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software], WmClass = "TaskbarStats", UseDBusMenu = false, EnableIme = false, EnableSessionManagement = false })
        .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Software] })
        .With(new MacOSPlatformOptions { ShowInDock = false, DisableDefaultApplicationMenuItems = true });

    public override void Initialize() => Name = "TaskbarStats";

    public override void OnFrameworkInitializationCompleted()
    {
        // A strip that runs all day must survive one bad redraw: the next one is a second away.
        Dispatcher.UIThread.UnhandledException += (_, a) => { Trace.WriteLine(a.Exception); a.Handled = true; };
        // On a Mac, soon enough to come with the menu bar when the mouse calls it over an app in full screen.
        new DispatcherTimer(TimeSpan.FromMilliseconds(OperatingSystem.IsMacOS() ? 200 : 500), DispatcherPriority.Normal, (_, _) => Follow()).Start();
        Follow();
        _ = Task.Run(SampleLoop);
        _updater.Changed += () => _panel?.InvalidateVisual();
        _updater.Replaced += Quit;
        _updater.CleanUp();
        base.OnFrameworkInitializationCompleted();
    }

    void Follow()
    {
        if (!OperatingSystem.IsMacOS())
        {
            if (_bars.Count == 0) AddBar();
            _bars[0].Follow();
            return;
        }
        var places = Mac.Cocoa.Places();
        var (light, icons) = Mac.Cocoa.MenuBarLook();
        if (light != _light)
        {
            _light = light;
            if (_last is not null) UpdateBars(_last);
        }
        while (_bars.Count < places.Count) AddBar();
        while (_bars.Count > Math.Max(1, places.Count))
        {
            _bars[^1].Close();
            _bars.RemoveAt(_bars.Count - 1);
        }
        for (int i = 0; i < places.Count; i++) _bars[i].Follow(places[i], icons);
    }

    void AddBar()
    {
        var bar = new BarWindow();
        bar.View.Clicked += (kind, centre) => Toggle(bar, kind, centre);
        bar.MenuAsked += () => OpenMenu(bar);
        _bars.Add(bar);
        if (_last is not null) bar.View.Update(_last, false);
    }

    /// <summary>The black strip under a camera keeps its white text.</summary>
    void UpdateBars(Snapshot data)
    {
        foreach (var bar in _bars) bar.View.Update(data, _light && bar.Place.Camera <= 0);
    }

    void Quit()
    {
        _stop.Cancel();
        _sampler.Dispose();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime app) app.Shutdown();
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
                    var data = _sampler.Sample();
                    await Dispatcher.UIThread.InvokeAsync(() => Show(data));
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
        _history.Push(data);
        Icons.Prepare([.. data.Cpu.Top, .. data.Ram.Top, .. data.Disk.Top, .. data.Net.Top, .. data.Gpu.Top]);
        UpdateBars(data);
        _panel?.Update(data);
    }

    void Toggle(BarWindow bar, PanelKind kind, double itemCentre)
    {
        // The click that opens a panel may first have closed it, by taking its focus.
        bool same = (_panel is not null && _kind == kind) || (_justClosed.Kind == kind && Environment.TickCount64 - _justClosed.Time < 300);
        _popup?.Close();
        if (same || _last is null) return;

        var view = new PanelView(kind, _history, new PanelActions(
            StorageSettings: Installation.OpenStorageSettings,
            NetworkSettings: Installation.OpenNetworkSettings,
            WifiPermission: () => { },
            ResetTotals: _sampler.ResetNetworkTotals,
            RefreshIp: _sampler.RefreshPublicIp,
            Elevate: () => { },
            Update: _updater.Run,
            UpdateLabel: () => _updater.Label));
        view.Update(_last);
        var popup = Open(bar, view, itemCentre);
        (_panel, _kind) = (view, kind);
        _sampler.WatchTraffic = kind == PanelKind.Net;
        popup.Left += () => _justClosed = (kind, Environment.TickCount64);
    }

    void OpenMenu(BarWindow bar)
    {
        _popup?.Close();
        var items = new List<(string, bool, Action)>
        {
            ("Lancer au démarrage", Installation.Autostart, () => { Installation.Autostart = !Installation.Autostart; _popup?.Close(); }),
            ("Quitter", false, Quit),
        };
        if (OperatingSystem.IsLinux()) items.Add(("Désinstaller", false, () => { Installation.Remove(); Quit(); }));
        Open(bar, new MenuView([.. items]), bar.View.Width / 2);
    }

    PopupWindow Open(BarWindow bar, View view, double centre)
    {
        var popup = _popup = new PopupWindow(view);
        popup.Closed += (_, _) =>
        {
            if (_popup != popup) return;
            _popup = null;
            _panel = null;
            _sampler.WatchTraffic = false;
        };
        popup.ShowBy(bar, centre);
        return popup;
    }
}
