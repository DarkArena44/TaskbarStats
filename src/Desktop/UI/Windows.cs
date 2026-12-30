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
}

/// <summary>The strip: at the top of a Mac under its camera, in the menu bar when the screen has no notch.</summary>
public sealed class BarWindow : PlainWindow
{
    bool _pressed, _prepared;
    Mac.Cocoa.Place _place;

    /// <summary>Room for the menus of the apps that have many. macOS does not say where they end.</summary>
    const double Menus = 660;

    public BarView View { get; }
    public event Action? MenuAsked;

    public BarWindow() : this(new BarView()) { }

    BarWindow(BarView view) : base(view)
    {
        View = view;
        View.Cursor = new Cursor(StandardCursorType.Hand);
        ShowActivated = false;
    }

    /// <summary>Black and round at the bottom, as if the camera of the Mac were longer.</summary>
    internal static void NotchBackdrop(Px p, double width, double height) => p.Box(0, -20, width, height + 20, 12, Px.Brush("#000000"));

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

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) _pressed = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        // A click with the control key is a right click.
        bool menu = e.InitialPressMouseButton == MouseButton.Right || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (menu)
        {
            _pressed = false;
            MenuAsked?.Invoke();
            return;
        }
        if (e.InitialPressMouseButton != MouseButton.Left || !_pressed) return;
        _pressed = false;
        View.ClickAt(e.GetPosition(View));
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
        Mac.Cocoa.WatchClicks(Leave);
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
        PlaceUnder(bar, centre);
        SizeChanged += (_, _) => PlaceUnder(bar, centre);
        Opened += (_, _) => PlaceUnder(bar, centre);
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
