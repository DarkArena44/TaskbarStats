using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

/// <summary>The functions of Skia, which draws, and HarfBuzz, which places the letters that need more than a width.</summary>
static unsafe class Skia
{
    const string Lib = "libSkiaSharp", Shaper = "libHarfBuzzSharp";

    public struct Area(double left, double top, double right, double bottom)
    {
        public float Left = (float)left, Top = (float)top, Right = (float)right, Bottom = (float)bottom;
    }

    public struct Spot(double x, double y)
    {
        public float X = (float)x, Y = (float)y;
    }

    static readonly int Order = sk_colortype_get_default_8888();
    /// <summary>Skia writes red first. Screens and files want blue first.</summary>
    public static readonly bool RedFirst = Order == 4;

    public struct Image
    {
        public nint Colors;
        public int Width, Height, Kind, Alpha;

        /// <summary>In the order of colours that Skia prefers, with the alpha already applied.</summary>
        public Image(int width, int height) => (Width, Height, Kind, Alpha) = (width, height, Order, 2);
    }

    /// <summary>Between the pixels, with smaller copies of the picture or without.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Sampling
    {
        public int Anisotropy;
        public byte Cubic;
        public float B, C;
        public int Linear, Mipmap;
    }

    public struct RunBuffer { public ushort* Glyphs; public Spot* Places; public nint Text, Clusters; }

    // ---- surfaces ----

    [DllImport(Lib)] static extern int sk_colortype_get_default_8888();
    [DllImport(Lib)] public static extern nint sk_surfaceprops_new(uint flags, int geometry);
    [DllImport(Lib)] public static extern nint sk_surface_new_raster_direct(Image* image, void* pixels, nint rowBytes, nint release, nint context, nint properties);
    [DllImport(Lib)] public static extern nint sk_surface_get_canvas(nint surface);
    [DllImport(Lib)] public static extern void sk_surface_unref(nint surface);
    [DllImport(Lib)] public static extern void sk_canvas_set_matrix(nint canvas, float* matrix);
    [DllImport(Lib)] public static extern int sk_canvas_save(nint canvas);
    [DllImport(Lib)] public static extern void sk_canvas_restore(nint canvas);
    [DllImport(Lib)] public static extern void sk_canvas_clip_rrect_with_operation(nint canvas, nint area, int operation, byte antialias);
    [DllImport(Lib)] public static extern void sk_canvas_draw_rect(nint canvas, Area* area, nint paint);
    [DllImport(Lib)] public static extern void sk_canvas_draw_rrect(nint canvas, nint area, nint paint);
    [DllImport(Lib)] public static extern void sk_canvas_draw_oval(nint canvas, Area* area, nint paint);
    [DllImport(Lib)] public static extern void sk_canvas_draw_line(nint canvas, float x0, float y0, float x1, float y1, nint paint);
    [DllImport(Lib)] public static extern void sk_canvas_draw_path(nint canvas, nint path, nint paint);
    [DllImport(Lib)] public static extern void sk_canvas_draw_image_rect(nint canvas, nint image, Area* from, Area* to, Sampling* sampling, nint paint);
    [DllImport(Lib)] public static extern void sk_canvas_draw_text_blob(nint canvas, nint text, float x, float y, nint paint);
    [DllImport(Lib)] public static extern nint sk_rrect_new();
    [DllImport(Lib)] public static extern void sk_rrect_set_rect_radii(nint area, Area* bounds, Spot* radii);

    // ---- colours and lines ----

    [DllImport(Lib)] public static extern nint sk_paint_new();
    [DllImport(Lib)] public static extern void sk_paint_reset(nint paint);
    [DllImport(Lib)] public static extern void sk_paint_set_antialias(nint paint, byte on);
    [DllImport(Lib)] public static extern void sk_paint_set_color(nint paint, uint color);
    [DllImport(Lib)] public static extern void sk_paint_set_style(nint paint, int style);
    [DllImport(Lib)] public static extern void sk_paint_set_stroke_width(nint paint, float width);
    [DllImport(Lib)] public static extern void sk_paint_set_stroke_miter(nint paint, float miter);
    [DllImport(Lib)] public static extern void sk_paint_set_stroke_cap(nint paint, int cap);
    [DllImport(Lib)] public static extern void sk_paint_set_stroke_join(nint paint, int join);
    [DllImport(Lib)] public static extern void sk_paint_set_shader(nint paint, nint shader);
    [DllImport(Lib)] public static extern nint sk_shader_new_linear_gradient(Spot* ends, uint* colors, float* places, int count, int tile, nint matrix);
    [DllImport(Lib)] public static extern void sk_shader_unref(nint shader);

    // ---- shapes ----

    [DllImport(Lib)] public static extern nint sk_path_new();
    [DllImport(Lib)] public static extern void sk_path_rewind(nint path);
    [DllImport(Lib)] public static extern void sk_path_move_to(nint path, float x, float y);
    [DllImport(Lib)] public static extern void sk_path_line_to(nint path, float x, float y);
    [DllImport(Lib)] public static extern void sk_path_arc_to(nint path, float rx, float ry, float rotation, int large, int counterclockwise, float x, float y);
    [DllImport(Lib)] public static extern void sk_path_close(nint path);

    // ---- pictures ----

    [DllImport(Lib)] public static extern nint sk_data_new_with_copy(void* data, nint length);
    [DllImport(Lib)] public static extern void sk_data_unref(nint data);
    [DllImport(Lib)] public static extern void* sk_data_get_data(nint data);
    [DllImport(Lib)] public static extern nint sk_data_get_size(nint data);
    [DllImport(Lib)] public static extern nint sk_codec_new_from_data(nint data);
    [DllImport(Lib)] public static extern void sk_codec_destroy(nint codec);
    [DllImport(Lib)] public static extern void sk_codec_get_info(nint codec, Image* image);
    [DllImport(Lib)] public static extern void sk_codec_get_scaled_dimensions(nint codec, float scale, int* size);
    [DllImport(Lib)] public static extern int sk_codec_get_pixels(nint codec, Image* image, void* pixels, nint rowBytes, void* options);
    [DllImport(Lib)] public static extern nint sk_pixmap_new_with_params(Image* image, void* pixels, nint rowBytes);
    [DllImport(Lib)] public static extern void sk_pixmap_destructor(nint pixmap);
    [DllImport(Lib)] public static extern byte sk_pixmap_scale_pixels(nint from, nint to, Sampling* sampling);
    [DllImport(Lib)] public static extern nint sk_image_new_raster_copy(Image* image, void* pixels, nint rowBytes);
    [DllImport(Lib)] public static extern void sk_image_unref(nint image);

    // ---- text ----

    [DllImport(Lib)] public static extern nint sk_fontmgr_ref_default();
    [DllImport(Lib)] public static extern nint sk_fontmgr_create_from_data(nint manager, nint data, int index);
    [DllImport(Lib)] public static extern nint sk_fontmgr_match_family_style_character(nint manager, nint family, nint style, nint* languages, int count, int character);
    [DllImport(Lib)] public static extern nint sk_fontstyle_new(int weight, int width, int slant);
    [DllImport(Lib)] public static extern int sk_typeface_get_units_per_em(nint typeface);
    [DllImport(Lib)] public static extern nint sk_typeface_get_family_name(nint typeface);
    [DllImport(Lib)] public static extern nint sk_string_get_c_str(nint text);
    [DllImport(Lib)] public static extern void sk_string_destructor(nint text);
    [DllImport(Lib)] public static extern ushort sk_typeface_unichar_to_glyph(nint typeface, int character);
    [DllImport(Lib)] public static extern nint sk_typeface_copy_table_data(nint typeface, uint tag);
    [DllImport(Lib)] public static extern nint sk_font_new_with_values(nint typeface, float size, float scaleX, float skewX);
    [DllImport(Lib)] public static extern void sk_font_delete(nint font);
    [DllImport(Lib)] public static extern void sk_font_set_linear_metrics(nint font, byte on);
    [DllImport(Lib)] public static extern void sk_font_set_subpixel(nint font, byte on);
    [DllImport(Lib)] public static extern void sk_font_set_edging(nint font, int edging);
    [DllImport(Lib)] public static extern void sk_font_set_hinting(nint font, int hinting);
    [DllImport(Lib)] public static extern void sk_font_set_baseline_snap(nint font, byte on);
    [DllImport(Lib)] public static extern nint sk_textblob_builder_new();
    [DllImport(Lib)] public static extern void sk_textblob_builder_alloc_run_pos(nint builder, nint font, int count, Area* bounds, RunBuffer* run);
    [DllImport(Lib)] public static extern nint sk_textblob_builder_make(nint builder);
    [DllImport(Lib)] public static extern void sk_textblob_unref(nint blob);

    // ---- shaping ----

    [StructLayout(LayoutKind.Sequential)] public struct Glyph { public uint Number, Mask, Cluster; int _a, _b; }
    [StructLayout(LayoutKind.Sequential)] public struct GlyphPlace { public int Advance, AdvanceY, X, Y; int _a; }

    [DllImport(Shaper)] public static extern nint hb_blob_create(void* data, uint length, int mode, nint context, nint destroy);
    [DllImport(Shaper)] public static extern nint hb_face_create_for_tables(delegate* unmanaged<nint, uint, nint, nint> table, nint context, nint destroy);
    [DllImport(Shaper)] public static extern void hb_face_set_upem(nint face, uint units);
    [DllImport(Shaper)] public static extern nint hb_font_create(nint face);
    [DllImport(Shaper)] public static extern void hb_ot_font_set_funcs(nint font);
    [DllImport(Shaper)] public static extern nint hb_buffer_create();
    [DllImport(Shaper)] public static extern void hb_buffer_reset(nint buffer);
    [DllImport(Shaper)] public static extern void hb_buffer_add_utf16(nint buffer, char* text, int length, uint start, int count);
    [DllImport(Shaper)] public static extern void hb_buffer_guess_segment_properties(nint buffer);
    [DllImport(Shaper)] public static extern void hb_buffer_set_direction(nint buffer, int direction);
    [DllImport(Shaper)] public static extern nint hb_language_from_string(byte* name, int length);
    [DllImport(Shaper)] public static extern void hb_buffer_set_language(nint buffer, nint language);
    [DllImport(Shaper)] public static extern void hb_shape(nint font, nint buffer, nint features, uint count);
    [DllImport(Shaper)] public static extern Glyph* hb_buffer_get_glyph_infos(nint buffer, uint* length);
    [DllImport(Shaper)] public static extern GlyphPlace* hb_buffer_get_glyph_positions(nint buffer, uint* length);

    public static readonly nint DropData = NativeLibrary.GetExport(NativeLibrary.Load(Lib, typeof(Skia).Assembly, null), "sk_data_unref");
}
