namespace TaskbarStats.UI;

/// <summary>Transparent strip owned by the taskbar, so Windows always keeps it above the taskbar.</summary>
public sealed class BarWindow : LayeredWindow
{
    readonly nint _taskbar;
    int _offset;
    bool _searching, _found;
    readonly long _created = Environment.TickCount64;
    long _nextSearch;
    Bounds _searchedRect;
    Spot _place = new(int.MinValue, 0);

    public BarView View { get; }
    public nint TaskbarHandle => _taskbar;
    public event Action? MenuWanted;

    public BarWindow(nint taskbar) : this(taskbar, new BarView()) { }

    // Topmost, out of Alt+Tab, and clicks do not take the focus.
    BarWindow(nint taskbar, BarView view) : base(view, 0x8 | 0x80 | 0x08000000, 0x80000000 /* WS_POPUP */, taskbar)
    {
        _taskbar = taskbar;
        View = view;
        Resize();
    }

    /// <summary>At least the smallest height that Windows gives to a window, with the numbers in the middle.</summary>
    protected override (int Width, int Height) Measure(double scale)
    {
        int smallest = Win32.GetSystemMetricsForDpi(35 /* SM_CYMINTRACK */, (uint)Math.Round(scale * 96));
        Above = Math.Max(0, smallest / scale - Content.Height) / 2;
        return (base.Measure(scale).Width, Math.Max(smallest, base.Measure(scale).Height));
    }

    protected override nint? Receive(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Win32.MouseActivate:
                return 3; // MA_NOACTIVATE
            case Win32.RightUp:
                MenuWanted?.Invoke();
                return 0;
            default:
                return base.Receive(message, w, l);
        }
    }

    /// <summary>Looks for the free place without blocking the window: often until found, then now and then.</summary>
    void FindPlace(Bounds bar)
    {
        if (_searching || (Environment.TickCount64 < _nextSearch && bar.Equals(_searchedRect))) return;
        _searching = true;
        _searchedRect = bar;
        double scale = Taskbar.Scale(_taskbar);
        int small = (int)Math.Ceiling(BarView.SmallSize.Width * scale), large = (int)Math.Ceiling(BarView.LargeSize.Width * scale);
        if (bar.Height < BarView.LargeSize.Height * scale) large = int.MaxValue;
        Background.Run(() =>
        {
            (int Offset, bool Large)? place = null;
            Ui.Guard(() => place = Taskbar.FindFreeOffset(_taskbar, small, large));
            Ui.Post(() =>
            {
                if (place is { } found)
                {
                    _found = true;
                    _offset = found.Offset;
                    if (View.Large != found.Large) View.Large = found.Large;
                }
                _nextSearch = Environment.TickCount64 + (_found ? 20_000 : 1_000);
                _searching = false;
            });
        });
    }

    /// <summary>The mouse is on the strip, or close to it.</summary>
    public unsafe bool IsNear
    {
        get
        {
            Spot mouse;
            int margin = 4 * Height;
            return Win32.GetCursorPos(&mouse) != 0 && mouse.X > _place.X - margin && mouse.X < _place.X + Width + margin && mouse.Y > _place.Y - margin && mouse.Y < _place.Y + Height + margin;
        }
    }

    /// <summary>Keeps the strip in the middle of the taskbar's height, also when the taskbar slides away.</summary>
    public void Follow()
    {
        if (IsClosed || !Taskbar.TryGetRect(_taskbar, out var bar)) return;
        FindPlace(bar);
        Resize();
        var place = new Spot(bar.Left + _offset, bar.Top + (bar.Height - Height) / 2);
        if (!place.Equals(_place) || !Taskbar.TryGetRect(Handle, out var now) || now.Left != place.X || now.Top != place.Y)
        {
            _place = place;
            Taskbar.Move(Handle, place.X, place.Y);
        }
        // Hidden until the place is known, so it never covers the Start button; after 15 s the left corner is the best guess.
        bool placed = _found || Environment.TickCount64 - _created > 15_000;
        Show(placed && !Taskbar.IsCoveredByFullScreen(_taskbar));
    }
}

public sealed class PanelWindow : LayeredWindow
{
    public PanelView View { get; }
    public PanelKind Kind { get; }
    public event Action? Deactivated;
    Action? _place;

    public PanelWindow(PanelKind kind, PanelView view) : base(view, 0x8 /* WS_EX_TOPMOST */, 0x80000000 /* WS_POPUP */, Ui.Root.Handle)
    {
        Kind = kind;
        View = view;
    }

    /// <summary>At 100 %, letters have so few pixels that they look rough: the panel takes as much of the screen as on a Mac.</summary>
    public static double Zoom(BarWindow bar) =>
        Math.Clamp(Math.Min(1.5, Taskbar.WorkArea(bar.Handle).Height / 900.0) / bar.Scale, 1, 1.5);

    /// <summary>Opens above the bar, centred on the clicked item, inside the screen.</summary>
    public void ShowAbove(BarWindow bar, double itemCentre)
    {
        const double margin = 8;
        double scale = bar.Scale;
        var work = Taskbar.WorkArea(bar.Handle);
        Taskbar.TryGetRect(bar.Handle, out var strip);
        Taskbar.TryGetRect(bar.TaskbarHandle, out var taskbar);
        // An auto-hidden taskbar is not taken out of the work area, so its own edge counts too.
        bool taskbarOnTop = taskbar.Top + taskbar.Bottom < work.Top + work.Bottom;
        int top = taskbarOnTop ? Math.Max(work.Top, taskbar.Bottom) : work.Top;
        int bottom = taskbarOnTop ? work.Bottom : Math.Min(work.Bottom, taskbar.Top);
        double drawn = 0;
        _place = () =>
        {
            if (View.Height == drawn) return;
            drawn = View.Height;
            double width = View.Width * scale, height = drawn * scale, gap = margin * scale;
            double x = Math.Clamp(strip.Left + itemCentre * scale - width / 2, work.Left + gap, Math.Max(work.Left + gap, work.Right - gap - width));
            double y = taskbarOnTop ? top + gap : bottom - gap - height;
            Taskbar.Move(Handle, (int)x, (int)y);
        };
        View.Changed += _place;
        View.Fit(Math.Max(100, (bottom - top) / scale - 2 * margin));
        _place();
        Show(true, activate: true);
        Win32.SetForegroundWindow(Handle);
    }

    protected override nint? Receive(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Win32.Activate when (short)w == 0 && !IsClosing:
                Deactivated?.Invoke();
                return 0;
            case Win32.MouseWheel:
                Taskbar.TryGetRect(Handle, out var rect);
                int x = (short)l, y = (short)(l >> 16);
                if (x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom) View.ScrollBy(-(short)(w >> 16) * 0.8);
                return 0;
            case Win32.KeyDown:
                switch (w)
                {
                    case 0x1B: Close(); break;
                    case 0x28: View.ScrollBy(88); break;
                    case 0x26: View.ScrollBy(-88); break;
                }
                return 0;
            default:
                return base.Receive(message, w, l);
        }
    }
}
