using System.Buffers.Binary;
using TaskbarStats.UI;

namespace TaskbarStats;

static partial class Checks
{
    static unsafe void Save(View view, string file, double scale, Brush? background)
    {
        view.Fit(double.PositiveInfinity);
        int width = (int)Math.Ceiling(view.Width * scale), height = (int)Math.Ceiling(view.Height * scale);
        var pixels = new uint[width * height];
        Letters.OnScreen = false;
        using var canvas = new Canvas();
        fixed (uint* p = pixels)
        {
            canvas.Begin(p, width, height, scale);
            if (background is not null) canvas.Rectangle(background, null, 0, 0, view.Width, view.Height, 0);
            view.Paint(canvas, scale);
        }
        WritePng(file, pixels, width, height);
    }

    /// <summary>Without compression: only the build reads these pictures.</summary>
    static void WritePng(string file, uint[] pixels, int width, int height)
    {
        int row = width * 4 + 1, size = row * height, blocks = (size + 65534) / 65535;
        var data = new byte[2 + size + blocks * 5 + 4];
        (data[0], data[1]) = (0x78, 0x01);
        uint a = 1, b = 0;
        for (int i = 0, at = 2; i < size; i++)
        {
            if (i % 65535 == 0)
            {
                int length = Math.Min(65535, size - i);
                data[at] = (byte)(i + length == size ? 1 : 0);
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at + 1), (ushort)length);
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at + 3), (ushort)~length);
                at += 5;
            }
            int x = i % row - 1;
            byte value = 0;
            if (x >= 0)
            {
                uint p = pixels[i / row * width + x / 4], alpha = p >> 24;
                value = (x & 3) == 3 ? (byte)alpha : alpha == 0 ? (byte)0 : (byte)Math.Min(255, ((p >> (16 - 8 * (x & 3))) & 255) * 255 / alpha);
            }
            data[at++] = value;
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(data.Length - 4), b << 16 | a);

        using var stream = File.Create(file);
        stream.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        Chunk("IHDR"u8, header);
        Chunk("IDAT"u8, data);
        Chunk("IEND"u8, []);

        void Chunk(ReadOnlySpan<byte> kind, ReadOnlySpan<byte> content)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
            stream.Write(number);
            stream.Write(kind);
            stream.Write(content);
            uint crc = uint.MaxValue;
            foreach (byte x in kind) crc = Next(crc, x);
            foreach (byte x in content) crc = Next(crc, x);
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            stream.Write(number);
        }

        static uint Next(uint crc, byte x)
        {
            crc ^= x;
            for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xedb88320 : crc >> 1;
            return crc;
        }
    }
}
