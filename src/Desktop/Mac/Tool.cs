using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace TaskbarStats.Mac;

/// <summary>A program of the system that runs until it is disposed, and what it writes.</summary>
internal sealed unsafe class Tool : IDisposable
{
    private const string Lib = "/usr/lib/libSystem.B.dylib";
    [DllImport(Lib)] private static extern int posix_spawn(int* pid, string path, void* actions, void* attributes, byte** arguments, byte** environment);
    [DllImport(Lib)] private static extern int posix_spawnattr_init(void* attributes);
    [DllImport(Lib)] private static extern int posix_spawnattr_setflags(void* attributes, short flags);
    [DllImport(Lib)] private static extern int posix_spawnattr_setsigdefault(void* attributes, uint* signals);
    [DllImport(Lib)] private static extern int posix_spawnattr_destroy(void* attributes);
    [DllImport(Lib)] private static extern int posix_spawn_file_actions_init(void* actions);
    [DllImport(Lib)] private static extern int posix_spawn_file_actions_adddup2(void* actions, int from, int to);
    [DllImport(Lib)] private static extern int posix_spawn_file_actions_addopen(void* actions, int to, string path, int flags, ushort mode);
    [DllImport(Lib)] private static extern int posix_spawn_file_actions_destroy(void* actions);
    [DllImport(Lib)] private static extern byte*** _NSGetEnviron();
    [DllImport(Lib)] private static extern int pipe(int* ends);
    [DllImport(Lib)] private static extern int close(int file);
    [DllImport(Lib, SetLastError = true)] private static extern nint read(int file, byte* buffer, nint size);
    [DllImport(Lib, SetLastError = true)] private static extern int waitpid(int pid, int* status, int options);
    [DllImport(Lib, SetLastError = true)] private static extern int poll(Wait* files, uint count, int milliseconds);
    [StructLayout(LayoutKind.Sequential)] private struct Wait { public int File; public short Wanted, Got; }

    private const int Interrupted = 4;
    private int _pid, _output = -1;

    public Tool(string file, params ReadOnlySpan<string> arguments)
    {
        // Of these two, the system only wants room for a pointer.
        nint actions = 0, attributes = 0;
        int* ends = stackalloc int[2];
        if (pipe(ends) != 0) throw new IOException("pipe");
        posix_spawn_file_actions_init(&actions);
        posix_spawn_file_actions_addopen(&actions, 0, "/dev/null", 0, 0);
        posix_spawn_file_actions_adddup2(&actions, ends[1], 1);
        posix_spawn_file_actions_addopen(&actions, 2, "/dev/null", 1, 0);
        posix_spawnattr_init(&attributes);
        uint signals = 1 << 13 - 1; // SIGPIPE, which .NET ignores
        posix_spawnattr_setsigdefault(&attributes, &signals);
        posix_spawnattr_setflags(&attributes, 0x4 | 0x4000 /* SETSIGDEF, CLOEXEC_DEFAULT: no other file of the app */);

        byte** own = *_NSGetEnviron();
        int variables = 0;
        while (own[variables] != null) variables++;
        byte** environment = stackalloc byte*[variables + 2], words = stackalloc byte*[arguments.Length + 2];
        for (int i = 0; i < variables; i++) environment[i] = own[i];
        environment[variables] = Copy("LC_ALL=C");
        environment[variables + 1] = null;
        words[0] = Copy(file);
        for (int i = 0; i < arguments.Length; i++) words[i + 1] = Copy(arguments[i]);
        words[arguments.Length + 1] = null;

        int pid, error = posix_spawn(&pid, file, &actions, &attributes, words, environment);
        NativeMemory.Free(environment[variables]);
        for (int i = 0; i <= arguments.Length; i++) NativeMemory.Free(words[i]);
        posix_spawn_file_actions_destroy(&actions);
        posix_spawnattr_destroy(&attributes);
        close(ends[1]);
        _output = ends[0];
        if (error != 0)
        {
            Dispose();
            throw new IOException($"{file}: error {error}");
        }
        _pid = pid;
    }

    private static byte* Copy(string text)
    {
        int size = Encoding.UTF8.GetByteCount(text);
        var copy = (byte*)NativeMemory.Alloc((nuint)size + 1);
        Encoding.UTF8.GetBytes(text, new Span<byte>(copy, size));
        copy[size] = 0;
        return copy;
    }

    /// <summary>0 at the end.</summary>
    public int Read(Span<byte> buffer, int milliseconds)
    {
        var wait = new Wait { File = _output, Wanted = 1 /* POLLIN */ };
        long end = Environment.TickCount64 + milliseconds;
        int ready;
        do ready = poll(&wait, 1, (int)Math.Max(0, end - Environment.TickCount64));
        while (ready < 0 && Marshal.GetLastPInvokeError() == Interrupted);
        if (ready <= 0) throw new TimeoutException();
        fixed (byte* p = buffer)
            while (true)
            {
                nint count = read(_output, p, buffer.Length);
                if (count >= 0) return (int)count;
                if (Marshal.GetLastPInvokeError() != Interrupted) throw new IOException("read");
            }
    }

    /// <summary>Waits for the end of the program. 0 when all went well.</summary>
    public int End()
    {
        int status = 0;
        while (_pid != 0 && waitpid(_pid, &status, 0) < 0 && Marshal.GetLastPInvokeError() == Interrupted) { }
        _pid = 0;
        return (status & 0x7f) != 0 ? -1 : status >> 8 & 0xff;
    }

    public void Dispose()
    {
        if (_output >= 0) close(_output);
        _output = -1;
        if (_pid == 0) return;
        Native.kill(_pid, 9);
        End();
    }

    /// <summary>Runs it and returns what it wrote, or "" when it is missing, fails or hangs.</summary>
    public static string Run(string file, params ReadOnlySpan<string> arguments)
    {
        try
        {
            using var tool = new Tool(file, arguments);
            var bytes = new byte[1 << 14];
            int length = 0, read;
            long end = Environment.TickCount64 + 15_000;
            while ((read = tool.Read(bytes.AsSpan(length), (int)Math.Max(0, end - Environment.TickCount64))) > 0)
                if ((length += read) == bytes.Length) Array.Resize(ref bytes, length * 2);
            return tool.End() == 0 ? Encoding.UTF8.GetString(bytes, 0, length) : "";
        }
        catch (Exception e) { Trace.WriteLine($"{file}: {e.Message}"); }
        return "";
    }

    /// <summary>Runs it to its end, whatever the time, and says whether all went well.</summary>
    public static bool Do(string file, params ReadOnlySpan<string> arguments)
    {
        using var tool = new Tool(file, arguments);
        var ignored = new byte[1024];
        while (tool.Read(ignored, int.MaxValue) > 0) { }
        return tool.End() == 0;
    }
}
