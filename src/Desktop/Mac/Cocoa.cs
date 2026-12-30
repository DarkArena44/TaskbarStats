using System.Runtime.InteropServices;

namespace TaskbarStats.Mac;

/// <summary>Windows, screens and icons of macOS. Its coordinates are points, from the bottom left corner of the main screen.</summary>
internal static unsafe class Cocoa
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib", CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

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
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint SendNumber(nint o, nint selector, double a);
    [DllImport(CoreGraphics)] private static extern nint CGWindowListCopyWindowInfo(uint options, uint window);
    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CGRectMakeWithDictionaryRepresentation(nint dictionary, out Area area);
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

    /// <summary>The top of a screen: "Camera" is the height that the camera takes, 0 when it is outside the screen, and "Menu" the height of the menu bar, 0 while it is hidden.</summary>
    public readonly record struct Place(Area Screen, Area Free, double Camera, double Menu);

    /// <summary>One for each screen, the main one first.</summary>
    public static List<Place> Places()
    {
        var places = new List<Place>();
        nint pool = objc_autoreleasePoolPush(), windows = CGWindowListCopyWindowInfo(1 /* on screen */, 0);
        try
        {
            nint screens = Call(Class("NSScreen"), "screens");
            for (nint i = 0; i < Call(screens, "count"); i++)
            {
                nint screen = Call(screens, "objectAtIndex:", i);
                Area whole = AreaOf(screen, "frame"), free = AreaOf(screen, "visibleFrame");
                // NSEdgeInsets has the same shape: top, left, bottom, right.
                double camera = SendBool(screen, sel_registerName("respondsToSelector:"), sel_registerName("safeAreaInsets")) != 0 ? AreaOf(screen, "safeAreaInsets").X : 0;
                // Windows are counted downwards from the top of the main screen.
                double top = (places.Count == 0 ? whole : places[0].Screen).Top - whole.Top;
                places.Add(new Place(whole, free, camera, MenuBar(windows, whole.X, top, whole.Width)));
            }
            return places;
        }
        finally
        {
            if (windows != 0) Native.CFRelease(windows);
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>Its height. With an app in full screen, it waits above the screen until the mouse comes to the top.</summary>
    private static double MenuBar(nint windows, double x, double y, double width)
    {
        for (nint i = 0; windows != 0 && i < Native.CFArrayGetCount(windows); i++)
        {
            nint window = Native.CFArrayGetValueAtIndex(windows, i);
            if (Native.Number(window, "kCGWindowLayer") != 24 /* NSMainMenuWindowLevel */) continue;
            if (!CGRectMakeWithDictionaryRepresentation(Native.CFDictionaryGetValue(window, Native.Key("kCGWindowBounds")), out var bar)) continue;
            if (Math.Abs(bar.X - x) < 2 && Math.Abs(bar.Width - width) < 2 && bar.Height is > 10 and < 80 && bar.Y > y - bar.Height / 2 && bar.Y < y + 2) return bar.Height;
        }
        return 0;
    }

    private static nint _item;

    /// <summary>
    /// Whether the menu bar has black text, and the width that its icons take on the right.
    /// Only something inside the menu bar is told: an empty item, which macOS puts at the left of the icons.
    /// </summary>
    public static (bool Light, double Icons) MenuBarLook()
    {
        nint pool = objc_autoreleasePoolPush();
        try
        {
            if (_item == 0) _item = Call(SendNumber(Call(Class("NSStatusBar"), "systemStatusBar"), sel_registerName("statusItemWithLength:"), 0), "retain");
            nint button = Call(_item, "button"), window = Call(button, "window"), screen = window == 0 ? 0 : Call(window, "screen");
            string? name = Text(Call(Call(button, "effectiveAppearance"), "name"));
            double icons = 0;
            if (screen != 0)
            {
                var whole = AreaOf(screen, "frame");
                icons = whole.X + whole.Width - AreaOf(window, "frame").X;
                if (icons < 0 || icons > whole.Width * 0.6) icons = 0; // not placed yet, or without room
            }
            return (name is not null && !name.Contains("Dark"), icons);
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    // ---- windows ----

    public static void MoveTopLeft(nint window, double x, double top) => SendSpot(window, sel_registerName("setFrameTopLeftPoint:"), new Spot { X = x, Y = top });

    /// <summary>On every desktop, also those of the apps in full screen.</summary>
    public static void MakeStrip(nint window)
    {
        Call(window, "setCollectionBehavior:", 1 | 1 << 4 | 1 << 6 | 1 << 8 /* all spaces, stationary, out of the window cycle, over full screen */);
        Call(window, "setHasShadow:", 0);
        Call(window, "setLevel:", 25 /* NSStatusWindowLevel: over the menu bar, under its open menus */);
    }

    /// <summary>Opens where the user is, also over an app in full screen.</summary>
    public static void MakePopup(nint window) => Call(window, "setCollectionBehavior:", 1 << 1 | 1 << 8 /* the active space, over full screen */);

    /// <summary>Not by closing the window: it would come back on one desktop only.</summary>
    public static void Reveal(nint window, bool visible)
    {
        SendNumber(window, sel_registerName("setAlphaValue:"), visible ? 1 : 0);
        Call(window, "setIgnoresMouseEvents:", visible ? 0 : 1);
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
