using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Platform;

namespace TaskbarStats.UI;

static class Scaling
{
    /// <summary>For pictures, which have no screen.</summary>
    public static double? Forced;

    public static double Of(Visual view) => Forced ?? TopLevel.GetTopLevel(view)?.RenderScaling ?? 1;
}

/// <summary>A window without frame that shows one view.</summary>
public abstract class PlainWindow : Window
{
    protected PlainWindow(View view)
    {
        Title = "TaskbarStats";
        // The app has no theme: a window is only its content.
        Template = new FuncControlTemplate<Window>((window, _) => new ContentPresenter { Background = Brushes.Transparent, [!ContentPresenter.ContentProperty] = window[!ContentProperty] });
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = view;
    }

    /// <summary>The window of macOS itself.</summary>
    protected nint Native => (TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? 0;

    protected Avalonia.Platform.Screen MainScreen => Screens.Primary ?? Screens.All[0];
}

/// <summary>The strip: at the top of a Mac under its camera, in the menu bar when the screen has no notch, on the panel at the bottom of a Linux desktop.</summary>
public sealed class BarWindow : PlainWindow
{
    static readonly string Saved = Path.Combine(App.DataFolder, "position");
    PixelPoint _grabbed, _start, _last;
    bool _pressed, _moved, _prepared;
    Mac.Cocoa.Place _place;

    /// <summary>Room for the menus of the apps that have many. macOS does not say where they end.</summary>
    const double Menus = 660;
    PixelPoint? _chosen = ReadChosen();

    public BarView View { get; }
    public event Action? MenuAsked;

    public BarWindow() : this(new BarView { Backdrop = OperatingSystem.IsMacOS() ? null : PanelBackdrop }) { }

    BarWindow(BarView view) : base(view)
    {
        View = view;
        View.Cursor = new Cursor(StandardCursorType.Hand);
        ShowActivated = false;
        X11Properties.SetNetWmWindowType(this, X11NetWmWindowType.Dock);
    }

    /// <summary>Black and round at the bottom, as if the camera of the Mac were longer.</summary>
    internal static void NotchBackdrop(Px p, double width, double height) => p.Box(0, -20, width, height + 20, 12, Px.Brush("#000000"));

    internal static void PanelBackdrop(Px p, double width, double height) =>
        p.Frame(Px.Pen(Look.Border, 1), 0.5, 0.5, width - 1, height - 1, 6, Px.Brush("#202020"));

    internal Mac.Cocoa.Place Place => _place;

    /// <summary>In points of macOS.</summary>
    internal double Left { get; private set; }

    /// <summary>
    /// In the menu bar of a Mac, or under its camera when that is in the way. Comes and goes with the menu bar.
    /// In the middle, or on a small screen between the menus and the icons.
    /// </summary>
    internal void Follow(Mac.Cocoa.Place place, double icons)
    {
        if (!IsVisible) Show();
        if (Native == 0) return;
        if (!_prepared) Mac.Cocoa.MakeStrip(Native);
        if (!_prepared || place.Menu > 0 != _place.Menu > 0) Mac.Cocoa.Reveal(Native, place.Menu > 0);
        _prepared = true;
        if (place.Menu > 0)
        {
            double shrink = place.Camera > 0 ? 1 : Math.Min(1, place.Menu / BarView.SmallSize.Height);
            if (View.Shrink != shrink) View.Shrink = shrink;
            View.Backdrop = place.Camera > 0 ? NotchBackdrop : null;
            double left = (place.Screen.Width - View.Width) / 2;
            if (place.Camera <= 0) left = Math.Max(0, Math.Min(Math.Max(left, Menus), place.Screen.Width - icons - View.Width));
            Left = Math.Round(place.Screen.X + left);
            Mac.Cocoa.MoveTopLeft(Native, Left, place.Screen.Top - place.Camera);
        }
        _place = place;
    }

    /// <summary>On the panel of a Linux desktop. Called often: screens, panels and full screen films come and go.</summary>
    public void Follow()
    {
        if (Linux.X11.IsFullScreen())
        {
            Hide();
            return;
        }
        PixelRect screen = MainScreen.Bounds, free = MainScreen.WorkingArea;
        double scale = MainScreen.Scaling;
        int panel = screen.Bottom - free.Bottom;
        bool large = panel <= 0 || panel >= BarView.LargeSize.Height * scale;
        if (View.Large != large) View.Large = large;
        int width = (int)Math.Ceiling(View.Width * scale), height = (int)Math.Ceiling(View.Height * scale);
        // In the middle of the panel, away from its menu and its clock; without a panel, in the left corner as on Windows.
        var place = _chosen is { } c ? new PixelPoint(screen.X + c.X, screen.Y + c.Y)
            : panel > 0 ? new PixelPoint(screen.X + (screen.Width - width) / 2, screen.Bottom - panel + (panel - height) / 2)
            : new PixelPoint(free.X, free.Bottom - height);
        place = new PixelPoint(Math.Clamp(place.X, screen.X, Math.Max(screen.X, screen.Right - width)), Math.Clamp(place.Y, screen.Y, Math.Max(screen.Y, screen.Bottom - height)));
        if (!_pressed && Position != place) Position = place;
        if (!IsVisible) Show();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressed = true;
        _moved = false;
        _start = Position;
        if (OperatingSystem.IsLinux()) _grabbed = Linux.X11.Mouse();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_pressed || OperatingSystem.IsMacOS()) return;
        // Asked to the screen: a place inside a window that is itself moving says nothing.
        var by = Linux.X11.Mouse() - _grabbed;
        if (!_moved && Math.Abs(by.X) + Math.Abs(by.Y) < 8) return;
        _moved = true;
        Position = _last = _start + by;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        // On a Mac, a click with the control key is a right click.
        bool menu = e.InitialPressMouseButton == MouseButton.Right || OperatingSystem.IsMacOS() && e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (menu)
        {
            _pressed = false;
            MenuAsked?.Invoke();
            return;
        }
        if (e.InitialPressMouseButton != MouseButton.Left || !_pressed) return;
        _pressed = false;
        if (_moved) Remember(_last - MainScreen.Bounds.TopLeft);
        else View.ClickAt(e.GetPosition(View));
    }

    static PixelPoint? ReadChosen()
    {
        try { return PixelPoint.Parse(File.ReadAllText(Saved)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return null; }
    }

    void Remember(PixelPoint place)
    {
        _chosen = place;
        try { File.WriteAllText(Saved, string.Create(CultureInfo.InvariantCulture, $"{place.X},{place.Y}")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* until the next start */ }
    }
}

/// <summary>Opens next to the strip, and closes when it loses the focus.</summary>
public sealed class PopupWindow : PlainWindow
{
    const double Gap = 8;
    readonly View _view;
    bool _closing;

    /// <summary>The user went elsewhere.</summary>
    public event Action? Left;

    public PopupWindow(View view) : base(view)
    {
        _view = view;
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => Leave();
        if (OperatingSystem.IsMacOS()) Mac.Cocoa.WatchClicks(Leave);
    }

    void Leave()
    {
        if (_closing) return;
        Left?.Invoke();
        Close();
    }

    /// <summary>"centre" is in the strip, in its units.</summary>
    public void ShowBy(BarWindow bar, double centre)
    {
        Action place = OperatingSystem.IsMacOS() ? () => PlaceUnder(bar, centre) : () => PlaceNear(bar, centre);
        place();
        SizeChanged += (_, _) => place();
        Opened += (_, _) => place();
        Show();
        Activate();
    }

    void PlaceUnder(BarWindow bar, double centre)
    {
        var s = bar.Place;
        double top = Math.Min(s.Screen.Top - s.Camera - bar.View.Height, s.Free.Top) - Gap;
        _view.MaxHeight = Math.Max(100, top - s.Free.Y - Gap);
        _view.Measure(Size.Infinity);
        double width = _view.DesiredSize.Width, left = bar.Left + centre - width / 2;
        if (Native == 0) return;
        Mac.Cocoa.MakePopup(Native);
        Mac.Cocoa.MoveTopLeft(Native, Math.Round(Math.Clamp(left, s.Screen.X + Gap, s.Screen.X + s.Screen.Width - Gap - width)), top);
    }

    void PlaceNear(BarWindow bar, double centre)
    {
        PixelRect screen = MainScreen.Bounds, free = MainScreen.WorkingArea;
        double scale = MainScreen.Scaling, gap = Gap * scale, barHeight = bar.View.Height * scale;
        bool above = bar.Position.Y + barHeight / 2 > screen.Y + screen.Height / 2.0;
        double room = above ? bar.Position.Y - free.Y : free.Bottom - bar.Position.Y - barHeight;
        _view.MaxHeight = Math.Max(100, (room - 2 * gap) / scale);
        _view.Measure(Size.Infinity);
        double width = _view.DesiredSize.Width * scale, height = _view.DesiredSize.Height * scale;
        double left = Math.Clamp(bar.Position.X + centre * scale - width / 2, free.X + gap, Math.Max(free.X + gap, free.Right - gap - width));
        double top = above ? Math.Min(bar.Position.Y, free.Bottom) - gap - height : bar.Position.Y + barHeight + gap;
        Position = new PixelPoint((int)left, (int)top);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Down: (_view as PanelView)?.ScrollBy(88); break;
            case Key.Up: (_view as PanelView)?.ScrollBy(-88); break;
        }
    }
}
