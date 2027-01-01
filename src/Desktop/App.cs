using System.Diagnostics;
using TaskbarStats.Mac;
using TaskbarStats.Metrics;
using TaskbarStats.UI;

namespace TaskbarStats;

static class App
{
    internal static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "TaskbarStats");

    static readonly Sampler Sampler = new();
    static readonly Histories History = Samples.Demo ? Samples.History() : new();
    static readonly Updater Updater = new();
    static readonly Cleaner Cleaner = new();
    static readonly List<BarWindow> Bars = []; // one for each screen
    static PopupWindow? _popup;
    static PanelView? _panel;
    static PanelKind _kind;
    static Snapshot? _last, _prepared;
    static bool _light;
    static (PanelKind Kind, long Time) _justClosed;

    static int Main(string[] args)
    {
        Trace.Listeners.Add(new ConsoleTraceListener(useErrorStream: true));
        if (args is ["--snapshot", var folder]) return Checks.RenderPanels(folder);
        if (args is ["--selftest", var file]) return Checks.TestCollectors(file);
        if (args is ["--probe", var name]) return Probes.Run(name);
        Samples.Demo = args.Contains("--demo");

        Directory.CreateDirectory(DataFolder);
        // After an update the old copy needs a moment to close.
        using var single = TakeLock(args.Contains("--takeover") ? 50 : 1);
        if (single is null) return 0;
        Installation.Prepare();
        Run();
        return 0;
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

    static void Run()
    {
        Ui.Start();
        Ui.Guard(Follow);
        new Thread(SampleLoop, 256 << 10) { IsBackground = true }.Start();
        Updater.Changed += () => _panel?.InvalidateVisual();
        Cleaner.Changed += () => _panel?.InvalidateVisual();
        Updater.Replaced += Quit;
        Updater.CleanUp();
        Icons.Loaded += () => Ui.Post(() => _panel?.InvalidateVisual());
        // Soon enough to come with the menu bar when the mouse calls it over an app in full screen.
        Cocoa.WatchDesktop(() =>
        {
            _moved = Environment.TickCount64;
            Ui.Wait(0);
        });
        Ui.Run(Tick, 0.2);
    }

    static Cocoa.Spot _mouse;
    static long _moved, _followed;

    /// <summary>
    /// Looking at the menu bar has a cost: often only when it may change, which is when the mouse moves at the top or another app or desktop comes.
    /// While every screen shows its menu bar, the mouse does not matter either: once a second, together with the new values.
    /// </summary>
    static void Tick()
    {
        var mouse = Cocoa.Mouse();
        long now = Environment.TickCount64;
        if (mouse.X != _mouse.X || mouse.Y != _mouse.Y)
        {
            bool near = false;
            foreach (var bar in Bars)
            {
                if (bar.Watches && (bar.IsAtTop(mouse) || bar.IsAtTop(_mouse))) _moved = now;
                near |= bar.IsNear(mouse);
            }
            Sampler.IsNear = near;
            _mouse = mouse;
        }
        bool calm = now - _moved > 3000;
        if (!calm || now - _followed > 900)
        {
            _followed = now;
            Follow();
        }
        if (calm && !Bars.Exists(b => b.Watches)) Ui.Wait(3);
    }

    static void Follow()
    {
        var places = Cocoa.Places();
        var (light, icons) = Cocoa.MenuBarLook();
        if (light != _light)
        {
            _light = light;
            if (_last is not null) UpdateBars(_last);
        }
        while (Bars.Count < places.Count) AddBar();
        while (Bars.Count > Math.Max(1, places.Count))
        {
            Bars[^1].Close();
            Bars.RemoveAt(Bars.Count - 1);
        }
        for (int i = 0; i < places.Count; i++) Bars[i].Follow(places[i], icons);
    }

    static void AddBar()
    {
        var bar = new BarWindow();
        bar.View.Clicked += (kind, centre) => Toggle(bar, kind, centre);
        bar.MenuAsked += () => OpenMenu(bar);
        Bars.Add(bar);
        if (_last is not null) bar.View.Update(_last, false);
    }

    /// <summary>The black strip under a camera keeps its white text.</summary>
    static void UpdateBars(Snapshot data)
    {
        foreach (var bar in Bars) bar.View.Update(data, _light && bar.Screen.Camera <= 0);
    }

    static void Quit() => Environment.Exit(0);

    static void SampleLoop()
    {
        long next = Environment.TickCount64;
        while (true)
        {
            Ui.Guard(() =>
            {
                var data = Samples.Demo ? Samples.Data : Sampler.Sample();
                Ui.Post(() => Show(data));
            });
            next = Math.Max(next + 1000, Environment.TickCount64);
            Thread.Sleep((int)(next - Environment.TickCount64) is > 0 and var wait ? wait : 0);
        }
    }

    static void Show(Snapshot data)
    {
        if (!Samples.Demo) History.Push(data);
        PrepareIcons(data);
        _last = data;
        if (Environment.TickCount64 - _followed > 900) Tick();
        UpdateBars(data);
        _panel?.Update(data);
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

    static void Toggle(BarWindow bar, PanelKind kind, double itemCentre)
    {
        // The click that opens a panel may first have closed it, by taking its focus.
        bool same = (_panel is not null && _kind == kind) || (_justClosed.Kind == kind && Environment.TickCount64 - _justClosed.Time < 300);
        _popup?.Close();
        if (same || _last is null) return;

        Sampler.IsWatched = true;
        Sampler.WatchTraffic = kind == PanelKind.Net;
        if (!Samples.Demo)
        {
            // The programs were read up to five seconds ago.
            var now = Sampler.Refresh();
            Sampler.IsNear = true;
            PrepareIcons(now);
            _last = now;
        }
        var view = new PanelView(kind, History, new PanelActions(
            StorageSettings: Installation.OpenStorageSettings,
            NetworkSettings: Installation.OpenNetworkSettings,
            WifiPermission: () => { },
            ResetTotals: Sampler.ResetNetworkTotals,
            RefreshIp: Sampler.RefreshPublicIp,
            Elevate: () => { },
            Update: Updater.Run,
            UpdateLabel: () => Updater.Label,
            CanEnd: Tasks.CanEnd,
            End: Tasks.End,
            Clean: Cleaner.Run,
            CleanLabel: () => Cleaner.Label));
        view.Update(_last);
        var popup = Prepare(bar, view, itemCentre);
        (_panel, _kind) = (view, kind);
        popup.Left += () => _justClosed = (kind, Environment.TickCount64);
        popup.Open();
    }

    static void OpenMenu(BarWindow bar)
    {
        _popup?.Close();
        Prepare(bar, new MenuView(
        [
            ("Lancer au démarrage", Installation.Autostart, () => { Installation.Autostart = !Installation.Autostart; _popup?.Close(); }),
            ("Quitter", false, Quit),
        ]), bar.View.Width / 2).Open();
    }

    static PopupWindow Prepare(BarWindow bar, View view, double centre)
    {
        var popup = _popup = new PopupWindow(view, bar, centre);
        popup.Closed += () =>
        {
            if (_popup != popup) return;
            _popup = null;
            _panel = null;
            Sampler.IsWatched = Sampler.WatchTraffic = false;
        };
        return popup;
    }
}
