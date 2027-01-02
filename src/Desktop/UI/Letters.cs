using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using static TaskbarStats.UI.Skia;

namespace TaskbarStats.UI;

/// <summary>Letters of one font that follow each other, in their order on the screen.</summary>
sealed unsafe class Run
{
    static readonly nint Builder = sk_textblob_builder_new();

    internal required Face Face;
    internal required ushort[] Glyphs;
    /// <summary>Where the letter of each glyph begins in the run.</summary>
    internal required int[] Letters;
    internal required double[] Advances;
    internal Spot[]? Offsets;
    internal int Level;

    internal bool RightToLeft => (Level & 1) != 0;

    public double Width
    {
        get
        {
            double width = 0;
            foreach (double advance in Advances) width += advance;
            return width;
        }
    }

    /// <summary>For Skia. The caller releases it.</summary>
    internal nint Create(double size)
    {
        nint font = sk_font_new_with_values(Face.Typeface, (float)size, 1, 0);
        sk_font_set_linear_metrics(font, 1);
        sk_font_set_hinting(font, 3 /* full */);
        sk_font_set_subpixel(font, 1);
        sk_font_set_edging(font, 2 /* the colours of a screen, where the system wants them */);
        sk_font_set_baseline_snap(font, 1);
        RunBuffer run;
        sk_textblob_builder_alloc_run_pos(Builder, font, Glyphs.Length, null, &run);
        double x = 0;
        for (int i = 0; i < Glyphs.Length; i++)
        {
            run.Glyphs[i] = Glyphs[i];
            run.Places[i] = Offsets is { } offsets ? new Spot(x + offsets[i].X, offsets[i].Y) : new Spot(x, 0);
            x += Advances[i];
        }
        sk_font_delete(font);
        return sk_textblob_builder_make(Builder);
    }
}

public sealed class Line
{
    internal readonly List<Run> Runs = [];
    public double Width, Size, Baseline;
}

/// <summary>A font.</summary>
sealed unsafe class Face(nint typeface)
{
    public readonly nint Typeface = typeface;
    public readonly int Units = sk_typeface_get_units_per_em(typeface);
    readonly byte[] _widths = Table(typeface, "hmtx"u8);
    readonly int _widthCount = Table(typeface, "hhea"u8) is { Length: >= 36 } t ? t[34] << 8 | t[35] : 0;
    nint _shaper;

    static uint Tag(ReadOnlySpan<byte> name) => (uint)(name[0] << 24 | name[1] << 16 | name[2] << 8 | name[3]);

    static byte[] Table(nint typeface, ReadOnlySpan<byte> name)
    {
        nint data = sk_typeface_copy_table_data(typeface, Tag(name));
        if (data == 0) return [];
        var table = new ReadOnlySpan<byte>(sk_data_get_data(data), (int)sk_data_get_size(data)).ToArray();
        sk_data_unref(data);
        return table;
    }

    public ushort Glyph(int letter) => sk_typeface_unichar_to_glyph(Typeface, letter);

    /// <summary>In units of the font.</summary>
    public int Advance(ushort glyph)
    {
        int at = Math.Min(glyph, _widthCount - 1) * 4;
        return at >= 0 && at + 1 < _widths.Length ? _widths[at] << 8 | _widths[at + 1] : 0;
    }

    /// <summary>Its font for HarfBuzz.</summary>
    public nint Shaper
    {
        get
        {
            if (_shaper != 0) return _shaper;
            nint face = hb_face_create_for_tables(&ReadTable, Typeface, 0);
            hb_face_set_upem(face, (uint)Units);
            _shaper = hb_font_create(face);
            hb_ot_font_set_funcs(_shaper);
            return _shaper;
        }
    }

    [UnmanagedCallersOnly]
    static nint ReadTable(nint face, uint tag, nint typeface)
    {
        nint data = sk_typeface_copy_table_data(typeface, tag);
        return data == 0 ? 0 : hb_blob_create(sk_data_get_data(data), (uint)sk_data_get_size(data), 1 /* read only */, data, DropData);
    }
}

/// <summary>Used by the UI thread only.</summary>
public static unsafe class Letters
{
    // Selawik is Microsoft's open font with the widths of Segoe UI, so the panels look as on Windows.
    static readonly nint Fonts = sk_fontmgr_ref_default();
    static readonly Face Normal = Load("Regular"), Strong = Load("Strong");
    const double Ascent = 2027;

    static Face Load(string name)
    {
        using var stream = (UnmanagedMemoryStream)typeof(Letters).Assembly.GetManifestResourceStream(name)!;
        nint data = sk_data_new_with_copy(stream.PositionPointer, (nint)stream.Length);
        nint typeface = sk_fontmgr_create_from_data(Fonts, data, 0);
        sk_data_unref(data);
        return new Face(typeface);
    }

    static Face Of(TextStyle st) => st.Strong ? Strong : Normal;

    static double Baseline(TextStyle st) => Ascent * (st.Size / Of(st).Units);

    /// <summary>The place of a baseline is already right here.</summary>
    public static double ByTop(double y, TextStyle _) => y;

    /// <summary>With maxWidth, a text that is too long ends with "…".</summary>
    public static Line Lay(string s, TextStyle st, double maxWidth = 0)
    {
        // macOS draws a single dot of the "…" of this font.
        s = s.Replace("…", "...", StringComparison.Ordinal);
        var line = new Line { Size = st.Size, Baseline = Baseline(st) };
        var face = Of(st);
        if (Plain(s, face, st.Size) is { } plain) line.Runs.Add(plain);
        else if (s.Length > 0) Shape(line.Runs, s, face, st.Size);

        double width = Width(line.Runs), trailing = 0;
        if (maxWidth > 0)
            for (int i = s.Length - 1; i >= 0 && s[i] == ' '; i--) trailing += face.Advance(face.Glyph(' ')) * (st.Size / face.Units);
        if (maxWidth > 0 && width - trailing > maxWidth + Close)
        {
            var dots = Plain("...", face, st.Size)!;
            if (maxWidth < dots.Width) line.Runs.Clear();
            else
            {
                Cut(line.Runs, maxWidth - dots.Width);
                line.Runs.Add(dots);
            }
            width = Width(line.Runs);
        }
        line.Width = width;
        Order(line.Runs);
        return line;
    }

    const double Close = 1e-12;

    static double Width(List<Run> runs)
    {
        double width = 0;
        foreach (var run in runs) width += run.Width;
        return width;
    }

    /// <summary>Keeps the letters that fit.</summary>
    static void Cut(List<Run> runs, double room)
    {
        for (int r = 0; r < runs.Count; r++)
        {
            var run = runs[r];
            double width = run.Width;
            if (width <= room)
            {
                room -= width;
                continue;
            }
            // Glyphs of the same letters stay together.
            int count = run.Glyphs.Length, kept = 0;
            double sum = 0;
            for (int i = 0; i < count;)
            {
                int next = i;
                for (; next < count && run.Letters[At(next)] == run.Letters[At(i)]; next++) sum += run.Advances[At(next)];
                if (sum > room + Close) break;
                kept = i = next;
            }
            int At(int i) => run.RightToLeft ? count - 1 - i : i;
            runs.RemoveRange(r, runs.Count - r);
            if (kept == 0) return;
            var range = run.RightToLeft ? (count - kept)..count : ..kept;
            runs.Add(new Run
            {
                Face = run.Face, Glyphs = run.Glyphs[range], Letters = run.Letters[range], Advances = run.Advances[range], Offsets = run.Offsets?[range], Level = run.Level,
            });
            return;
        }
    }

    // ---- letters that only follow each other ----

    /// <summary>In our fonts these never join, move or change with their neighbours.</summary>
    static bool IsPlain(char c) => c is >= ' ' and < '\u007f' or >= '\u00a0' and < '\u0180' and not '\u00ad' or '–' or '—' or '…' or '€' or '’' or '‘' or '“' or '”';

    static Run? Plain(string s, Face face, double size)
    {
        if (s.Length == 0) return null;
        double scale = size / face.Units;
        var run = new Run { Face = face, Glyphs = new ushort[s.Length], Letters = new int[s.Length], Advances = new double[s.Length] };
        for (int i = 0; i < s.Length; i++)
        {
            ushort glyph = IsPlain(s[i]) ? face.Glyph(s[i]) : (ushort)0;
            if (glyph == 0) return null;
            (run.Glyphs[i], run.Letters[i], run.Advances[i]) = (glyph, i, face.Advance(glyph) * scale);
        }
        return run;
    }

    // ---- any other text: the fonts of the system, and HarfBuzz ----

    static readonly List<(string Name, Face Face)> Others = []; // by name
    static nint _buffer, _language, _anyStyle;

    static void Shape(List<Run> runs, string s, Face main, double size)
    {
        Face? previous = null;
        var levels = Levels(s);
        for (int start = 0; start < s.Length;)
        {
            int end = start + 1;
            while (end < s.Length && levels[end] == levels[start]) end++;
            var text = s.AsSpan(start..end);
            // First with every mark of the letters, then without.
            int length = 0;
            Face face = main;
            for (int pass = 0; pass < 2 && length == 0; pass++)
            {
                length = Covered(text, face = main, null, pass == 0);
                if (length == 0 && previous is not null) length = Covered(text, face = previous, main, pass == 0);
                if (length == 0 && Match(text, main) is { } other) length = Covered(text, face = other, main, pass == 0);
            }
            if (length == 0) (length, face) = (StringInfo.GetNextTextElementLength(text), main);
            if (!text[..length].IsWhiteSpace()) previous = face;
            runs.Add(Shape(s, start, length, face, size, levels[start]));
            start += length;
        }
    }

    /// <summary>The length of the text that this font can draw, and that the main font cannot.</summary>
    static int Covered(ReadOnlySpan<char> text, Face face, Face? main, bool marks)
    {
        int length = 0;
        while (length < text.Length)
        {
            int next = StringInfo.GetNextTextElementLength(text[length..]);
            var letter = text.Slice(length, next);
            if (!Has(face, letter, marks) || (main is not null && Has(main, letter, marks))) break;
            length += next;
        }
        return length;
    }

    static bool Has(Face face, ReadOnlySpan<char> letter, bool marks)
    {
        foreach (var rune in letter.EnumerateRunes())
        {
            // Joiners and variants draw nothing by themselves.
            if (rune.Value is 0xad or >= 0x200b and < 0x2010 or 0x2060 or 0xfeff or >= 0xfe00 and < 0xfe10) continue;
            if (face.Glyph(rune.Value) == 0) return false;
            if (!marks) break;
        }
        return true;
    }

    /// <summary>A font of the system for the first letter that the main font does not have.</summary>
    static Face? Match(ReadOnlySpan<char> text, Face main)
    {
        int letter = 0;
        foreach (var rune in text[..StringInfo.GetNextTextElementLength(text)].EnumerateRunes())
        {
            letter = rune.Value;
            if (main.Glyph(letter) == 0) break;
        }
        // First one that is already in use.
        foreach (var (_, known) in Others)
            if (known.Glyph(letter) != 0) return known;
        if (_anyStyle == 0) _anyStyle = sk_fontstyle_new(400, 5, 0);
        nint typeface;
        byte nothing = 0;
        nint language = (nint)(&nothing);
        fixed (byte* family = "Selawik\0"u8) typeface = sk_fontmgr_match_family_style_character(Fonts, (nint)family, _anyStyle, &language, 1, letter);
        if (typeface == 0) return null;
        nint text8 = sk_typeface_get_family_name(typeface);
        string name = Marshal.PtrToStringUTF8(sk_string_get_c_str(text8)) ?? "";
        sk_string_destructor(text8);
        var face = new Face(typeface);
        int at = Others.FindIndex(o => string.CompareOrdinal(o.Name, name) > 0);
        Others.Insert(at < 0 ? Others.Count : at, (name, face));
        return face;
    }

    static Run Shape(string s, int start, int length, Face face, double size, int level)
    {
        if (_buffer == 0)
        {
            _buffer = hb_buffer_create();
            fixed (byte* name = "iv"u8) _language = hb_language_from_string(name, 2); // no language
        }
        hb_buffer_reset(_buffer);
        fixed (char* text = s) hb_buffer_add_utf16(_buffer, text, s.Length, (uint)start, length);
        hb_buffer_guess_segment_properties(_buffer);
        hb_buffer_set_direction(_buffer, 4 | level & 1);
        hb_buffer_set_language(_buffer, _language);
        hb_shape(face.Shaper, _buffer, 0, 0);

        uint count;
        var glyphs = hb_buffer_get_glyph_infos(_buffer, &count);
        var places = hb_buffer_get_glyph_positions(_buffer, &count);
        double scale = size / face.Units;
        var run = new Run { Face = face, Glyphs = new ushort[count], Letters = new int[count], Advances = new double[count], Offsets = new Spot[count], Level = level };
        for (int i = 0; i < count; i++)
        {
            (run.Glyphs[i], run.Letters[i], run.Advances[i]) = ((ushort)glyphs[i].Number, (int)glyphs[i].Cluster, places[i].Advance * scale);
            run.Offsets[i] = new Spot(places[i].X * scale, -places[i].Y * scale);
        }
        return run;
    }

    // ---- languages written from the right ----

    /// <summary>Odd where the text goes to the left. shortcut: the main rules of Unicode, without brackets and marks of direction.</summary>
    static int[] Levels(string s)
    {
        var levels = new int[s.Length];
        if (!s.Any(IsRightToLeft)) return levels;
        const int unknown = -1;
        int strong = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (IsRightToLeft(c)) levels[i] = strong = 1;
            else if (i > 0 && char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format) levels[i] = levels[i - 1];
            else if (char.IsDigit(c)) levels[i] = strong * 2;
            else if (char.IsLetter(c) || char.IsSurrogate(c)) levels[i] = strong = 0;
            else levels[i] = unknown;
        }
        for (int i = 0; i < s.Length; i++)
        {
            if (levels[i] != unknown) continue;
            int end = i;
            while (end < s.Length && levels[end] == unknown) end++;
            // Between two words of such a language, a number included. A point or a comma inside a number is part of it.
            int before = i > 0 ? levels[i - 1] : 0, after = end < s.Length ? levels[end] : 0;
            int level = before == 2 && after == 2 && end == i + 1 && (s[i] is '.' or ',' or ':') ? 2 : before > 0 && after > 0 ? 1 : 0;
            for (; i < end; i++) levels[i] = level;
            i--;
        }
        return levels;
    }

    static bool IsRightToLeft(char c) => c is >= '\u0590' and < '\u0900' or '\u200f' or >= '\ufb1d' and < '\ufe00' or >= '\ufe70' and < '\uff00' && char.GetUnicodeCategory(c) is not UnicodeCategory.DecimalDigitNumber;

    /// <summary>From the order of reading to the order on the screen.</summary>
    static void Order(List<Run> runs)
    {
        for (int level = 2; level > 0; level--)
            for (int i = 0; i < runs.Count; i++)
            {
                int end = i;
                while (end < runs.Count && runs[end].Level >= level) end++;
                if (end > i) runs.Reverse(i, end - i);
                i = end;
            }
    }
}
