using System.Runtime.InteropServices;

// Never load a Windows DLL from the folder of the exe: it may be Downloads.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace TaskbarStats.Metrics;

internal static unsafe class Native
{
    public const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PerformanceInformation
    {
        public uint Size;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
            KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }

    [DllImport("ntdll.dll")] public static extern int NtQuerySystemInformation(int infoClass, void* buffer, int length, int* returnLength);
    [DllImport("kernel32.dll")] public static extern int GetLogicalProcessorInformationEx(int relationship, void* buffer, uint* length);
    [DllImport("kernel32.dll")] public static extern int GlobalMemoryStatusEx(MemoryStatusEx* status);
    [DllImport("kernel32.dll")] public static extern uint GetSystemFirmwareTable(uint provider, uint table, void* buffer, uint size);
    [DllImport("psapi.dll")] public static extern int GetPerformanceInfo(PerformanceInformation* info, uint size);
    [DllImport("kernel32.dll")] public static extern nint CreateMemoryResourceNotification(int type);
    [DllImport("kernel32.dll")] public static extern int QueryMemoryResourceNotification(nint handle, int* state);
    [DllImport("kernel32.dll")] public static extern int GetProcessTimes(nint process, long* created, long* ended, long* kernel, long* user);
    [DllImport("kernel32.dll")] public static extern int IsProcessCritical(nint process, int* critical);
    [DllImport("kernel32.dll")] public static extern int K32EmptyWorkingSet(nint process);
    [DllImport("ntdll.dll")] public static extern int NtSetSystemInformation(int infoClass, void* buffer, int length);
    [DllImport("ntdll.dll")] public static extern int RtlAdjustPrivilege(int privilege, byte enable, byte thread, byte* before);
    [DllImport("user32.dll")] public static extern int EnumWindows(delegate* unmanaged<nint, nint, int> found, nint data);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, int* pid);
    [DllImport("user32.dll")] public static extern int GetClassNameW(nint window, char* name, int size);
    [DllImport("kernel32.dll")] public static extern int TerminateProcess(nint process, int exitCode);
    [DllImport("kernel32.dll")] public static extern nint OpenProcess(uint access, int inherit, int pid);
    [DllImport("kernel32.dll")] public static extern int QueryFullProcessImageNameW(nint process, uint flags, char* name, uint* size);
    [DllImport("kernel32.dll")] public static extern int CloseHandle(nint handle);
    [DllImport("kernel32.dll")] public static extern void* VirtualAlloc(void* address, nuint size, uint kind, uint protection);
    [DllImport("kernel32.dll")] public static extern int VirtualFree(void* address, nuint size, uint kind);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll")] public static extern int DeviceIoControl(nint device, uint code, void* input, int inputSize, void* output, int outputSize, int* returned, nint overlapped);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetDiskFreeSpaceExW(string folder, ulong* available, ulong* total, ulong* free);
    [DllImport("pdh.dll")] public static extern uint PdhOpenQueryW(char* dataSource, nint userData, nint* query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern uint PdhAddEnglishCounterW(nint query, string path, nint userData, nint* counter);
    [DllImport("pdh.dll")] public static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] public static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, uint* bufferSize, uint* count, void* buffer);
    [DllImport("pdh.dll")] public static extern uint PdhCloseQuery(nint query);
    [DllImport("wlanapi.dll")] public static extern uint WlanOpenHandle(uint clientVersion, nint reserved, uint* negotiated, nint* handle);
    [DllImport("wlanapi.dll")] public static extern uint WlanQueryInterface(nint handle, Guid* iface, int opCode, nint reserved, uint* dataSize, byte** data, nint opcodeValueType);
    [DllImport("wlanapi.dll")] public static extern void WlanFreeMemory(void* memory);
    [DllImport("wlanapi.dll")] public static extern uint WlanCloseHandle(nint handle, nint reserved);
    [DllImport("dxgi.dll")] public static extern int CreateDXGIFactory1(Guid* iid, nint* factory);
    [DllImport("dwmapi.dll")] public static extern int DwmGetCompositionTimingInfo(nint window, byte* info);

    [DllImport("iphlpapi.dll")] public static extern int GetBestInterfaceEx(byte* address, uint* index);
    [DllImport("iphlpapi.dll")] public static extern uint GetAdaptersAddresses(uint family, uint flags, nint reserved, byte* buffer, uint* size);
    [DllImport("iphlpapi.dll")] public static extern uint GetIfEntry2(byte* row);
    [DllImport("iphlpapi.dll")] public static extern uint NotifyUnicastIpAddressChange(ushort family, delegate* unmanaged<nint, nint, int, void> callback, nint context, byte now, nint* handle);
    [DllImport("iphlpapi.dll")] public static extern nint IcmpCreateFile();
    [DllImport("iphlpapi.dll")] public static extern uint IcmpSendEcho(nint handle, uint address, void* data, ushort size, void* options, void* reply, uint replySize, uint timeout);

    [DllImport("ws2_32.dll")] public static extern int WSAStartup(ushort version, void* data);
    [DllImport("ws2_32.dll")] public static extern nint socket(int family, int type, int protocol);
    [DllImport("ws2_32.dll")] public static extern int ioctlsocket(nint socket, int command, uint* value);
    [DllImport("ws2_32.dll")] public static extern int connect(nint socket, byte* address, int size);
    [DllImport("ws2_32.dll")] public static extern int select(int count, void* read, void* write, void* errors, int* timeout);
    [DllImport("ws2_32.dll")] public static extern int closesocket(nint socket);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] public static extern int RegGetValueW(nint key, string path, string name, uint kinds, uint* kind, void* data, uint* size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] public static extern int RegSetKeyValueW(nint key, string path, string name, uint kind, char* data, uint size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] public static extern int RegDeleteKeyValueW(nint key, string path, string name);
    [DllImport("advapi32.dll")] public static extern uint StartTraceW(ulong* handle, char* name, void* properties);
    [DllImport("advapi32.dll")] public static extern uint ControlTraceW(ulong handle, char* name, void* properties, uint code);
    [DllImport("advapi32.dll")] public static extern uint EnableTraceEx2(ulong handle, Guid* provider, uint code, byte level, ulong any, ulong all, uint timeout, nint parameters);
    [DllImport("advapi32.dll")] public static extern ulong OpenTraceW(void* file);
    [DllImport("advapi32.dll")] public static extern uint ProcessTrace(ulong* handles, uint count, nint start, nint end);
    [DllImport("advapi32.dll")] public static extern uint CloseTrace(ulong handle);
    [DllImport("shell32.dll")] public static extern int IsUserAnAdmin();
}

/// <summary>The registry, where a missing value is null.</summary>
internal static unsafe class Registry
{
    public static readonly nint CurrentUser = unchecked((int)0x80000001), LocalMachine = unchecked((int)0x80000002);

    public static string? Text(nint root, string key, string name)
    {
        uint size = 0;
        if (Native.RegGetValueW(root, key, name, 0x2 /* RRF_RT_REG_SZ */, null, null, &size) != 0) return null;
        var text = new char[size / 2 + 1];
        size = (uint)text.Length * 2;
        fixed (char* p = text) return Native.RegGetValueW(root, key, name, 0x2, null, p, &size) == 0 ? new string(p) : null;
    }

    public static uint? Number(nint root, string key, string name)
    {
        uint value, size = 4;
        return Native.RegGetValueW(root, key, name, 0x10 /* RRF_RT_REG_DWORD */, null, &value, &size) == 0 ? value : null;
    }

    public static void Set(nint root, string key, string name, string text)
    {
        fixed (char* p = text)
        {
            int error = Native.RegSetKeyValueW(root, key, name, 1 /* REG_SZ */, p, (uint)(text.Length + 1) * 2);
            if (error != 0) throw new IOException($"Registry: {error}");
        }
    }

    public static void Remove(nint root, string key, string name) => _ = Native.RegDeleteKeyValueW(root, key, name);
}
