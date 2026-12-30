using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

/// <summary>What the menu shows. Same look as the menus of WPF.</summary>
sealed unsafe class MenuView : View
{
    static readonly Brush Paper = Px.Brush("#F5F5F5"), Edge = Px.Brush("#959595"), Gutter = Px.Brush("#F1F1F1"), Groove = Px.Brush("#E2E3E3"),
        Light = Px.Brush("#FFFFFF"), Rule = Px.Brush("#D7D7D7"), Hot = Px.Brush("#3D26A0DA"), HotEdge = Px.Brush("#26A0DA"), Glyph = Px.Brush("#212121");
    static readonly double[] Tick = [10, 1.2, 4.7, 9.1, 4.5, 9.1, 0, 5.2, 1.3, 3.5, 4.3, 6.1, 8.3, 0, 10, 1.2];
    const double Shadow = 5;

    readonly Line _autostart, _quit;
    readonly double _baseline, _lineHeight, _row, _width, _height;
    readonly bool _shadow;
    readonly Brush _ink;
    int _hot = -1;

    public bool Checked { get; private set; }
    /// <summary>Part of the height by which the menu still has to slide.</summary>
    public double Slide { get; set; }

    [DllImport("user32.dll")] static extern uint GetSysColor(int index);

    public MenuView(bool autostart)
    {
        Checked = autostart;
        const int size = 504, menuFont = 224; // NONCLIENTMETRICSW and its lfMenuFont
        byte* metrics = stackalloc byte[size];
        *(int*)metrics = size;
        double fontSize = 12;
        string family = "Segoe UI";
        if (Win32.SystemParametersInfoForDpi(41 /* SPI_GETNONCLIENTMETRICS */, size, metrics, 0, 96) != 0)
        {
            fontSize = Math.Abs(*(int*)(metrics + menuFont));
            family = new string((char*)(metrics + menuFont + 28));
        }
        var face = Letters.Other(family);
        var style = new TextStyle(fontSize);
        _autostart = Letters.Lay("Lancer au démarrage de Windows", style, 0, face, family);
        _quit = Letters.Lay("Quitter", style, 0, face, family);
        _autostart.ClearType = _quit.ClearType = true;
        _baseline = face.Baseline(fontSize);
        _lineHeight = face.LineHeight(fontSize);
        _row = Math.Max(22, _lineHeight);
        _width = 93 + Math.Max(_autostart.Width, _quit.Width);
        _height = 2 * _row + 11;
        int shadow = 0;
        Win32.SystemParametersInfoW(0x1024 /* SPI_GETDROPSHADOW */, 0, &shadow, 0);
        _shadow = shadow != 0;
        (Width, Height) = (_width + (_shadow ? Shadow : 0), _height + (_shadow ? Shadow : 0));
        uint c = GetSysColor(7 /* COLOR_MENUTEXT */);
        _ink = new Brush(new Color(255, (byte)c, (byte)(c >> 8), (byte)(c >> 16)));
        Say("Lancer au démarrage de Windows, Quitter");
    }

    /// <summary>0 or 1. -1: neither.</summary>
    int ItemAt(Point? place)
    {
        if (place is not { } p || p.X < 4 || p.X >= _width - 4) return -1;
        return p.Y >= 3 && p.Y < 3 + _row ? 0 : p.Y >= 8 + _row && p.Y < 8 + 2 * _row ? 1 : -1;
    }

    public bool Contains(Point p) => p.X >= 0 && p.X < Width && p.Y >= 0 && p.Y < Height;

    public override bool MouseMove(Point? place)
    {
        int hot = ItemAt(place);
        if (hot != _hot)
        {
            _hot = hot;
            InvalidateVisual();
        }
        return false;
    }

    /// <summary>The item that a click here chooses.</summary>
    public int Choose(Point place)
    {
        int item = ItemAt(place);
        if (item != 0) return item;
        Checked = !Checked;
        InvalidateVisual();
        return 0;
    }

    public override void Paint(Canvas canvas, double dpi)
    {
        double Snap(double v) => Math.Floor(v * dpi + 0.5) / dpi;
        void Box(Brush? fill, Pen? pen, double x0, double y0, double x1, double y1, double radius = 0) => canvas.Rectangle(fill, pen, x0, y0, x1 - x0, y1 - y0, radius);
        void Framed(Brush fill, Brush edge, double x0, double y0, double x1, double y1)
        {
            (x0, y0, x1, y1) = (Snap(x0), Snap(y0), Snap(x1), Snap(y1));
            Box(null, new Pen(edge, 1), x0 + 0.5, y0 + 0.5, x1 - 0.5, y1 - 0.5, -0.5); // sharp corners, which a pen would round
            Box(fill, null, x0 + 1, y0 + 1, x1 - 1, y1 - 1);
        }

        if (Slide != 0) canvas.Move(0, Slide * Height);
        canvas.Clip(0, 0, Width, Height, 0);
        if (_shadow) DrawShadow(canvas, Snap(10) - 10, Snap(_width) - _width, Snap(_height) - _height);
        Framed(Paper, Edge, 0, 0, _width, _height);
        canvas.Clip(2, 1, _width - 4, _height - 2, 0);
        Box(Paper, null, Snap(2), Snap(1), Snap(_width + 2), Snap(_height + 1));
        Box(Gutter, null, Snap(3), Snap(3), Snap(31), Snap(_height - 3), 2);
        Box(Groove, null, Snap(31), Snap(3), Snap(32), Snap(_height - 3));
        Box(Light, null, Snap(32), Snap(3), Snap(33), Snap(_height - 3));
        double line = Snap(5 + _row);
        Box(Rule, null, Snap(34), line, Snap(_width - 4), Snap(6 + _row));

        for (int i = 0; i < 2; i++)
        {
            double top = i == 0 ? 3 : 8 + _row;
            if (i == _hot) Framed(Hot, HotEdge, 4, top, _width - 4, top + _row);
            if (i == 0 && Checked)
            {
                double y = top + (_row - 22) / 2;
                Framed(Hot, HotEdge, 3.5, y, 25.5, y + 22);
                // Each half of the tick follows its side of the box.
                double left = Snap(9.5), right = Snap(19.5) - 10, up = Snap(y + 5.5), down = Snap(y + 16.5) - 11;
                var shape = canvas.Shape();
                for (int k = 0; k < Tick.Length; k += 2)
                {
                    float x = (float)(Tick[k] + (Tick[k] <= 5 ? left : right)), v = (float)(Tick[k + 1] + (Tick[k + 1] <= 5.5 ? up : down));
                    if (k == 0) shape.Start(x, v, true);
                    else shape.Line(x, v);
                }
                canvas.Draw(Glyph, null);
            }
            canvas.Text(i == 0 ? _autostart : _quit, 39, top + (_row - _lineHeight) / 2 + _baseline, _ink);
        }
        canvas.Pop();
        canvas.Pop();
        if (Slide != 0) canvas.Pop();
    }

    /// <summary>By how much the edges of the shadow move to fall on pixels. Its shades do not move.</summary>
    void DrawShadow(Canvas canvas, double moveNear, double moveRight, double moveBottom)
    {
        const double near = 2 * Shadow;
        ReadOnlySpan<double> x = [Shadow + moveNear, near + moveNear, _width + moveRight, _width + Shadow + moveRight];
        ReadOnlySpan<double> y = [Shadow + moveNear, near + moveNear, _height + moveBottom, _height + Shadow + moveBottom];
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
            {
                double w = x[column + 1] - x[column], h = y[row + 1] - y[row];
                if (row == 1 && column == 1) canvas.Rectangle(new Brush(new Color(113, 0, 0, 0)), null, x[1], y[1], w, h, 0);
                else canvas.Shade([113, 83, 42, 13, 2, 0], [0.1f, 0.3f, 0.5f, 0.7f, 0.9f, 1], x[column], y[row], w, h,
                    column == 2 ? _width : near, row == 2 ? _height : near, (column - 1) * Shadow, (row - 1) * Shadow);
            }
    }
}

sealed unsafe class MenuWindow : LayeredWindow
{
    const int Duration = 150;
    enum Effect { None, Fade, Slide }

    readonly MenuView _view;
    readonly Effect _effect;
    long _started;
    bool _closing, _fromBottom;

    public event Action<bool>? AutostartChanged;
    public event Action? QuitWanted;

    public MenuWindow(bool autostart) : this(new MenuView(autostart)) { }

    MenuWindow(MenuView view) : base(view, 0x8 | 0x80 | 0x08000000 /* TOPMOST, TOOLWINDOW, NOACTIVATE */, 0x80000000 /* WS_POPUP */, 0)
    {
        _view = view;
        int animated = 0, fades = 0;
        Win32.SystemParametersInfoW(0x1002 /* SPI_GETMENUANIMATION */, 0, &animated, 0);
        Win32.SystemParametersInfoW(0x1012 /* SPI_GETMENUFADE */, 0, &fades, 0);
        _effect = animated == 0 ? Effect.None : fades != 0 ? Effect.Fade : Effect.Slide;
    }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    /// <summary>The frame is on whole pixels, so the size goes to the nearest one.</summary>
    protected override (int Width, int Height) Measure(double scale) =>
        ((int)(Content.Width * scale + 0.5), (int)(Content.Height * scale + 0.5));

    /// <summary>Opens beside the mouse, on the side where there is room.</summary>
    public void Open(bool takeFocus)
    {
        Spot mouse;
        Win32.GetCursorPos(&mouse);
        Win32.SetWindowPos(Handle, 0, mouse.X, mouse.Y, 0, 0, 0x0001 | 0x0004 | 0x0010); // takes the scale of that screen
        double scale = Scale, w = Content.Width * scale, h = Content.Height * scale;
        var info = new Win32.MonitorInfo { Size = sizeof(Win32.MonitorInfo) };
        Win32.GetMonitorInfoW(Win32.MonitorFromPoint(mouse, 2), &info);
        // Over the taskbar the whole screen counts.
        var area = mouse.X >= info.Work.Left && mouse.X < info.Work.Right && mouse.Y >= info.Work.Top && mouse.Y < info.Work.Bottom ? info.Work : info.Monitor;

        double bestX = mouse.X, bestY = mouse.Y, best = -1;
        int mirrored = GetSystemMetrics(40 /* SM_MENUDROPALIGNMENT */) != 0 ? 1 : 0;
        for (int i = 0; i < 4 && w * h - best >= 0.01; i++)
        {
            double x = mouse.X - ((i ^ mirrored) & 1) * w, y = mouse.Y - (i >> 1) * h;
            double seen = Math.Max(0, Math.Min(x + w, area.Right) - Math.Max(x, area.Left)) * Math.Max(0, Math.Min(y + h, area.Bottom) - Math.Max(y, area.Top));
            if (seen - best <= 0.01) continue;
            (bestX, bestY, best, _fromBottom) = (x, y, seen, i > 1);
        }
        if (bestX + w > area.Right) bestX = area.Right - w;
        else if (bestX < area.Left) bestX = area.Left;
        if (bestY + h > area.Bottom) bestY = area.Bottom - h;
        else if (bestY < area.Top) bestY = area.Top;
        Taskbar.Move(Handle, (int)Math.Floor(bestX + 0.5), (int)Math.Floor(bestY + 0.5));

        Animate();
        Show(true);
        if (takeFocus) Win32.SetForegroundWindow(Handle);
        Win32.SetCapture(Handle);
    }

    void Animate()
    {
        if (_effect == Effect.None || (_closing && _effect == Effect.Slide))
        {
            if (_closing) Close();
            return;
        }
        _started = Environment.TickCount64;
        Step();
        Win32.SetTimer(Handle, 1, 10, 0);
    }

    void Step()
    {
        double part = Math.Clamp((Environment.TickCount64 - _started) / (double)Duration, 0, 1);
        if (part == 1)
        {
            Win32.KillTimer(Handle, 1);
            if (_closing)
            {
                Close();
                return;
            }
        }
        if (_effect == Effect.Fade)
        {
            Opacity = (byte)Math.Round(255 * (_closing ? 1 - part : part));
            Present();
        }
        else
        {
            _view.Slide = (1 - part) * (_fromBottom ? 1 : -1);
            Redraw();
        }
    }

    /// <summary>Disappears as it came.</summary>
    public void Leave()
    {
        if (_closing || IsClosed) return;
        _closing = true;
        Win32.ReleaseCapture();
        Animate();
    }

    protected override nint? Receive(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Win32.MouseActivate:
                return 3; // MA_NOACTIVATE
            case Win32.Timer:
                Step();
                return 0;
            case Win32.Activate when (short)w == 0:
            case Win32.CaptureChanged when l != Handle:
            case Win32.KeyDown when w == 0x1B:
                Leave();
                return 0;
            case Win32.MouseMove when _closing:
                return 0;
            case Win32.LeftDown or Win32.RightDown:
                if (!_view.Contains(PlaceOf(l))) Leave();
                return 0;
            case Win32.LeftUp or Win32.RightUp when !_closing:
                int item = _view.Choose(PlaceOf(l));
                if (item < 0) return 0;
                Leave();
                if (item == 0) AutostartChanged?.Invoke(_view.Checked);
                else QuitWanted?.Invoke();
                return 0;
            default:
                return base.Receive(message, w, l);
        }
    }
}
