using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

public static unsafe partial class Icons
{
    static Picture? Load(string path)
    {
        var info = new ShFileInfo();
        fixed (char* p = path)
            if (SHGetFileInfoW(p, 0, &info, (uint)sizeof(ShFileInfo), 0x100 /* SHGFI_ICON */) == 0 || info.Icon == 0) return null;
        try { return Read(info.Icon); }
        finally { DestroyIcon(info.Icon); }
    }

    static Picture? Read(nint icon)
    {
        var parts = new IconInfo();
        if (GetIconInfo(icon, &parts) == 0) return null;
        nint dc = GetDC(0);
        try
        {
            var bitmap = new Bitmap();
            if (parts.Color == 0 || GetObjectW(parts.Color, sizeof(Bitmap), &bitmap) == 0) return null; // shortcut: black and white icons are drawn as a plain window
            int width = bitmap.Width, height = bitmap.Height;
            uint[] pixels = new uint[width * height], mask = new uint[width * height];
            var header = new Header { Size = sizeof(Header), Width = width, Height = -height, Planes = 1, Bits = 32 };
            fixed (uint* p = pixels, m = mask)
            {
                if (GetDIBits(dc, parts.Color, 0, (uint)height, p, &header, 0) == 0) return null;
                GetDIBits(dc, parts.Mask, 0, (uint)height, m, &header, 0);
            }
            // Old icons have no alpha, only a mask.
            bool alpha = false;
            foreach (uint p in pixels) alpha |= p >> 24 != 0;
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = alpha ? Raster.Premultiply(pixels[i]) : (mask[i] & 0xffffff) != 0 ? 0 : pixels[i] | 0xff000000;
            return new Picture(pixels, width, height);
        }
        finally
        {
            ReleaseDC(0, dc);
            DeleteObject(parts.Color);
            DeleteObject(parts.Mask);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ShFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        fixed char _names[340];
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IconInfo
    {
        public int IsIcon, X, Y;
        public nint Mask, Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Bitmap
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, SizeImage, X, Y, Used, Important;
    }

    [DllImport("shell32.dll")] static extern nint SHGetFileInfoW(char* path, uint attributes, ShFileInfo* info, uint size, uint flags);
    [DllImport("user32.dll")] static extern int DestroyIcon(nint icon);
    [DllImport("user32.dll")] static extern int GetIconInfo(nint icon, IconInfo* info);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] static extern int GetObjectW(nint o, int size, Bitmap* bitmap);
    [DllImport("gdi32.dll")] static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, uint* bits, Header* header, uint usage);
    [DllImport("gdi32.dll")] static extern int DeleteObject(nint o);
}
