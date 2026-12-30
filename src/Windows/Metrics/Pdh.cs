using System.Runtime.InteropServices;

namespace TaskbarStats.Metrics;

/// <summary>Performance counters of Windows that are read together.</summary>
internal sealed unsafe class Pdh : IDisposable
{
    private const uint Format = 0x200 | 0x8000; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
    private const uint MoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    public struct Item
    {
        public char* Name;
        public uint Status;
        public double Value;

        public readonly bool IsValid => Status <= 1; // VALID_DATA or NEW_DATA
        public readonly ReadOnlySpan<char> Instance => MemoryMarshal.CreateReadOnlySpanFromNullTerminated(Name);
    }

    /// <summary>Counters may appear late after logon, so a missing one is tried again every 30 s.</summary>
    public sealed class Counter(Pdh owner, string englishPath)
    {
        private nint _handle;
        private long _nextTry;

        /// <summary>All instances, until the next call; empty when it does not exist or has no data yet.</summary>
        public ReadOnlySpan<Item> Read()
        {
            if (_handle == 0)
            {
                if (owner._query == 0 || Environment.TickCount64 < _nextTry) return [];
                _nextTry = Environment.TickCount64 + 30_000;
                nint handle;
                if (Native.PdhAddEnglishCounterW(owner._query, englishPath, 0, &handle) != 0) return [];
                _handle = handle;
            }
            return owner.Values(_handle);
        }

        /// <summary>For a counter without instances.</summary>
        public double? First()
        {
            foreach (ref readonly var item in Read())
                if (item.IsValid) return item.Value;
            return null;
        }
    }

    private nint _query;
    private byte* _buffer;
    private uint _size;

    public Pdh()
    {
        nint query;
        if (Native.PdhOpenQueryW(null, 0, &query) == 0) _query = query;
    }

    public Counter Add(string englishPath)
    {
        var counter = new Counter(this, englishPath);
        counter.Read();
        return counter;
    }

    public void Collect()
    {
        if (_query != 0) _ = Native.PdhCollectQueryData(_query);
    }

    private ReadOnlySpan<Item> Values(nint counter)
    {
        while (true)
        {
            uint size = _size, count;
            uint status = Native.PdhGetFormattedCounterArrayW(counter, Format, &size, &count, _buffer);
            if (status == 0) return new(_buffer, (int)count);
            if (status != MoreData || size <= _size) return [];
            _size = size + size / 4;
            _buffer = (byte*)NativeMemory.Realloc(_buffer, _size);
        }
    }

    public void Dispose()
    {
        if (_query != 0) _ = Native.PdhCloseQuery(_query);
        _query = 0;
        NativeMemory.Free(_buffer);
        _buffer = null;
        _size = 0;
    }
}
