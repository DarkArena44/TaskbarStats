using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Never load a Windows DLL from the folder of the exe: it may be Downloads.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

// Fields are filled by native code.
#pragma warning disable CS0649, CS0169

namespace TaskbarStats.Metrics;

internal static class Native
{
    public const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    public const uint PdhMoreData = 0x800007D2;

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

    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int infoClass, nint buffer, int length, out int returnLength);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetLogicalProcessorInformationEx(int relationship, nint buffer, ref uint length);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    [DllImport("kernel32.dll")]
    public static extern uint GetSystemFirmwareTable(uint provider, uint table, [Out] byte[]? buffer, uint size);

    [DllImport("psapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetPerformanceInfo(out PerformanceInformation info, uint size);

    [DllImport("kernel32.dll")]
    public static extern nint CreateMemoryResourceNotification(int type);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryMemoryResourceNotification(nint handle, [MarshalAs(UnmanagedType.Bool)] out bool state);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetProcessTimes(nint process, out long created, out long ended, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsProcessCritical(nint process, [MarshalAs(UnmanagedType.Bool)] out bool critical);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TerminateProcess(nint process, int exitCode);

    [DllImport("kernel32.dll")]
    public static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref uint size);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, int inputSize,
        [Out] byte[] output, int outputSize, out int returned, nint overlapped);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhOpenQueryW(string? dataSource, nint userData, out nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);

    [DllImport("pdh.dll")]
    public static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll")]
    public static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bufferSize, out uint count, nint buffer);

    [DllImport("pdh.dll")]
    public static extern uint PdhCloseQuery(nint query);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanOpenHandle(uint clientVersion, nint reserved, out uint negotiated, out nint handle);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanQueryInterface(nint handle, ref Guid iface, int opCode, nint reserved,
        out uint dataSize, out nint data, nint opcodeValueType);

    [DllImport("wlanapi.dll")]
    public static extern void WlanFreeMemory(nint memory);

    [DllImport("wlanapi.dll")]
    public static extern uint WlanCloseHandle(nint handle, nint reserved);

    [DllImport("dxgi.dll")]
    public static extern int CreateDXGIFactory1(ref Guid iid, out nint factory);

    // DWM_TIMING_INFO is passed as raw bytes (Pack = 1, 292 bytes).
    [DllImport("dwmapi.dll")]
    public static extern int DwmGetCompositionTimingInfo(nint window, [In, Out] byte[] info);
}
