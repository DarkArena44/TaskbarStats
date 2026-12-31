using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TaskbarStats.Mac;

namespace TaskbarStats.UI;

/// <summary>The thread of the windows.</summary>
static unsafe class Ui
{
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", System = "/usr/lib/libSystem.B.dylib";
    [DllImport(CoreFoundation)] static extern nint CFRunLoopGetMain();
    [DllImport(CoreFoundation)] static extern double CFAbsoluteTimeGetCurrent();
    [DllImport(CoreFoundation)] static extern nint CFRunLoopTimerCreate(nint allocator, double first, double interval, nuint flags, nint order, delegate* unmanaged<nint, nint, void> run, nint context);
    [DllImport(CoreFoundation)] static extern void CFRunLoopTimerSetTolerance(nint timer, double tolerance);
    [DllImport(CoreFoundation)] static extern void CFRunLoopTimerSetNextFireDate(nint timer, double date);
    [DllImport(CoreFoundation)] static extern void CFRunLoopAddTimer(nint loop, nint timer, nint mode);
    [DllImport(CoreFoundation)] static extern nint CFRunLoopObserverCreate(nint allocator, nuint activities, byte repeats, nint order, delegate* unmanaged<nint, nuint, nint, void> run, nint context);
    [DllImport(CoreFoundation)] static extern void CFRunLoopAddObserver(nint loop, nint observer, nint mode);
    [DllImport(System)] static extern void dispatch_async_f(nint queue, nint context, delegate* unmanaged<nint, void> run);

    static readonly ConcurrentQueue<Action> Work = new();
    static readonly nint MainQueue = NativeLibrary.GetExport(NativeLibrary.Load(System), "_dispatch_main_q");
    static readonly nint Modes = *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(CoreFoundation), "kCFRunLoopCommonModes");
    static nint _app, _timer;
    static Action? _tick;

    /// <summary>For the other threads.</summary>
    public static void Post(Action action)
    {
        Work.Enqueue(action);
        dispatch_async_f(MainQueue, 0, &DoWork);
    }

    /// <summary>An app without a place in the Dock.</summary>
    public static void Start()
    {
        // The classes of the windows are in a library that only this app asks for.
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        NativeLibrary.Load("/System/Library/Frameworks/QuartzCore.framework/QuartzCore");
        _app = Cocoa.Call(Cocoa.Class("NSApplication"), "sharedApplication");
        Cocoa.Call(_app, "setActivationPolicy:", 1 /* accessory */);
    }

    /// <summary>Takes the keyboard.</summary>
    public static void Activate() => Cocoa.Call(_app, "activateIgnoringOtherApps:", 1);

    /// <summary>Until the process ends. "tick" is called every so many seconds.</summary>
    public static void Run(Action tick, double seconds)
    {
        _tick = tick;
        nint timer = _timer = CFRunLoopTimerCreate(0, CFAbsoluteTimeGetCurrent() + seconds, seconds, 0, 0, &Tick, 0);
        CFRunLoopTimerSetTolerance(timer, seconds / 10);
        CFRunLoopAddTimer(CFRunLoopGetMain(), timer, Modes);
        // All that changed is drawn once, before the loop sleeps and before Core Animation sends the pictures.
        nint observer = CFRunLoopObserverCreate(0, 1 << 5 /* before waiting */, 1, 0, &Paint, 0);
        CFRunLoopAddObserver(CFRunLoopGetMain(), observer, Modes);
        Cocoa.Call(_app, "run");
    }

    /// <summary>The next call of "tick" comes after this time, and the others follow as usual.</summary>
    public static void Wait(double seconds)
    {
        if (_timer != 0) CFRunLoopTimerSetNextFireDate(_timer, CFAbsoluteTimeGetCurrent() + seconds);
    }

    [UnmanagedCallersOnly] static void Tick(nint timer, nint context) => Pooled(_tick!);

    [UnmanagedCallersOnly] static void Paint(nint observer, nuint activity, nint context) => PlainWindow.PaintAll();

    [UnmanagedCallersOnly]
    static void DoWork(nint context)
    {
        while (Work.TryDequeue(out var action)) Pooled(action);
    }

    static void Pooled(Action action)
    {
        nint pool = Cocoa.objc_autoreleasePoolPush();
        Guard(action);
        Cocoa.objc_autoreleasePoolPop(pool);
    }

    /// <summary>A strip that runs all day must survive one bad redraw: the next one is a second away.</summary>
    public static void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { Trace.WriteLine(e); }
    }
}
