using System.Runtime.InteropServices;

namespace TaskbarStats;

/// <summary>One page or file from the Internet, by the client that is part of Windows. It follows the proxy of the user.</summary>
sealed unsafe class Web : IDisposable
{
    nint _session, _connection, _request;

    public int Status { get; private set; }
    /// <summary>Where the redirections ended.</summary>
    public string Address { get; private set; } = "";
    public long? Length { get; private set; }

    public static Web Get(string address, int seconds)
    {
        var web = new Web();
        try
        {
            web.Open(new Uri(address), seconds * 1000);
            return web;
        }
        catch
        {
            web.Dispose();
            throw;
        }
    }

    void Open(Uri address, int timeout)
    {
        _session = WinHttpOpen(null, 4 /* AUTOMATIC_PROXY */, null, null, 0);
        Check(_session != 0);
        Check(WinHttpSetTimeouts(_session, timeout, timeout, timeout, timeout) != 0);
        _connection = WinHttpConnect(_session, address.Host, (ushort)address.Port, 0);
        Check(_connection != 0);
        _request = WinHttpOpenRequest(_connection, "GET", address.PathAndQuery, null, null, 0, address.Scheme == "https" ? 0x800000u : 0);
        Check(_request != 0);
        Check(WinHttpSendRequest(_request, 0, 0, 0, 0, 0, 0) != 0);
        Check(WinHttpReceiveResponse(_request, 0) != 0);

        uint status, size = 4;
        Check(WinHttpQueryHeaders(_request, 19 | 0x20000000 /* STATUS_CODE as a number */, 0, &status, &size, 0) != 0);
        Status = (int)status;
        ulong length;
        size = 8;
        if (WinHttpQueryHeaders(_request, 5 | 0x08000000 /* CONTENT_LENGTH as a long number */, 0, &length, &size, 0) != 0) Length = (long)length;
        var url = new char[4096];
        size = (uint)url.Length * 2;
        fixed (char* p = url)
            if (WinHttpQueryOption(_request, 34 /* URL */, p, &size) != 0) Address = new string(p);
    }

    /// <summary>0 at the end.</summary>
    public int Read(Span<byte> buffer)
    {
        uint read;
        fixed (byte* p = buffer) Check(WinHttpReadData(_request, p, (uint)buffer.Length, &read) != 0);
        return (int)read;
    }

    public void Dispose()
    {
        foreach (nint handle in (ReadOnlySpan<nint>)[_request, _connection, _session])
            if (handle != 0) WinHttpCloseHandle(handle);
        _request = _connection = _session = 0;
    }

    static void Check(bool ok)
    {
        if (!ok) throw new IOException($"WinHTTP {Marshal.GetLastSystemError()}");
    }

    [DllImport("winhttp.dll", CharSet = CharSet.Unicode)] static extern nint WinHttpOpen(string? agent, uint access, string? proxy, string? bypass, uint flags);
    [DllImport("winhttp.dll")] static extern int WinHttpSetTimeouts(nint handle, int resolve, int connect, int send, int receive);
    [DllImport("winhttp.dll", CharSet = CharSet.Unicode)] static extern nint WinHttpConnect(nint session, string server, ushort port, uint reserved);
    [DllImport("winhttp.dll", CharSet = CharSet.Unicode)] static extern nint WinHttpOpenRequest(nint connection, string verb, string path, string? version, string? referrer, nint types, uint flags);
    [DllImport("winhttp.dll")] static extern int WinHttpSendRequest(nint request, nint headers, uint length, nint body, uint bodyLength, uint total, nint context);
    [DllImport("winhttp.dll")] static extern int WinHttpReceiveResponse(nint request, nint reserved);
    [DllImport("winhttp.dll")] static extern int WinHttpQueryHeaders(nint request, uint what, nint name, void* buffer, uint* size, nint index);
    [DllImport("winhttp.dll")] static extern int WinHttpQueryOption(nint handle, uint option, void* buffer, uint* size);
    [DllImport("winhttp.dll")] static extern int WinHttpReadData(nint request, void* buffer, uint size, uint* read);
    [DllImport("winhttp.dll")] static extern int WinHttpCloseHandle(nint handle);
}
