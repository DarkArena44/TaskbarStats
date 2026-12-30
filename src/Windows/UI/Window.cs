using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

/// <summary>The thread of the windows.</summary>
static unsafe class Ui
{
    static readonly ConcurrentQueue<Action> Work = new();
    static bool _stop;

    /// <summary>Never shown. It receives the timers and the work of other threads, and owns the panels.</summary>
    public static readonly Hidden Root = new();

    public sealed class Hidden : Window
    {
        public event Action? Tick;

        public Hidden() : base(0, 0, 0) { }

        protected override nint? Receive(uint message, nint w, nint l)
        {
            if (message == Win32.Timer) Tick?.Invoke();
            else if (message == Win32.App)
                while (Work.TryDequeue(out var action)) Guard(action);
            else return null;
            return 0;
        }
    }

    public static void Post(Action action)
    {
        Work.Enqueue(action);
        Win32.PostMessageW(Root.Handle, Win32.App, 0, 0);
    }

    public static void Stop() => _stop = true;

    public static void Run()
    {
        Win32.Message m;
        while (!_stop)
        {
            while (!_stop && Win32.PeekMessageW(&m, 0, 0, 0, 1) != 0)
            {
                Win32.TranslateMessage(&m);
                Win32.DispatchMessageW(&m);
            }
            if (_stop) break;
            Guard(LayeredWindow.PaintAll);
            Win32.WaitMessage();
        }
    }

    /// <summary>A strip that runs all day must survive one bad redraw: the next one is a second away.</summary>
    public static void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { Debug.WriteLine(e); }
    }
}

public abstract unsafe class Window
{
    const string ClassName = "TaskbarStats";
    static readonly Dictionary<nint, Window> Windows = [];
    static Window? _creating;

    public nint Handle { get; private set; }
    public bool IsClosed => Handle == 0;
    public bool IsClosing { get; private set; }
    public event Action? Closed;

    static Window()
    {
        fixed (char* name = ClassName)
        {
            var c = new Win32.WindowClass { Size = sizeof(Win32.WindowClass), Procedure = &Procedure, Instance = Win32.GetModuleHandleW(0), Name = name };
            Win32.RegisterClassExW(&c);
        }
    }

    protected Window(uint extended, uint style, nint owner)
    {
        _creating = this;
        nint handle = Win32.CreateWindowExW(extended, ClassName, "TaskbarStats", style, 0, 0, 0, 0, owner, 0, Win32.GetModuleHandleW(0), 0);
        _creating = null;
        if (handle == 0) throw new InvalidOperationException("CreateWindowEx failed");
    }

    public void Close()
    {
        if (IsClosed || IsClosing) return;
        IsClosing = true;
        Win32.DestroyWindow(Handle);
    }

    /// <summary>Null: Windows does what it usually does.</summary>
    protected abstract nint? Receive(uint message, nint w, nint l);

    protected virtual void OnClosed() => Closed?.Invoke();

    [UnmanagedCallersOnly]
    static nint Procedure(nint handle, uint message, nint w, nint l)
    {
        try
        {
            if (_creating is { } created)
            {
                Windows[handle] = created;
                created.Handle = handle;
                _creating = null;
            }
            if (Windows.TryGetValue(handle, out var window))
            {
                if (window.Receive(message, w, l) is { } result) return result;
                if (message == Win32.Destroy)
                {
                    Windows.Remove(handle);
                    window.Handle = 0;
                    window.OnClosed();
                }
            }
        }
        catch (Exception e) { Debug.WriteLine(e); }
        return Win32.DefWindowProcW(handle, message, w, l);
    }
}

/// <summary>A window without a frame, whose pixels have their own transparency.</summary>
public abstract unsafe class LayeredWindow : Window
{
    static readonly List<LayeredWindow> All = [];
    static readonly nint Hand = Win32.LoadCursorW(0, 32649), Arrow = Win32.LoadCursorW(0, 32512);

    readonly Canvas _canvas = new();
    nint _dc, _bitmap;
    void* _pixels;
    int _bitmapWidth, _bitmapHeight;
    bool _dirty = true, _tracked, _hand, _spoken;
    string _said = "";

    protected View Content { get; }
    /// <summary>In pixels.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }
    public double Scale => Taskbar.Scale(Handle);
    public bool IsVisible { get; private set; }
    /// <summary>0 to 255.</summary>
    protected byte Opacity { get; set; } = 255;

    protected LayeredWindow(View view, uint extended, uint style, nint owner) : base(extended | 0x80000 /* WS_EX_LAYERED */, style, owner)
    {
        Content = view;
        view.Changed += Redraw;
        All.Add(this);
    }

    public void Redraw() => _dirty = true;

    public static void PaintAll()
    {
        for (int i = All.Count - 1; i >= 0; i--)
            if (All[i]._dirty) All[i].Paint();
    }

    /// <summary>Space above the content, in the units of the content.</summary>
    protected double Above { get; set; }

    /// <summary>Pixels are not divided: a part of one counts as one.</summary>
    protected virtual (int Width, int Height) Measure(double scale) =>
        ((int)Math.Ceiling(Content.Width * scale), (int)Math.Ceiling(Content.Height * scale));

    protected void Resize() => (Width, Height) = Measure(Scale);

    protected void Paint()
    {
        _dirty = false;
        if (IsClosed) return;
        Resize();
        if (Width <= 0 || Height <= 0) return;
        if (Width != _bitmapWidth || Height != _bitmapHeight)
        {
            Free();
            _dc = Win32.CreateCompatibleDC(0);
            var header = new Win32.BitmapHeader { Size = sizeof(Win32.BitmapHeader), Width = Width, Height = -Height, Planes = 1, Bits = 32 };
            void* pixels;
            _bitmap = Win32.CreateDIBSection(0, &header, 0, &pixels, 0, 0);
            if (_bitmap == 0) return;
            Win32.SelectObject(_dc, _bitmap);
            _pixels = pixels;
            (_bitmapWidth, _bitmapHeight) = (Width, Height);
        }
        else NativeMemory.Clear(_pixels, (nuint)Width * (nuint)Height * 4);

        double scale = Scale;
        _canvas.Begin((uint*)_pixels, Width, Height, scale);
        if (Above > 0) _canvas.Move(0, Above);
        Content.Paint(_canvas, scale);
        Present();
        if (_spoken) Speak();
        if (_tracked) Point();
    }

    protected void Present()
    {
        if (_bitmap == 0) return;
        Spot size = new(Width, Height), from = default;
        uint blend = (uint)Opacity << 16 | 1 << 24; // AC_SRC_OVER, AC_SRC_ALPHA
        Win32.UpdateLayeredWindow(Handle, 0, null, &size, _dc, &from, 0, &blend, 2);
    }

    public void Show(bool visible, bool activate = false)
    {
        if (visible == IsVisible) return;
        IsVisible = visible;
        if (visible && _dirty) Paint();
        Win32.ShowWindow(Handle, !visible ? 0 : activate ? 5 : 4 /* SW_SHOWNOACTIVATE */);
    }

    protected override void OnClosed()
    {
        All.Remove(this);
        Content.Changed -= Redraw;
        _canvas.Dispose();
        Free();
        IsVisible = false;
        base.OnClosed();
    }

    void Free()
    {
        if (_dc != 0) Win32.DeleteDC(_dc);
        if (_bitmap != 0) Win32.DeleteObject(_bitmap);
        _dc = _bitmap = 0;
        _bitmapWidth = _bitmapHeight = 0;
    }

    protected Point PlaceOf(nint l)
    {
        double scale = Scale;
        return new Point((short)l / scale, (short)(l >> 16) / scale);
    }

    /// <summary>What is under the mouse can change without a move.</summary>
    void Point()
    {
        Spot p;
        Bounds b;
        Win32.GetCursorPos(&p);
        Win32.GetWindowRect(Handle, &b);
        double scale = Scale;
        _hand = Content.MouseMove(new Point((p.X - b.Left) / scale, (p.Y - b.Top) / scale));
    }

    protected override nint? Receive(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Win32.MouseMove:
                if (!_tracked)
                {
                    var t = new Win32.TrackMouse { Size = sizeof(Win32.TrackMouse), Flags = 2 /* TME_LEAVE */, Window = Handle };
                    _tracked = Win32.TrackMouseEvent(&t) != 0;
                }
                _hand = Content.MouseMove(PlaceOf(l));
                Win32.SetCursor(_hand ? Hand : Arrow);
                return 0;
            case Win32.MouseLeave:
                _tracked = false;
                Content.MouseMove(null);
                return 0;
            case Win32.SetCursorShape:
                if ((short)l != 1 /* HTCLIENT */) return null;
                Win32.SetCursor(_hand ? Hand : Arrow);
                return 1;
            case Win32.LeftDown:
                Content.MouseDown(PlaceOf(l));
                return 0;
            case Win32.LeftUp:
                Content.MouseUp(PlaceOf(l));
                return 0;
            case Win32.DpiChanged:
                Redraw();
                return 0;
            case Win32.GetObject when (int)l is -4 or -25: // OBJID_CLIENT, UiaRootObjectId
                _spoken = true;
                Speak();
                return null;
            default:
                return null;
        }
    }

    static nint _names;

    /// <summary>Gives screen readers the name of the window. Only once one has asked.</summary>
    void Speak()
    {
        if (_said == Content.Description) return;
        if (_names == 0)
        {
            Guid id = new("b5f8350b-0548-48b1-a6ee-88bd00b4a5e7"), type = new("6e26e776-04f0-495d-80e4-3330352e3169");
            nint names;
            Win32.CoInitializeEx(0, 2); // apartment of this thread
            if (Win32.CoCreateInstance(&id, 0, 1, &type, &names) < 0) return;
            _names = names;
        }
        _said = Content.Description;
        fixed (char* text = _said)
            ((delegate* unmanaged<nint, nint, uint, uint, Guid, char*, int>)Com.Method(_names, 7))
                (_names, Handle, 0xFFFFFFFC, 0, new Guid("608d3df8-8128-4aa7-a428-f55e49267291"), text);
    }
}
