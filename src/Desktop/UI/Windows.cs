using TaskbarStats.Mac;

namespace TaskbarStats.UI;

/// <summary>The strip: at the top of a Mac under its camera, in the menu bar when the screen has no notch.</summary>
public sealed class BarWindow : PlainWindow
{
    bool _pressed, _prepared;

    /// <summary>Room for the menus of the apps that have many. macOS does not say where they end.</summary>
    const double Menus = 660;

    public BarView View { get; }
    public event Action? MenuAsked;

    public BarWindow() : this(new BarView()) { }

    BarWindow(BarView view) : base(view) => View = view;

    internal Cocoa.Place Screen { get; private set; }

    internal double Left { get; private set; }

    /// <summary>
    /// In the menu bar of a Mac, or under its camera when that is in the way. Comes and goes with the menu bar.
    /// In the middle, or on a small screen between the menus and the icons.
    /// </summary>
    internal void Follow(Cocoa.Place screen, double icons)
    {
        bool appears = screen.Menu > 0 && !(Screen.Menu > 0);
        if (!_prepared) Cocoa.MakeStrip(Handle);
        if (!_prepared || screen.Menu > 0 != Screen.Menu > 0) Cocoa.Reveal(Handle, screen.Menu > 0);
        if (screen.Camera > 0 != Screen.Camera > 0) Redraw();
        if (screen.Menu <= 0) _hidden = Environment.TickCount64;
        Screen = screen;
        if (screen.Menu > 0)
        {
            double shrink = screen.Camera > 0 ? 1 : Math.Min(1, screen.Menu / BarView.SmallSize.Height);
            if (View.Shrink != shrink) View.Shrink = shrink;
            double left = (screen.Screen.Width - View.Width) / 2;
            if (screen.Camera <= 0) left = Math.Max(0, Math.Min(Math.Max(left, Menus), screen.Screen.Width - icons - View.Width));
            Left = Math.Round(screen.Screen.X + left);
            Place();
        }
        if (!_prepared) Show(false);
        _prepared = true;
    }

    /// <summary>The menu bar was hidden a moment ago, so it comes and goes with the mouse.</summary>
    internal bool Watches => Screen.Menu <= 0 || Environment.TickCount64 - _hidden < 60_000;

    long _hidden = -60_000;

    internal bool IsAtTop(Cocoa.Spot mouse)
    {
        var s = Screen.Screen;
        return mouse.X >= s.X && mouse.X <= s.X + s.Width && mouse.Y > s.Top - 80 && mouse.Y < s.Top + 2;
    }

    internal bool IsNear(Cocoa.Spot mouse) => mouse.X > Left - 100 && mouse.X < Left + View.Width + 100 && mouse.Y > Screen.Screen.Top - 200 && mouse.Y < Screen.Screen.Top + 2;

    protected override void Place() => Move(Left, Screen.Screen.Top - Screen.Camera);

    /// <summary>Black and round at the bottom, as if the camera of the Mac were longer.</summary>
    protected override void PaintBackdrop(Canvas canvas, double dpi)
    {
        if (Screen.Camera > 0) new Px(canvas, dpi).Box(0, -20, View.Width, View.Height + 20, 12, Px.Brush("#000000"));
    }

    protected override void OnMouseDown(Point place) => _pressed = true;

    protected override void OnMouseUp(Point place, bool left, bool menu)
    {
        bool pressed = _pressed;
        _pressed = false;
        if (menu) MenuAsked?.Invoke();
        else if (pressed) View.MouseUp(place);
    }
}

/// <summary>Opens next to the strip, and closes when it loses the focus.</summary>
public sealed class PopupWindow : PlainWindow
{
    const double Gap = 8;
    readonly BarWindow _bar;
    readonly double _centre;

    /// <summary>The user went elsewhere.</summary>
    public event Action? Left;

    /// <summary>"centre" is in the strip, in its units.</summary>
    public PopupWindow(View view, BarWindow bar, double centre) : base(view) => (_bar, _centre) = (bar, centre);

    public void Open()
    {
        Cocoa.WatchClicks(Leave);
        Cocoa.MakePopup(Handle);
        Place();
        Show(true);
    }

    void Leave()
    {
        if (IsClosed || IsClosing) return;
        Left?.Invoke();
        Close();
    }

    protected override void OnLostFocus() => Leave();

    protected override void Place()
    {
        var s = _bar.Screen;
        double top = Math.Min(s.Screen.Top - s.Camera - _bar.View.Height, s.Free.Top) - Gap;
        // About two thirds of a small screen, for most panels.
        if (Content is PanelView panel) panel.Zoom = Math.Clamp(s.Screen.Height / 1200, 0.75, 1) * 1.05;
        Content.Fit(Math.Max(100, top - s.Free.Y - Gap));
        double width = Content.Width, left = _bar.Left + _centre - width / 2;
        Move(Math.Round(Math.Clamp(left, s.Screen.X + Gap, s.Screen.X + s.Screen.Width - Gap - width)), top);
    }

    protected override void OnScroll(double down) => (Content as PanelView)?.ScrollBy(down);

    protected override void OnKey(int code)
    {
        switch (code)
        {
            case 53: Close(); break; // escape
            case 125: OnScroll(88); break;
            case 126: OnScroll(-88); break;
        }
    }
}
