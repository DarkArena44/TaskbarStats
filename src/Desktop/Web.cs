using System.Globalization;
using System.Text;
using TaskbarStats.Mac;

namespace TaskbarStats;

/// <summary>One page or file from the Internet, by the tool that is part of macOS. A client in the app would cost more memory than all the rest.</summary>
sealed class Web : IDisposable
{
    readonly Tool _tool;
    readonly int _timeout;
    readonly byte[] _buffer = new byte[1 << 14];
    int _from, _to;

    public int Status { get; private set; }
    /// <summary>Where the redirections ended.</summary>
    public string Address { get; private set; }
    public long? Length { get; private set; }

    public static Web Get(string address, int seconds) => new(address, seconds);

    Web(string address, int seconds)
    {
        Address = address;
        _timeout = seconds * 1000 + 5000;
        string time = seconds.ToString(CultureInfo.InvariantCulture);
        // The proxy of the user, "" for none. shortcut: not one that a script chooses.
        _tool = new Tool("/usr/bin/curl", "-q", "--silent", "--location", "--include", "--suppress-connect-headers", "--proxy", Native.Proxy(address),
            "--connect-timeout", time, "--speed-limit", "1", "--speed-time", time, "--url", address);
        try { ReadHeaders(); }
        catch
        {
            _tool.Dispose();
            throw;
        }
    }

    void ReadHeaders()
    {
        while (true)
        {
            string line = ReadLine();
            int space = line.IndexOf(' ');
            if (!line.StartsWith("HTTP/", StringComparison.Ordinal) || !int.TryParse(line.AsSpan(space + 1, Math.Min(3, line.Length - space - 1)), out int status)) throw new IOException("No answer");
            string? next = null;
            Length = null;
            while ((line = ReadLine()) != "")
            {
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                var name = line.AsSpan(0, colon);
                string value = line[(colon + 1)..].Trim();
                if (name.Equals("location", StringComparison.OrdinalIgnoreCase)) next = value;
                else if (name.Equals("content-length", StringComparison.OrdinalIgnoreCase) && long.TryParse(value, out long length)) Length = length;
            }
            Status = status;
            if (status is >= 100 and < 200) continue;
            if (status is < 300 or >= 400 || next is null) return;
            Address = new Uri(new Uri(Address), next).AbsoluteUri;
        }
    }

    string ReadLine()
    {
        var line = new StringBuilder();
        while (true)
        {
            if (_from == _to && !Fill()) throw new IOException("No answer");
            char c = (char)_buffer[_from++];
            if (c == '\n') return line.ToString();
            if (c != '\r') line.Append(c);
        }
    }

    bool Fill()
    {
        _from = 0;
        _to = _tool.Read(_buffer, _timeout);
        return _to > 0;
    }

    /// <summary>0 at the end.</summary>
    public int Read(Span<byte> buffer)
    {
        if (_from == _to && !Fill()) return 0;
        int count = Math.Min(buffer.Length, _to - _from);
        _buffer.AsSpan(_from, count).CopyTo(buffer);
        _from += count;
        return count;
    }

    public void Dispose() => _tool.Dispose();
}
