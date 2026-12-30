using static TaskbarStats.UI.Skia;

namespace TaskbarStats.UI;

public static unsafe partial class Icons
{
    const int Side = 40;

    static Picture? Load(string path)
    {
        // The parts of an application show the icon of the whole.
        int app = path.IndexOf(".app/", StringComparison.Ordinal);
        return Mac.Cocoa.Icon(app < 0 ? path : path[..(app + 4)]) is { Length: > 0 } png ? Read(png) : null;
    }

    static Picture? Read(byte[] png)
    {
        nint data, codec;
        fixed (byte* p = png) data = sk_data_new_with_copy(p, png.Length);
        codec = sk_codec_new_from_data(data);
        sk_data_unref(data);
        if (codec == 0) return null;
        try
        {
            Image whole;
            sk_codec_get_info(codec, &whole);
            int* size = stackalloc int[2];
            sk_codec_get_scaled_dimensions(codec, (float)Side / whole.Width, size);
            Image from = new(size[0], size[1]), to = new(Side, (int)((double)whole.Height / whole.Width * Side));
            uint[] pixels = new uint[from.Width * from.Height], small = new uint[to.Width * to.Height];
            fixed (uint* p = pixels, q = small)
            {
                if (sk_codec_get_pixels(codec, &from, p, from.Width * 4, null) is not (0 or 1 /* cut short */)) return null;
                if (from.Width == to.Width && from.Height == to.Height) return new Picture(pixels, to.Width, to.Height);
                var sampling = new Sampling { Linear = 1, Mipmap = 2 };
                nint source = sk_pixmap_new_with_params(&from, p, from.Width * 4), target = sk_pixmap_new_with_params(&to, q, to.Width * 4);
                sk_pixmap_scale_pixels(source, target, &sampling);
                sk_pixmap_destructor(source);
                sk_pixmap_destructor(target);
            }
            return new Picture(small, to.Width, to.Height);
        }
        finally { sk_codec_destroy(codec); }
    }
}
