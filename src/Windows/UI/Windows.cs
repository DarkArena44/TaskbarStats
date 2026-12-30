using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>Transparent strip owned by the taskbar, so Windows always keeps it above the taskbar.</summary>
public sealed class BarWindow : Window
{
    readonly nint _taskbar;
    int _offset;
    bool _searching, _found, _closed;
    readonly long _created = Environment.TickCount64;
    long _nextSearch;
    Taskbar.Rect _searchedRect;

    public BarView View { get; } = new();
    public nint Handle { get; }
    public nint TaskbarHandle => _taskbar;

    public BarWindow(nint taskbar)
    {
        _taskbar = taskbar;
        Title = "TaskbarStats";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = View;
        var helper = new WindowInteropHelper(this) { Owner = taskbar };
        Handle = helper.EnsureHandle();
        Taskbar.MakePassive(Handle);
        HwndSource.FromHwnd(Handle)!.AddHook(RefuseFocus);
        Closed += (_, _) => _closed = true;
    }

    static nint RefuseFocus(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message != 0x21 /* WM_MOUSEACTIVATE */) return 0;
        handled = true;
        return 3; // MA_NOACTIVATE
    }

    /// <summary>Looks for the free place without blocking the window: often until found, then now and then.</summary>
    async void FindPlace(Taskbar.Rect bar)
    {
        if (_searching || (Environment.TickCount64 < _nextSearch && bar.Equals(_searchedRect))) return;
        _searching = true;
        _searchedRect = bar;
        try
        {
            double scale = Taskbar.Scale(_taskbar);
            int small = (int)Math.Ceiling(BarView.SmallSize.Width * scale), large = (int)Math.Ceiling(BarView.LargeSize.Width * scale);
            if (bar.Height < BarView.LargeSize.Height * scale) large = int.MaxValue;
            if (await Task.Run(() => Taskbar.FindFreeOffset(_taskbar, small, large)) is { } place)
            {
                _found = true;
                _offset = place.Offset;
                if (View.Large != place.Large) View.Large = place.Large;
            }
        }
        catch (Exception e) { Trace.WriteLine(e); }
        finally
        {
            _nextSearch = Environment.TickCount64 + (_found ? 20_000 : 1_000);
            _searching = false;
        }
    }

    /// <summary>Keeps the strip in the middle of the taskbar's height, also when the taskbar slides away.</summary>
    public void Follow()
    {
        if (_closed || !Taskbar.TryGetRect(_taskbar, out var bar) || !Taskbar.TryGetRect(Handle, out var strip)) return;
        FindPlace(bar);
        Taskbar.Move(Handle, bar.Left + _offset, bar.Top + (bar.Height - strip.Height) / 2);
        // Hidden until the place is known, so it never covers the Start button; after 15 s the left corner is the best guess.
        bool placed = _found || Environment.TickCount64 - _created > 15_000;
        Visibility = placed && !Taskbar.IsCoveredByFullScreen(_taskbar) ? Visibility.Visible : Visibility.Hidden;
    }
}

public sealed class PanelWindow : Window
{
    public PanelView View { get; }
    public PanelKind Kind { get; }

    public PanelWindow(PanelKind kind, PanelView view)
    {
        Kind = kind;
        View = view;
        Title = "TaskbarStats";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = view;
    }

    /// <summary>Opens above the bar, centred on the clicked item, inside the screen.</summary>
    public void ShowAbove(BarWindow bar, double itemCentre)
    {
        const double margin = 8;
        double scale = Taskbar.Scale(bar.Handle);
        var work = Taskbar.WorkArea(bar.Handle);
        Taskbar.TryGetRect(bar.Handle, out var strip);
        Taskbar.TryGetRect(bar.TaskbarHandle, out var taskbar);
        // An auto-hidden taskbar is not taken out of the work area, so its own edge counts too.
        bool taskbarOnTop = taskbar.Top + taskbar.Bottom < work.Top + work.Bottom;
        int top = taskbarOnTop ? Math.Max(work.Top, taskbar.Bottom) : work.Top;
        int bottom = taskbarOnTop ? work.Bottom : Math.Min(work.Bottom, taskbar.Top);
        View.MaxHeight = Math.Max(100, (bottom - top) / scale - 2 * margin);

        nint handle = new WindowInteropHelper(this).EnsureHandle();
        void Place()
        {
            double width = PanelView.PanelWidth / 2 * scale, height = View.DesiredSize.Height * scale, gap = margin * scale;
            double x = Math.Clamp(strip.Left + itemCentre * scale - width / 2, work.Left + gap, Math.Max(work.Left + gap, work.Right - gap - width));
            double y = taskbarOnTop ? top + gap : bottom - gap - height;
            Taskbar.Move(handle, (int)x, (int)y);
        }
        SizeChanged += (_, _) => Place();
        View.Measure(new Size(double.PositiveInfinity, View.MaxHeight));
        Place();
        Show();
        Activate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Down: View.ScrollBy(88); break;
            case Key.Up: View.ScrollBy(-88); break;
        }
    }
}
