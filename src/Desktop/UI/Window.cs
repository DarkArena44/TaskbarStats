using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TaskbarStats.Mac;

namespace TaskbarStats.UI;

/// <summary>A window without frame that shows one view. Sizes and places are in points of macOS.</summary>
public abstract unsafe class PlainWindow
{
    static readonly List<PlainWindow> All = [];
    static readonly nint WindowClass = Cocoa.Subclass("TaskbarStatsWindow", "NSWindow",
        ("canBecomeKeyWindow", (nint)(delegate* unmanaged<nint, nint, byte>)&Yes, "c@:"),
        ("canBecomeMainWindow", (nint)(delegate* unmanaged<nint, nint, byte>)&Yes, "c@:"));
    static readonly nint ViewClass = Cocoa.Subclass("TaskbarStatsView", "NSView",
        ("acceptsFirstResponder", (nint)(delegate* unmanaged<nint, nint, byte>)&Yes, "c@:"),
        ("acceptsFirstMouse:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&YesTo, "c@:@"),
        ("isAccessibilityElement", (nint)(delegate* unmanaged<nint, nint, byte>)&Yes, "c@:"),
        ("accessibilityRole", (nint)(delegate* unmanaged<nint, nint, nint>)&Role, "@@:"),
        ("accessibilityLabel", (nint)(delegate* unmanaged<nint, nint, nint>)&Label, "@@:"),
        ("mouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&LeftDown, "v@:@"),
        ("mouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&LeftUp, "v@:@"),
        ("rightMouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Ignore, "v@:@"),
        ("rightMouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&RightUp, "v@:@"),
        ("mouseMoved:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@"),
        ("mouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@"),
        ("rightMouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@"),
        ("mouseEntered:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Entered, "v@:@"),
        ("mouseExited:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Exited, "v@:@"),
        ("scrollWheel:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Scrolled, "v@:@"),
        ("keyDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&KeyDown, "v@:@"),
        ("resetCursorRects", (nint)(delegate* unmanaged<nint, nint, void>)&SetCursors, "v@:"),
        ("viewDidChangeBackingProperties", (nint)(delegate* unmanaged<nint, nint, void>)&ScreenChanged, "v@:"),
        ("windowDidResignKey:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&LostFocus, "v@:@"));

    readonly Canvas _canvas = new();
    readonly nint _view, _layer;
    readonly Pixels?[] _pixels = new Pixels?[2];
    int _shown;
    double _width, _height;
    bool _dirty = true, _hand;

    protected nint Handle { get; private set; }
    protected View Content { get; }
    public bool IsClosed => Handle == 0;
    public bool IsClosing { get; private set; }
    public event Action? Closed;

    protected PlainWindow(View view)
    {
        Content = view;
        nint pool = Cocoa.objc_autoreleasePoolPush();
        Handle = Cocoa.Call(Cocoa.Call(WindowClass, "alloc"), "initWithContentRect:styleMask:backing:defer:", new Cocoa.Area { Width = 1, Height = 1 }, 0 /* borderless */, 2 /* buffered */, false);
        Cocoa.Call(Handle, "setReleasedWhenClosed:", 0);
        Cocoa.Call(Handle, "setTitle:", Cocoa.String("TaskbarStats"));
        Cocoa.Call(Handle, "setOpaque:", 0);
        Cocoa.Call(Handle, "setBackgroundColor:", Cocoa.Call(Cocoa.Class("NSColor"), "clearColor"));
        Cocoa.Call(Handle, "setHasShadow:", 0);
        Cocoa.Call(Handle, "setLevel:", 3 /* floating */);
        _view = Cocoa.Call(Cocoa.Call(ViewClass, "alloc"), "init");
        _layer = Cocoa.Call(Cocoa.Class("CALayer"), "layer");
        Cocoa.Call(_layer, "setContentsGravity:", Native.Key("topLeft"));
        Cocoa.Call(_view, "setLayer:", _layer);
        Cocoa.Call(_view, "setWantsLayer:", 1);
        All.Add(this);
        Cocoa.Call(Handle, "setContentView:", _view);
        Cocoa.Call(Handle, "setDelegate:", _view);
        const nint always = 0x80, moves = 0x02, entered = 0x01, visible = 0x200, dragged = 0x400;
        nint area = Cocoa.Call(Cocoa.Call(Cocoa.Class("NSTrackingArea"), "alloc"), "initWithRect:options:owner:userInfo:", default(Cocoa.Area), always | moves | entered | visible | dragged, _view, 0);
        Cocoa.Call(_view, "addTrackingArea:", area);
        Cocoa.Call(area, "release");
        Cocoa.objc_autoreleasePoolPop(pool);
        view.Changed += Redraw;
    }

    protected void Redraw() => _dirty = true;

    /// <summary>Gives the window its size and its place, by calling Move.</summary>
    protected abstract void Place();

    protected void Move(double left, double top)
    {
        (_width, _height) = (Content.Width, Content.Height);
        var now = Cocoa.AreaOf(Handle, "frame");
        var next = new Cocoa.Area { X = left, Y = top - _height, Width = _width, Height = _height };
        if (now.X != next.X || now.Y != next.Y || now.Width != next.Width || now.Height != next.Height) Cocoa.Call(Handle, "setFrame:display:", next, 0);
    }

    protected void Show(bool takeFocus)
    {
        Paint();
        Cocoa.Call(Handle, "orderFront:", 0);
        if (!takeFocus) return;
        Cocoa.Call(Handle, "makeKeyAndOrderFront:", 0);
        Cocoa.Call(Handle, "makeFirstResponder:", _view);
        Ui.Activate();
    }

    public void Close()
    {
        if (IsClosed || IsClosing) return;
        IsClosing = true;
        All.Remove(this);
        Cocoa.Call(Handle, "setDelegate:", 0);
        Cocoa.Call(Handle, "close");
        // Not before macOS has ended the event that closes it.
        Cocoa.Call(_view, "autorelease");
        Cocoa.Call(Handle, "autorelease");
        Handle = 0;
        foreach (var pixels in _pixels) pixels?.Dispose();
        _canvas.Dispose();
        Closed?.Invoke();
    }

    // ---- drawing ----

    public static void PaintAll()
    {
        for (int i = All.Count - 1; i >= 0; i--)
            if (i < All.Count && All[i] is { _dirty: true } window) Ui.Guard(window.Paint);
    }

    /// <summary>Behind the content.</summary>
    protected virtual void PaintBackdrop(Canvas canvas, double dpi) { }

    void Paint()
    {
        _dirty = false;
        nint pool = Cocoa.objc_autoreleasePoolPush();
        try
        {
            double scale = Cocoa.Number(Handle, "backingScaleFactor");
            Content.Unit = 1 / scale;
            if (Content.Width != _width || Content.Height != _height) Place();
            int width = (int)Math.Ceiling(Content.Width * scale), height = (int)Math.Ceiling(Content.Height * scale);
            if (width <= 0 || height <= 0) return;

            // The picture on the screen stays as it is until the next one is ready.
            int next = 1 - _shown;
            if (_pixels[next] is not { } pixels || pixels.Width != width || pixels.Height != height)
            {
                _pixels[next]?.Dispose();
                _pixels[next] = pixels = new Pixels(width, height);
            }
            uint* p = pixels.Lock();
            Unsafe.InitBlockUnaligned(p, 0, (uint)(pixels.RowBytes * height));
            _canvas.Begin(p, width, height, scale, pixels.RowBytes);
            try
            {
                PaintBackdrop(_canvas, scale);
                Content.Paint(_canvas, scale);
            }
            finally
            {
                _canvas.End();
                pixels.Unlock();
            }
            nint transaction = Cocoa.Class("CATransaction");
            Cocoa.Call(transaction, "begin");
            Cocoa.Call(transaction, "setDisableActions:", 1);
            Cocoa.Set(_layer, "setContentsScale:", scale);
            Cocoa.Call(_layer, "setContents:", pixels.Handle);
            Cocoa.Call(transaction, "commit");
            _shown = next;
        }
        finally { Cocoa.objc_autoreleasePoolPop(pool); }
    }

    // ---- what the window receives ----

    /// <summary>"menu": with the right button, or the control key.</summary>
    protected virtual void OnMouseUp(Point place, bool left, bool menu)
    {
        if (left) Content.MouseUp(place);
    }

    protected virtual void OnMouseDown(Point place) => Content.MouseDown(place);

    /// <summary>In points of the content.</summary>
    protected virtual void OnScroll(double down) { }

    protected virtual void OnKey(int code) { }

    protected virtual void OnLostFocus() { }

    void OnMouseMove(Point? place)
    {
        bool hand = Content.MouseMove(place) && place is not null;
        if (hand == _hand) return;
        _hand = hand;
        Cocoa.Call(Cursor, "set");
        if (Handle != 0) Cocoa.Call(Handle, "invalidateCursorRectsForView:", _view);
    }

    nint Cursor => Cocoa.Call(Cocoa.Class("NSCursor"), _hand ? "pointingHandCursor" : "arrowCursor");

    Point PlaceOf(Cocoa.Spot spot) => new(spot.X, Cocoa.AreaOf(Handle, "frame").Height - spot.Y);

    Point PlaceOf(nint e) => PlaceOf(Cocoa.SpotOf(e, "locationInWindow"));

    static void With(nint view, Action<PlainWindow> action)
    {
        try
        {
            foreach (var window in All)
                if (window._view == view)
                {
                    action(window);
                    return;
                }
        }
        catch (Exception e) { Trace.WriteLine(e); }
    }

    [UnmanagedCallersOnly] static byte Yes(nint o, nint selector) => 1;
    [UnmanagedCallersOnly] static byte YesTo(nint o, nint selector, nint e) => 1;
    [UnmanagedCallersOnly] static void Ignore(nint o, nint selector, nint e) { }
    [UnmanagedCallersOnly] static nint Role(nint o, nint selector) => Native.Key("AXGroup");

    [UnmanagedCallersOnly]
    static nint Label(nint o, nint selector)
    {
        string label = "";
        With(o, w => label = w.Content.Description);
        return Cocoa.String(label);
    }

    static bool WithControl(nint e) => (Cocoa.Call(e, "modifierFlags") & 1 << 18) != 0;

    [UnmanagedCallersOnly] static void LeftDown(nint o, nint selector, nint e) => With(o, w => w.OnMouseDown(w.PlaceOf(e)));
    [UnmanagedCallersOnly] static void LeftUp(nint o, nint selector, nint e) => With(o, w => w.OnMouseUp(w.PlaceOf(e), true, WithControl(e)));
    [UnmanagedCallersOnly] static void RightUp(nint o, nint selector, nint e) => With(o, w => w.OnMouseUp(w.PlaceOf(e), false, true));
    [UnmanagedCallersOnly] static void Moved(nint o, nint selector, nint e) => With(o, w => w.OnMouseMove(w.PlaceOf(e)));
    [UnmanagedCallersOnly] static void Exited(nint o, nint selector, nint e) => With(o, w => w.OnMouseMove(null));

    [UnmanagedCallersOnly]
    static void Entered(nint o, nint selector, nint e) => With(o, w =>
    {
        // macOS may say so while the mouse is elsewhere.
        var place = w.PlaceOf(Cocoa.SpotOf(w.Handle, "mouseLocationOutsideOfEventStream"));
        if (place.X >= 0 && place.Y >= 0 && place.X < w._width && place.Y <= w._height) w.OnMouseMove(place);
    });

    [UnmanagedCallersOnly]
    static void Scrolled(nint o, nint selector, nint e) => With(o, w =>
    {
        double lines = Cocoa.Number(e, "scrollingDeltaY") / ((byte)Cocoa.Call(e, "hasPreciseScrollingDeltas") != 0 ? 50 : 5);
        if (lines != 0) w.OnScroll(-lines * 96);
    });

    [UnmanagedCallersOnly] static void KeyDown(nint o, nint selector, nint e) => With(o, w => w.OnKey((ushort)Cocoa.Call(e, "keyCode")));
    [UnmanagedCallersOnly] static void ScreenChanged(nint o, nint selector) => With(o, w => w.Redraw());
    [UnmanagedCallersOnly] static void LostFocus(nint o, nint selector, nint notification) => With(o, w => w.OnLostFocus());

    [UnmanagedCallersOnly]
    static void SetCursors(nint o, nint selector) => With(o, w => Cocoa.Call(o, "addCursorRect:cursor:", new Cocoa.Area { Width = w._width, Height = w._height }, w.Cursor));
}

/// <summary>Pixels that the app writes and the screen reads, without a copy.</summary>
sealed unsafe class Pixels : IDisposable
{
    const string Lib = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    [DllImport(Lib)] static extern nint IOSurfaceCreate(nint properties);
    [DllImport(Lib)] static extern int IOSurfaceLock(nint surface, uint options, uint* seed);
    [DllImport(Lib)] static extern int IOSurfaceUnlock(nint surface, uint options, uint* seed);
    [DllImport(Lib)] static extern uint* IOSurfaceGetBaseAddress(nint surface);
    [DllImport(Lib)] static extern nint IOSurfaceGetBytesPerRow(nint surface);

    public readonly int Width, Height, RowBytes;
    public nint Handle { get; private set; }

    public Pixels(int width, int height)
    {
        nint properties = Native.Numbers(("IOSurfaceWidth", width), ("IOSurfaceHeight", height), ("IOSurfaceBytesPerElement", 4), ("IOSurfacePixelFormat", 'B' << 24 | 'G' << 16 | 'R' << 8 | 'A'));
        Handle = IOSurfaceCreate(properties);
        Native.CFRelease(properties);
        if (Handle == 0) throw new InvalidOperationException($"No surface of {width} x {height}");
        (Width, Height, RowBytes) = (width, height, (int)IOSurfaceGetBytesPerRow(Handle));
    }

    public uint* Lock()
    {
        _ = IOSurfaceLock(Handle, 0, null);
        return IOSurfaceGetBaseAddress(Handle);
    }

    public void Unlock() => _ = IOSurfaceUnlock(Handle, 0, null);

    public void Dispose()
    {
        if (Handle != 0) Native.CFRelease(Handle);
        Handle = 0;
    }
}
