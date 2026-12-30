using System.Runtime.InteropServices;

namespace TaskbarStats.Mac;

/// <summary>Windows, screens and icons of macOS. Its coordinates are points, from the bottom left corner of the main screen.</summary>
internal static unsafe class Cocoa
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)] public struct Area { public double X, Y, Width, Height; public readonly double Top => Y + Height; }
    [StructLayout(LayoutKind.Sequential)] private struct Spot { public double X, Y; }

    [DllImport(ObjC)] private static extern nint objc_getClass(string name);
    [DllImport(ObjC)] private static extern nint sel_registerName(string name);
    [DllImport(ObjC)] public static extern nint objc_autoreleasePoolPush();
    [DllImport(ObjC)] public static extern void objc_autoreleasePoolPop(nint pool);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint o, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint o, nint selector, nint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint o, nint selector, nint a, nint b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint o, nint selector, nint a, nint b, nint c);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern byte SendBool(nint o, nint selector, nint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint SendSpot(nint o, nint selector, Spot a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern Area GetArea(nint o, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")] private static extern void GetArea(out Area area, nint o, nint selector);

    public static nint Class(string name) => objc_getClass(name);
    public static nint Call(nint o, string selector) => Send(o, sel_registerName(selector));
    public static nint Call(nint o, string selector, nint a) => Send(o, sel_registerName(selector), a);
    public static nint Call(nint o, string selector, nint a, nint b) => Send(o, sel_registerName(selector), a, b);
    public static nint Call(nint o, string selector, nint a, nint b, nint c) => Send(o, sel_registerName(selector), a, b, c);

    private static Area AreaOf(nint o, string selector)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return GetArea(o, sel_registerName(selector));
        GetArea(out var area, o, sel_registerName(selector)); // Intel returns big structures through another function
        return area;
    }

    public static string? Text(nint s) => s == 0 ? null : Marshal.PtrToStringUTF8(Call(s, "UTF8String"));

    // ---- screens ----

    /// <summary>The screen of the strip, and the height that the camera takes at its top: 0 when it is outside the screen.</summary>
    public static (Area Screen, Area Free, double Camera)? StripScreen()
    {
        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint screens = Call(Class("NSScreen"), "screens");
            (Area, Area, double)? main = null;
            for (nint i = 0; i < Call(screens, "count"); i++)
            {
                nint screen = Call(screens, "objectAtIndex:", i);
                Area whole = AreaOf(screen, "frame"), free = AreaOf(screen, "visibleFrame");
                main ??= (whole, free, 0);
                // NSEdgeInsets has the same shape: top, left, bottom, right.
                double camera = SendBool(screen, sel_registerName("respondsToSelector:"), sel_registerName("safeAreaInsets")) != 0 ? AreaOf(screen, "safeAreaInsets").X : 0;
                if (camera > 0) return (whole, free, camera);
            }
            return main;
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    // ---- windows ----

    public static void MoveTopLeft(nint window, double x, double top) => SendSpot(window, sel_registerName("setFrameTopLeftPoint:"), new Spot { X = x, Y = top });

    /// <summary>On every desktop, and out of the way of films and games in full screen.</summary>
    public static void MakeStrip(nint window)
    {
        Call(window, "setCollectionBehavior:", 1 | 1 << 4 | 1 << 6 | 1 << 9 /* all spaces, stationary, out of the window cycle, not over full screen */);
        Call(window, "setHasShadow:", 0);
        Call(window, "setLevel:", 25 /* NSStatusWindowLevel: over the menu bar, under its open menus */);
    }

    // ---- mouse ----

    [StructLayout(LayoutKind.Sequential)]
    private struct Block { public nint Kind; public int Flags, Reserved; public delegate* unmanaged<nint, nint, void> Run; public ulong* Description; }

    private static Action? _clickedElsewhere;

    /// <summary>Calls back for each click that goes to another app. The focus is no sign of it: macOS can leave it to the other app all along.</summary>
    public static void WatchClicks(Action elsewhere)
    {
        bool first = _clickedElsewhere is null;
        _clickedElsewhere = elsewhere;
        if (!first) return;
        // A block of Objective-C, as the compiler lays out one without variables. It lives as long as the app.
        var block = (Block*)NativeMemory.AllocZeroed((nuint)sizeof(Block));
        var description = (ulong*)NativeMemory.AllocZeroed(2 * sizeof(ulong));
        description[1] = (ulong)sizeof(Block);
        *block = new Block { Kind = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock"), Flags = 1 << 28, Run = &Clicked, Description = description };
        const nint leftDown = 1 << 1, rightDown = 1 << 3;
        Call(Call(Class("NSEvent"), "addGlobalMonitorForEventsMatchingMask:handler:", leftDown | rightDown, (nint)block), "retain");
    }

    [UnmanagedCallersOnly]
    private static void Clicked(nint block, nint e) => Avalonia.Threading.Dispatcher.UIThread.Post(() => _clickedElsewhere?.Invoke());

    // ---- files ----

    /// <summary>Free space as the Finder counts it, with what macOS can make free on its own.</summary>
    public static double FreeSpace()
    {
        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint url = Call(Class("NSURL"), "fileURLWithPath:", Native.Key("/")), value = 0;
            Call(url, "getResourceValue:forKey:error:", (nint)(&value), Native.Key("NSURLVolumeAvailableCapacityForImportantUsageKey"), 0);
            return value == 0 ? 0 : Call(value, "longLongValue");
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    /// <summary>The icon of a file or an application, as a picture of 64 pixels.</summary>
    public static byte[]? Icon(string path)
    {
        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint text;
            fixed (byte* p = System.Text.Encoding.UTF8.GetBytes(path + "\0")) text = Call(Class("NSString"), "stringWithUTF8String:", (nint)p);
            nint icon = Call(Call(Class("NSWorkspace"), "sharedWorkspace"), "iconForFile:", text);
            if (icon == 0) return null;
            var size = new Area { Width = 32, Height = 32 };
            nint image = Call(icon, "CGImageForProposedRect:context:hints:", (nint)(&size), 0, 0);
            if (image == 0) return null;
            nint bitmap = Call(Call(Call(Class("NSBitmapImageRep"), "alloc"), "initWithCGImage:", image), "autorelease");
            nint png = Call(bitmap, "representationUsingType:properties:", 4 /* PNG */, Call(Class("NSDictionary"), "dictionary"));
            return Native.Data(png);
        }
        finally { objc_autoreleasePoolPop(pool); }
    }
}

internal static class AppIcon
{
    public static Stream? Read(string path)
    {
        // The parts of an application show the icon of the whole.
        int app = path.IndexOf(".app/", StringComparison.Ordinal);
        return Cocoa.Icon(app < 0 ? path : path[..(app + 4)]) is { Length: > 0 } png ? new MemoryStream(png) : null;
    }
}
