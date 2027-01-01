using System.Runtime.InteropServices;

namespace TaskbarStats.Mac;

/// <summary>Functions of macOS.</summary>
internal static unsafe class Native
{
    private const string System = "/usr/lib/libSystem.B.dylib", CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",
        IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit", CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics",
        SystemConfiguration = "/System/Library/Frameworks/SystemConfiguration.framework/SystemConfiguration";

    // ---- system ----

    [DllImport(System)] public static extern uint mach_host_self();
    [DllImport(System)] public static extern int host_processor_info(uint host, int flavor, out uint cpus, out int* info, out uint count);
    [DllImport(System)] public static extern int host_statistics64(uint host, int flavor, byte* info, ref uint count);
    [DllImport(System)] public static extern int vm_deallocate(uint task, nint address, nint size);
    [DllImport(System)] public static extern int mach_timebase_info(uint* numerAndDenom);
    [DllImport(System)] private static extern int sysctlbyname(string name, byte* value, ref nint size, nint newValue, nint newSize);
    [DllImport(System)] public static extern int proc_listallpids(int* pids, int bytes);
    [DllImport(System)] public static extern int proc_pid_rusage(int pid, int flavor, byte* usage);
    [DllImport(System)] public static extern int proc_pidinfo(int pid, int flavor, ulong argument, byte* info, int size);
    [DllImport(System)] public static extern int responsibility_get_pid_responsible_for_pid(int pid);
    [DllImport(System)] public static extern nint mmap(nint address, nint size, int protection, int flags, int file, long offset);
    [DllImport(System)] public static extern int munmap(nint address, nint size);
    [DllImport(System)] public static extern int kill(int pid, int signal);
    [DllImport(System)] public static extern int proc_pidpath(int pid, byte* path, uint size);

    // ---- network ----

    public const int Inet = 2, Inet6 = 30;
    [StructLayout(LayoutKind.Sequential)] public struct InterfaceAddress { public InterfaceAddress* Next; public nint Name; public uint Flags; public byte* Address; }

    [DllImport(System)] public static extern int socket(int family, int kind, int protocol);
    [DllImport(System)] public static extern int connect(int socket, byte* address, uint size);
    [DllImport(System)] public static extern int getsockname(int socket, byte* address, uint* size);
    [DllImport(System)] public static extern int setsockopt(int socket, int level, int option, void* value, uint size);
    [DllImport(System)] public static extern int close(int file);
    [DllImport(System)] public static extern int getifaddrs(InterfaceAddress** all);
    [DllImport(System)] public static extern void freeifaddrs(InterfaceAddress* all);
    [DllImport(System)] public static extern int sysctl(int* name, uint length, byte* value, nint* size, nint newValue, nint newSize);
    [DllImport(System)] public static extern nint dispatch_get_global_queue(nint priority, nuint flags);
    [DllImport(SystemConfiguration)] public static extern nint SCDynamicStoreCreate(nint allocator, nint name, delegate* unmanaged<nint, nint, nint, void> changed, nint context);
    [DllImport(SystemConfiguration)] public static extern byte SCDynamicStoreSetNotificationKeys(nint store, nint keys, nint patterns);
    [DllImport(SystemConfiguration)] public static extern byte SCDynamicStoreSetDispatchQueue(nint store, nint queue);
    [DllImport(SystemConfiguration)] private static extern nint SCDynamicStoreCopyProxies(nint store);

    /// <summary>The proxy that the user has set for this address, "" for none.</summary>
    public static string Proxy(string address)
    {
        nint settings = SCDynamicStoreCopyProxies(0);
        if (settings == 0) return "";
        try
        {
            string kind = address.StartsWith("https:", StringComparison.Ordinal) ? "HTTPS" : "HTTP";
            if (Number(settings, kind + "Enable") is 1 && Text(CFDictionaryGetValue(settings, Key(kind + "Proxy"))) is { Length: > 0 } host) return $"http://{host}:{Number(settings, kind + "Port") ?? 80}";
            if (Number(settings, "SOCKSEnable") is 1 && Text(CFDictionaryGetValue(settings, Key("SOCKSProxy"))) is { Length: > 0 } other) return $"socks5h://{other}:{Number(settings, "SOCKSPort") ?? 1080}";
            return "";
        }
        finally { CFRelease(settings); }
    }

    /// <summary>The variable behind the mach_task_self() macro.</summary>
    public static readonly uint Task = *(uint*)NativeLibrary.GetExport(NativeLibrary.Load(System), "mach_task_self_");

    public static byte[] Sysctl(string name)
    {
        nint size = 256;
        var value = new byte[size];
        fixed (byte* p = value) return sysctlbyname(name, p, ref size, 0, 0) == 0 ? value[..(int)size] : [];
    }

    public static long SysctlNumber(string name) => Sysctl(name) switch
    {
        { Length: 4 } v => BitConverter.ToInt32(v),
        { Length: >= 8 } v => BitConverter.ToInt64(v),
        _ => 0,
    };

    // ---- property lists ----

    [DllImport(CoreFoundation)] public static extern void CFRelease(nint o);
    [DllImport(CoreFoundation)] private static extern nint CFGetTypeID(nint o);
    [DllImport(CoreFoundation)] private static extern nint CFStringGetTypeID();
    [DllImport(CoreFoundation)] private static extern nint CFDataGetTypeID();
    [DllImport(CoreFoundation)] private static extern nint CFStringCreateWithCharacters(nint allocator, char* text, nint length);
    [DllImport(CoreFoundation)] private static extern nint CFStringGetLength(nint s);
    [DllImport(CoreFoundation)] private static extern void CFStringGetCharacters(nint s, Range range, char* text);
    [DllImport(CoreFoundation)] private static extern byte CFNumberGetValue(nint number, nint type, long* value);
    [DllImport(CoreFoundation)] public static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(CoreFoundation)] public static extern nint CFDictionaryCreateMutableCopy(nint allocator, nint capacity, nint dictionary);
    [DllImport(CoreFoundation)] private static extern nint CFNumberCreate(nint allocator, nint type, void* value);
    [DllImport(CoreFoundation)] public static extern nint CFArrayCreate(nint allocator, nint* values, nint count, nint callBacks);
    [DllImport(CoreFoundation)] private static extern nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keyCallBacks, nint valueCallBacks);
    [DllImport(CoreFoundation)] private static extern void CFDictionarySetValue(nint dictionary, nint key, nint value);
    [DllImport(CoreFoundation)] public static extern nint CFArrayGetCount(nint array);
    [DllImport(CoreFoundation)] public static extern nint CFArrayGetValueAtIndex(nint array, nint index);
    [DllImport(CoreFoundation)] private static extern nint CFDataGetLength(nint data);
    [DllImport(CoreFoundation)] private static extern byte* CFDataGetBytePtr(nint data);

    private static nint Export(string name) => NativeLibrary.GetExport(NativeLibrary.Load(CoreFoundation), name);

    [StructLayout(LayoutKind.Sequential)] private struct Range { public nint Start, Length; }

    private static readonly Dictionary<string, nint> Strings = [];

    /// <summary>A key, kept for the life of the app.</summary>
    public static nint Key(string text)
    {
        lock (Strings)
        {
            if (Strings.TryGetValue(text, out nint s)) return s;
            fixed (char* p = text) return Strings[text] = CFStringCreateWithCharacters(0, p, text.Length);
        }
    }

    public static string? Text(nint value)
    {
        if (value == 0) return null;
        if (CFGetTypeID(value) == CFDataGetTypeID())
            return global::System.Text.Encoding.UTF8.GetString(CFDataGetBytePtr(value), (int)CFDataGetLength(value)).Trim('\0', ' ');
        if (CFGetTypeID(value) != CFStringGetTypeID()) return null;
        var text = new char[CFStringGetLength(value)];
        fixed (char* p = text) CFStringGetCharacters(value, new Range { Length = text.Length }, p);
        return new string(text).Trim();
    }

    public static byte[] Data(nint value) => value == 0 ? [] : new ReadOnlySpan<byte>(CFDataGetBytePtr(value), (int)CFDataGetLength(value)).ToArray();

    public static double? Number(nint dictionary, string key) => dictionary == 0 ? null : NumberOf(CFDictionaryGetValue(dictionary, Key(key)));

    public static double? NumberOf(nint value)
    {
        long number;
        return value != 0 && CFNumberGetValue(value, 4 /* SInt64 */, &number) != 0 ? number : null;
    }

    /// <summary>The caller releases it.</summary>
    public static nint Numbers(params ReadOnlySpan<(string Key, int Value)> all)
    {
        nint numbers = Table();
        foreach (var (key, value) in all)
        {
            nint number = CFNumberCreate(0, 3 /* SInt32 */, &value);
            CFDictionarySetValue(numbers, Key(key), number);
            CFRelease(number);
        }
        return numbers;
    }

    private static nint Table() => CFDictionaryCreateMutable(0, 0, Export("kCFTypeDictionaryKeyCallBacks"), Export("kCFTypeDictionaryValueCallBacks"));

    // ---- hardware registry ----

    [DllImport(IOKit)] private static extern nint IOServiceMatching(string name);
    [DllImport(IOKit)] private static extern int IOServiceGetMatchingServices(uint port, nint matching, out uint iterator);
    [DllImport(IOKit)] private static extern uint IOIteratorNext(uint iterator);
    [DllImport(IOKit)] public static extern int IOObjectRelease(uint o);
    [DllImport(IOKit)] public static extern int IORegistryEntryGetRegistryEntryID(uint entry, ulong* id);
    [DllImport(IOKit)] private static extern nint IORegistryEntryCreateCFProperty(uint entry, nint key, nint allocator, uint options);
    [DllImport(IOKit)] private static extern nint IORegistryEntrySearchCFProperty(uint entry, string plane, nint key, nint allocator, uint options);
    [DllImport(IOKit)] private static extern int IORegistryEntryGetChildIterator(uint entry, string plane, out uint iterator);
    [DllImport(IOKit)] private static extern int IORegistryEntryGetName(uint entry, byte* name);
    [DllImport(IOKit)] public static extern int IOCreatePlugInInterfaceForService(uint service, nint type, nint interfaceType, out nint plugin, out int score);
    [DllImport(CoreFoundation)] public static extern nint CFUUIDGetConstantUUIDWithBytes(nint allocator, byte b0, byte b1, byte b2, byte b3, byte b4, byte b5, byte b6, byte b7,
        byte b8, byte b9, byte b10, byte b11, byte b12, byte b13, byte b14, byte b15);

    private static List<uint> All(uint iterator)
    {
        var all = new List<uint>();
        for (uint o; (o = IOIteratorNext(iterator)) != 0;) all.Add(o);
        IOObjectRelease(iterator);
        return all;
    }

    /// <summary>The caller releases each one.</summary>
    public static List<uint> Services(string name) => IOServiceGetMatchingServices(0, IOServiceMatching(name), out uint i) == 0 ? All(i) : [];

    /// <summary>Services of any kind where this property is true.</summary>
    public static List<uint> ServicesWith(string property)
    {
        nint matching = IOServiceMatching("IOService"), wanted = Table();
        nint yes = *(nint*)Export("kCFBooleanTrue");
        CFDictionarySetValue(wanted, Key(property), yes);
        CFDictionarySetValue(matching, Key("IOPropertyMatch"), wanted);
        return IOServiceGetMatchingServices(0, matching, out uint i) == 0 ? All(i) : [];
    }

    public static List<uint> Children(uint entry) => IORegistryEntryGetChildIterator(entry, "IOService", out uint i) == 0 ? All(i) : [];

    public static string Name(uint entry)
    {
        byte* name = stackalloc byte[128];
        return IORegistryEntryGetName(entry, name) == 0 ? Marshal.PtrToStringUTF8((nint)name) ?? "" : "";
    }

    /// <summary>Gives the property to the function, or 0 when there is none, and releases it.</summary>
    public static T Property<T>(uint entry, string key, Func<nint, T> read, bool parents = false)
    {
        nint value = parents ? IORegistryEntrySearchCFProperty(entry, "IOService", Key(key), 0, 1 | 2 /* recursive, towards the parents */)
            : IORegistryEntryCreateCFProperty(entry, Key(key), 0, 0);
        try { return read(value); }
        finally { if (value != 0) CFRelease(value); }
    }

    // ---- screen ----

    [DllImport(CoreGraphics)] private static extern uint CGMainDisplayID();
    [DllImport(CoreGraphics)] private static extern nint CGDisplayCopyDisplayMode(uint display);
    [DllImport(CoreGraphics)] private static extern double CGDisplayModeGetRefreshRate(nint mode);
    [DllImport(CoreGraphics)] private static extern void CGDisplayModeRelease(nint mode);

    public static double RefreshRate()
    {
        nint mode = CGDisplayCopyDisplayMode(CGMainDisplayID());
        if (mode == 0) return 0;
        double rate = CGDisplayModeGetRefreshRate(mode);
        CGDisplayModeRelease(mode);
        return rate > 0 ? Math.Round(rate) : 60; // built-in screens at a fixed rate say 0
    }
}
