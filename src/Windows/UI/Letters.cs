using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TaskbarStats.UI;

// Text by DirectWrite, called without any wrapper. Widths, shortening and blending of the letters are those of WPF
// (github.com/dotnet/wpf, MIT licence), so the text keeps the exact look of versions up to 1.7.0.

/// <summary>Letters of one font on one line.</summary>
public sealed unsafe class Run
{
    public required Face Face;
    public required ushort[] Glyphs;
    public required float[] Advances;
    public float[]? Offsets;
    public int Level;
    /// <summary>From the start of the line, in 1/300 of a unit.</summary>
    public int Start;
}

/// <summary>A line of text ready to draw. Sizes are in units of 1/96 inch.</summary>
public sealed class Line
{
    public readonly List<Run> Runs = [];
    public double Width, Size;
    /// <summary>For an opaque background: the red, green and blue parts of the pixels have their own places.</summary>
    public bool ClearType;
}

/// <summary>A font in one weight.</summary>
public sealed unsafe class Face
{
    public readonly nint Pointer;
    readonly ushort _unitsPerEm;
    readonly double _baseline, _height;
    readonly Dictionary<char, (ushort Glyph, ushort Advance)> _letters = [];

    public Face(nint face)
    {
        Pointer = face;
        // designUnitsPerEm, ascent, descent, lineGap (signed), ...
        var metrics = stackalloc ushort[10];
        ((delegate* unmanaged<nint, ushort*, void>)Com.Method(face, 8))(face, metrics);
        _unitsPerEm = metrics[0];
        _baseline = (metrics[1] + (short)metrics[3] * 0.5) / metrics[0];
        _height = (metrics[1] + metrics[2] + (short)metrics[3]) / (double)metrics[0];
        void* table, context;
        uint size;
        int exists;
        if (((delegate* unmanaged<nint, uint, void**, uint*, void**, int*, int>)Com.Method(face, 12))(face, 0x534F5047 /* GPOS */, &table, &size, &context, &exists) < 0 || exists == 0) return;
        IsShaped = true;
        ((delegate* unmanaged<nint, void*, void>)Com.Method(face, 13))(face, context);
    }

    /// <summary>The font moves some letters closer to each other.</summary>
    public readonly bool IsShaped;

    public double LineHeight(double size) => Letters.Rounded(size * _height);

    public double Baseline(double size) => Letters.Rounded(size * _baseline);

    /// <summary>Glyph 0: the font does not have this letter.</summary>
    public (ushort Glyph, ushort Advance) Letter(char c)
    {
        if (_letters.TryGetValue(c, out var letter)) return letter;
        uint code = c;
        ushort glyph;
        var metrics = stackalloc int[7];
        ((delegate* unmanaged<nint, uint*, uint, ushort*, int>)Com.Method(Pointer, 11))(Pointer, &code, 1, &glyph);
        ((delegate* unmanaged<nint, ushort*, uint, int*, int, int>)Com.Method(Pointer, 10))(Pointer, &glyph, 1, metrics, 0);
        return _letters[c] = (glyph, (ushort)metrics[1]);
    }

    public int Advance(char c, double size) => (int)Math.Round(Letter(c).Advance * (size * Letters.Ideal / _unitsPerEm));
}

static unsafe class Com
{
    public static void* Method(nint o, int index) => (*(void***)o)[index];

    public static void Release(nint o)
    {
        if (o != 0) ((delegate* unmanaged<nint, uint>)Method(o, 2))(o);
    }

    public static void Check(int result) => Marshal.ThrowExceptionForHR(result);
}

/// <summary>Used by the UI thread only.</summary>
public static unsafe class Letters
{
    /// <summary>Widths are whole numbers of 1/300 of a unit.</summary>
    public const double Ideal = 300;

    /// <summary>Pictures for the build are drawn without the gamma of the screen, as WPF does.</summary>
    public static bool OnScreen = true;

    static readonly string[] Families = ["Segoe UI Variable Text", "Segoe UI"];
    static readonly nint Factory = CreateFactory();
    /// <summary>The same one, where Windows can draw letters without moving them to whole pixels. 0 before Windows 8.1.</summary>
    static readonly nint Smooth = FindSmooth();
    static readonly string Family = "Segoe UI";
    static readonly Face Normal, Strong;
    static readonly bool HasClearType;
    static readonly int Geometry;
    static readonly nint Parameters;
    static readonly (byte A, byte B)[] Gamma = new (byte, byte)[256];
    static int _gamma = -1;
    static readonly byte[] Contrast = new byte[256];
    static float _contrast = float.NaN;
    static byte[] _alpha = [];

    static Letters()
    {
        nint fonts, parameters;
        Com.Check(((delegate* unmanaged<nint, nint*, int, int>)Com.Method(Factory, 3))(Factory, &fonts, 0));
        uint index = 0;
        foreach (string family in Families)
        {
            int exists;
            fixed (char* name = family)
                ((delegate* unmanaged<nint, char*, uint*, int*, int>)Com.Method(fonts, 5))(fonts, name, &index, &exists);
            if (exists == 0) continue;
            Family = family;
            break;
        }
        Normal = Find(fonts, index, 400);
        Strong = Find(fonts, index, 600);
        Com.Release(fonts);
        int smoothing = 0, kind = 1;
        Win32.SystemParametersInfoW(0x4A /* SPI_GETFONTSMOOTHING */, 0, &smoothing, 0);
        Win32.SystemParametersInfoW(0x200A /* SPI_GETFONTSMOOTHINGTYPE */, 0, &kind, 0);
        HasClearType = smoothing != 0 && kind == 2;
        Com.Check(((delegate* unmanaged<nint, nint*, int>)Com.Method(Factory, 10))(Factory, &parameters));
        Parameters = parameters;
        Geometry = ((delegate* unmanaged<nint, int>)Com.Method(parameters, 6))(parameters);
    }

    /// <summary>The font of the menus of Windows, in the usual weight.</summary>
    public static Face Other(string family)
    {
        nint fonts;
        uint index = 0;
        int exists = 0;
        Com.Check(((delegate* unmanaged<nint, nint*, int, int>)Com.Method(Factory, 3))(Factory, &fonts, 0));
        fixed (char* name = family)
            ((delegate* unmanaged<nint, char*, uint*, int*, int>)Com.Method(fonts, 5))(fonts, name, &index, &exists);
        var face = exists == 0 ? Normal : Find(fonts, index, 400);
        Com.Release(fonts);
        return face;
    }

    static nint CreateFactory()
    {
        nint factory;
        var id = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
        Com.Check(DWriteCreateFactory(0, &id, &factory));
        return factory;
    }

    static nint FindSmooth()
    {
        nint factory = 0;
        var id = new Guid("0439fc60-ca44-4994-8dee-3a9af7b732ec"); // IDWriteFactory2
        _ = ((delegate* unmanaged<nint, Guid*, nint*, int>)Com.Method(Factory, 0))(Factory, &id, &factory);
        return factory;
    }

    static Face Find(nint fonts, uint index, int weight)
    {
        nint family, font, face;
        if (((delegate* unmanaged<nint, uint, nint*, int>)Com.Method(fonts, 4))(fonts, index, &family) < 0)
            Com.Check(((delegate* unmanaged<nint, uint, nint*, int>)Com.Method(fonts, 4))(fonts, 0, &family));
        Com.Check(((delegate* unmanaged<nint, int, int, int, nint*, int>)Com.Method(family, 7))(family, weight, 5, 0, &font));
        Com.Check(((delegate* unmanaged<nint, nint*, int>)Com.Method(font, 13))(font, &face));
        Com.Release(font);
        Com.Release(family);
        return new Face(face);
    }

    static Face Of(TextStyle st) => st.Strong ? Strong : Normal;

    public static double Baseline(TextStyle st) => Of(st).Baseline(st.Size);

    /// <summary>The place of a baseline as WPF gets it, from the top of the line: a half pixel may then round the other way.</summary>
    public static double ByTop(double y, TextStyle st) => y - Baseline(st) + Baseline(st);

    static int ToIdeal(double v) => v > 0 ? Math.Max(1, (int)Math.Round(v * Ideal)) : (int)Math.Round(v * Ideal);

    static double ToReal(double ideal) => ideal > 0 ? Math.Max(ideal * (1 / Ideal), 1 / Ideal) : ideal * (1 / Ideal);

    public static double Rounded(double v) => ToReal(ToIdeal(v));

    // ---- lines ----

    /// <summary>With maxWidth, a text that is too long ends with "…".</summary>
    public static Line Lay(string s, TextStyle st, double maxWidth = 0) => Lay(s, st, maxWidth, Of(st), Family);

    public static Line Lay(string s, TextStyle st, double maxWidth, Face face, string family)
    {
        int limit = maxWidth > 0 ? Math.Max(1, (int)Math.Floor(maxWidth * Ideal)) : int.MaxValue;
        if (!face.IsShaped && Simple(s, st, face, limit) is { } simple) return simple;

        var line = new Line { Size = st.Size };
        Shape(line, s, st, family);
        int width = Measure(line);
        if (width > limit)
        {
            int dots = face.Advance('…', st.Size);
            double dotsWidth = dots * (1 / Ideal);
            width = Cut(line, ToIdeal(maxWidth - dotsWidth));
            line.Runs.Add(new Run { Face = face, Glyphs = [face.Letter('…').Glyph], Advances = [(float)dotsWidth], Start = width });
            width += dots;
        }
        line.Width = ToReal(width);
        return line;
    }

    /// <summary>Text without anything special keeps the plain width of each letter.</summary>
    static Line? Simple(string s, TextStyle st, Face face, int limit)
    {
        int width = 0, trailing = 0;
        foreach (char c in s)
        {
            if (IsComplex(c) || face.Letter(c).Glyph == 0) return null;
            int advance = face.Advance(c, st.Size);
            width += advance;
            trailing = c == ' ' ? trailing + advance : 0;
        }
        if (width - trailing > limit) return null;
        var line = new Line { Size = st.Size, Width = ToReal(width) };
        if (s.Length == 0) return line;
        var glyphs = new ushort[s.Length];
        var advances = new float[s.Length];
        for (int i = 0; i < s.Length; i++)
        {
            glyphs[i] = face.Letter(s[i]).Glyph;
            advances[i] = Thousandths(face.Advance(s[i], st.Size), st.Size);
        }
        line.Runs.Add(new Run { Face = face, Glyphs = glyphs, Advances = advances });
        return line;
    }

    static float Thousandths(int ideal, double size) => (float)(Math.Round(ToReal(ideal) / size * 1000) * 0.001 * size);

    /// <summary>Letters that join, combine or run from right to left.</summary>
    static bool IsComplex(char c) => c is >= '\u0300' and < '\u0370' or >= '\u0590' and < '\u1100' or >= '\u1700' and < '\u1e00' or >= '\ud800' and < '\uf900' or >= '\ufb1d' or < ' ';

    /// <summary>Widths become whole. They wait in Advances, then get their final value here. Returns the total.</summary>
    static int Measure(Line line)
    {
        int width = 0;
        foreach (var run in line.Runs)
        {
            run.Start = width;
            for (int i = 0; i < run.Advances.Length; i++)
            {
                int advance = (int)Math.Round(run.Advances[i] * Ideal);
                run.Advances[i] = Thousandths(advance, line.Size);
                width += advance;
            }
            if (run.Offsets is { } offsets)
                for (int i = 0; i < offsets.Length; i++) offsets[i] = Thousandths((int)(offsets[i] * Ideal), line.Size);
        }
        return width;
    }

    /// <summary>Keeps the letters that fit. Returns their width.</summary>
    static int Cut(Line line, int limit)
    {
        int width = 0;
        for (int r = 0; r < line.Runs.Count; r++)
        {
            var run = line.Runs[r];
            for (int i = 0; i < run.Advances.Length; i++)
            {
                int advance = (int)Math.Round(run.Advances[i] * Ideal);
                if (width + advance <= limit)
                {
                    width += advance;
                    continue;
                }
                line.Runs.RemoveRange(r, line.Runs.Count - r);
                if (i > 0)
                    line.Runs.Add(new Run
                    {
                        Face = run.Face, Glyphs = run.Glyphs[..i], Advances = run.Advances[..i], Offsets = run.Offsets?[..(2 * i)], Level = run.Level, Start = run.Start,
                    });
                return width;
            }
        }
        return width;
    }

    // ---- any other text, through a DirectWrite layout ----

    static readonly nint Listener = CreateListener();
    static readonly Dictionary<nint, Face> Others = [];
    static Line? _target;

    static void Shape(Line line, string s, TextStyle st, string familyName)
    {
        nint format = 0, layout = 0;
        try
        {
            fixed (char* family = familyName, text = s, locale = "")
            {
                Com.Check(((delegate* unmanaged<nint, char*, nint, int, int, int, float, char*, nint*, int>)Com.Method(Factory, 15))
                    (Factory, family, 0, st.Strong ? 600 : 400, 0, 5, (float)st.Size, locale, &format));
                ((delegate* unmanaged<nint, int, int>)Com.Method(format, 5))(format, 1); // no wrap
                Com.Check(((delegate* unmanaged<nint, char*, uint, nint, float, float, nint*, int>)Com.Method(Factory, 18))
                    (Factory, text, (uint)s.Length, format, 0, 0, &layout));
            }
            _target = line;
            Com.Check(((delegate* unmanaged<nint, nint, nint, float, float, int>)Com.Method(layout, 58))(layout, 0, Listener, 0, 0));
        }
        finally
        {
            _target = null;
            Com.Release(layout);
            Com.Release(format);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GlyphRun
    {
        public nint Face;
        public float Size;
        public int Count;
        public ushort* Glyphs;
        public float* Advances;
        public float* Offsets;
        public int Sideways, Level;
    }

    static nint CreateListener()
    {
        var methods = (void**)NativeMemory.Alloc(10, (nuint)sizeof(nint));
        methods[0] = (delegate* unmanaged<nint, Guid*, nint*, int>)&QueryInterface;
        methods[1] = methods[2] = (delegate* unmanaged<nint, uint>)&Count;
        methods[3] = (delegate* unmanaged<nint, nint, int*, int>)&IsSnappingDisabled;
        methods[4] = (delegate* unmanaged<nint, nint, float*, int>)&GetTransform;
        methods[5] = (delegate* unmanaged<nint, nint, float*, int>)&GetPixelsPerDip;
        methods[6] = (delegate* unmanaged<nint, nint, float, float, int, GlyphRun*, nint, nint, int>)&OnRun;
        methods[7] = methods[8] = (delegate* unmanaged<nint, nint, float, float, nint, nint, int>)&OnLine;
        methods[9] = (delegate* unmanaged<nint, nint, float, float, nint, int, int, nint, int>)&OnObject;
        var o = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
        *o = (nint)methods;
        return (nint)o;
    }

    [UnmanagedCallersOnly]
    static int QueryInterface(nint self, Guid* id, nint* result)
    {
        // Only what the table has: IUnknown, IDWritePixelSnapping and IDWriteTextRenderer.
        bool known = *id == new Guid("00000000-0000-0000-C000-000000000046") || *id == new Guid("eaf3a2da-ecf4-4d24-b644-b34f6842024b")
            || *id == new Guid("ef8a8135-5cc6-45fe-8825-c5a0724eb819");
        *result = known ? self : 0;
        return known ? 0 : unchecked((int)0x80004002); // E_NOINTERFACE
    }

    [UnmanagedCallersOnly] static uint Count(nint self) => 1;

    [UnmanagedCallersOnly]
    static int IsSnappingDisabled(nint self, nint context, int* disabled)
    {
        *disabled = 1;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetTransform(nint self, nint context, float* m)
    {
        for (int i = 0; i < 6; i++) m[i] = i is 0 or 3 ? 1 : 0;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int GetPixelsPerDip(nint self, nint context, float* value)
    {
        *value = 1;
        return 0;
    }

    [UnmanagedCallersOnly]
    static int OnRun(nint self, nint context, float x, float y, int mode, GlyphRun* run, nint description, nint effect)
    {
        if (run->Count == 0) return 0;
        if (!Others.TryGetValue(run->Face, out var face))
        {
            ((delegate* unmanaged<nint, uint>)Com.Method(run->Face, 1))(run->Face);
            Others[run->Face] = face = new Face(run->Face);
        }
        _target!.Runs.Add(new Run
        {
            Face = face, Glyphs = new Span<ushort>(run->Glyphs, run->Count).ToArray(), Advances = new Span<float>(run->Advances, run->Count).ToArray(),
            Offsets = run->Offsets == null ? null : new Span<float>(run->Offsets, run->Count * 2).ToArray(), Level = run->Level,
        });
        return 0;
    }

    [UnmanagedCallersOnly] static int OnLine(nint self, nint context, float x, float y, nint line, nint effect) => 0;

    [UnmanagedCallersOnly] static int OnObject(nint self, nint context, float x, float y, nint o, int sideways, int rightToLeft, nint effect) => 0;

    // ---- drawing ----

    /// <summary>x and y: start of the line and its baseline, in the units of the text.</summary>
    public static void Draw(Surface target, Line line, double x, double y, Place place, uint color)
    {
        foreach (var run in line.Runs)
        {
            double start = ToReal(run.Start) + x;
            if ((run.Level & 1) != 0)
                foreach (float advance in run.Advances) start += advance;
            Draw(target, run, line.Size, (float)start, (float)y, place, color, line.ClearType && HasClearType);
        }
    }

    static void Draw(Surface target, Run run, double size, float x, float y, Place place, uint color, bool clearType)
    {
        if (color >> 24 == 0) return;
        if (!clearType && Smooth != 0 && DrawSmooth(target, run, (float)size, x * place.Scale + place.X, MathF.Round(y * place.Scale + place.Y), place.Scale, color)) return;
        // The same steps in 32 bits as WPF, because their rounding shows.
        float em = (float)size, scale = em * place.Scale, scaleY = scale * scale / scale;
        int mode;
        if (((delegate* unmanaged<nint, float, float, int, nint, int*, int>)Com.Method(run.Face.Pointer, 15))
            (run.Face.Pointer, em, Math.Max(scale / em, scaleY / em), 0, Parameters, &mode) < 0) mode = 4; // DWRITE_RENDERING_MODE_CLEARTYPE_NATURAL

        // The letters, three values for each pixel.
        nint analysis = 0;
        int left, top, right, bottom, width, height;
        bool smooth;
        float blue;
        fixed (ushort* glyphs = run.Glyphs)
        fixed (float* advances = run.Advances, offsets = run.Offsets)
        {
            var glyphRun = new GlyphRun { Face = run.Face.Pointer, Size = em, Count = run.Glyphs.Length, Glyphs = glyphs, Advances = advances, Offsets = offsets, Level = run.Level };
            float* matrix = stackalloc float[6] { scale / em, 0, 0, scaleY / em, 0, 0 };
            if (((delegate* unmanaged<nint, GlyphRun*, float, float*, int, int, float, float, nint*, int>)Com.Method(Factory, 23))
                (Factory, &glyphRun, 1, matrix, mode, 0, 0, 0, &analysis) < 0) return;
        }
        try
        {
            var bounds = stackalloc int[4];
            int kind = 1;
            var getBounds = (delegate* unmanaged<nint, int, int*, int>)Com.Method(analysis, 3);
            if (getBounds(analysis, kind, bounds) < 0) return;
            if (bounds[2] <= bounds[0] || bounds[3] <= bounds[1])
            {
                kind = 0;
                if (getBounds(analysis, kind, bounds) < 0 || bounds[2] <= bounds[0] || bounds[3] <= bounds[1]) return;
            }
            smooth = kind == 1;
            width = (bounds[2] - bounds[0]) * 3;
            height = bounds[3] - bounds[1];
            int bytes = kind == 1 ? width * height : width / 3 * height;
            if (_alpha.Length < width * height) _alpha = new byte[width * height];
            fixed (byte* alpha = _alpha)
                if (((delegate* unmanaged<nint, int, int*, byte*, uint, int>)Com.Method(analysis, 4))(analysis, kind, bounds, alpha, (uint)bytes) < 0) return;
            (left, top, right, bottom) = (bounds[0] * 3, bounds[1], bounds[2] * 3, bounds[3]);
            float gamma, contrast, level;
            if (((delegate* unmanaged<nint, nint, float*, float*, float*, int>)Com.Method(analysis, 5))(analysis, Parameters, &gamma, &contrast, &level) < 0) return;
            blue = level * (float)(1.0 / 3) * (Geometry == 2 /* BGR */ ? -1 : 1);
            SetGamma(gamma < 1 || !OnScreen ? 0 : Math.Min(12, (int)((gamma - 1f) * 10f)));
            if (kind == 1) ApplyContrast(contrast, width * height);
            else
                for (int i = bytes - 1; i >= 0; i--) _alpha[3 * i] = _alpha[3 * i + 1] = _alpha[3 * i + 2] = _alpha[i];
        }
        finally { Com.Release(analysis); }

        // The place of the letters in pixels.
        float inverse = 1f / (scale * scaleY), ratioX = scaleY * inverse * scale, ratioY = scale * inverse * scale;
        float shiftX = x * place.Scale + place.X, shiftY = MathF.Round(y * place.Scale + place.Y);
        if (!smooth) shiftX = MathF.Floor(shiftX + 0.5f);
        float l = (float)(left * (1.0 / 3)), r = (float)(right * (1.0 / 3));
        var (x0, x1) = Pixels(l * ratioX + shiftX, r * ratioX + shiftX, target.X, target.X + target.Width);
        var (y0, y1) = Pixels(top * ratioY + shiftY, bottom * ratioY + shiftY, target.Y, target.Y + target.Height);
        if (x0 >= x1) return;
        if (ratioX == 1 && ratioY == 1 && !(clearType && !(Geometry == 1 && MathF.Abs(blue - 1f / 3) < 1e-6f)))
        {
            float offset = -3 * shiftX - left + 1;
            int first = (int)MathF.Floor(offset), fraction = (int)MathF.Floor((offset - first) * 0x10000), row = -(int)shiftY - top;
            for (int py = y0; py < y1; py++)
            {
                int t = py + row;
                if ((uint)t >= (uint)height) continue;
                var alphas = _alpha.AsSpan(t * width, width);
                uint* pixels = target.Row(py);
                int s = x0 * 3 + first;
                for (int px = x0; px < x1; px++, s += 3)
                {
                    int a0 = (uint)s < (uint)width ? alphas[s] : 0, a1 = (uint)(s + 1) < (uint)width ? alphas[s + 1] : 0;
                    int green = a0 + ((a1 - a0) * fraction >> 16);
                    if (!clearType) Blend((uint)green, color, ref pixels[px]);
                    else
                    {
                        int before = (uint)(s - 1) < (uint)width ? alphas[s - 1] : 0, after = (uint)(s + 2) < (uint)width ? alphas[s + 2] : 0;
                        Blend((uint)(before + ((a0 - before) * fraction >> 16)), (uint)green, (uint)(a1 + ((after - a1) * fraction >> 16)), color, ref pixels[px]);
                    }
                }
            }
            return;
        }

        // The inverse of the matrix, then to the letters. Counted from the corner of the layer.
        shiftX -= target.X;
        shiftY -= target.Y;
        float back = 1f / (ratioX * ratioY), toX = ratioY * back * 3, toY = ratioX * back;
        float fromX = -shiftX * ratioY * back * 3 + -(float)left, fromY = -(ratioX * shiftY) * back + -(float)top;
        int stepS = (int)(toX * 0x10000), stepT = (int)(toY * 0x10000);
        int shift = (int)(toX * (blue * 0x10000));
        int startS = (int)(fromX * 0x10000 + toX * 0x8000) - 0x8000, startT = (int)(fromY * 0x10000 + toY * 0x8000) - 0x8000;
        for (int py = y0; py < y1; py++)
        {
            int t = (py - target.Y) * stepT + startT, it = t >> 16, rt = t & 0xffff;
            uint* pixels = target.Row(py);
            for (int px = x0; px < x1; px++)
            {
                int s = (px - target.X) * stepS + startS;
                if (clearType) Blend(Mix(s - shift), Mix(s), Mix(s + shift), color, ref pixels[px]);
                else Blend(Mix(s), color, ref pixels[px]);
            }

            uint Mix(int s)
            {
                int i = s >> 16, rs = s & 0xffff;
                int a = At(i, it), b = At(i + 1, it), c = At(i, it + 1), d = At(i + 1, it + 1);
                a += (b - a) * rs >> 16;
                c += (d - c) * rs >> 16;
                return (uint)(a + ((c - a) * rt >> 16));
            }
        }

        int At(int i, int j) => (uint)i < (uint)width && (uint)j < (uint)height ? _alpha[j * width + i] : 0;
    }

    /// <summary>In pixels for each em. Bigger letters are sharp wherever they are.</summary>
    const float Large = 26;

    /// <summary>How far a letter may move, in pixels, and what each pixel costs it in sharpness.</summary>
    const float Far = 0.375f, Cost = 0.3f;

    /// <summary>A letter at one of four places inside a pixel.</summary>
    readonly record struct Stamp(int X, int Y, int Width, byte[] Alpha, float Sharpness);

    static int _gammaOfSystem = 8;
    static readonly Dictionary<(nint Face, ushort Glyph, float Size), Stamp[]> Stamps = [];

    /// <summary>
    /// Small letters: their heights are fitted to the pixels, and each one moves by a part of a pixel
    /// to where its stems fill whole columns. Anywhere else a stem is spread over two, which looks blurred.
    /// </summary>
    static bool DrawSmall(Surface target, Run run, float size, float x, float y, float scale, uint color)
    {
        for (int i = 0; i < run.Glyphs.Length; x += run.Advances[i++] * scale)
        {
            if (!Stamps.TryGetValue((run.Face.Pointer, run.Glyphs[i], size), out var shapes))
            {
                if (Stamps.Count > 1000) Stamps.Clear();
                shapes = new Stamp[4];
                for (int part = 0; part < 4; part++)
                    if (!Shaped(run.Face.Pointer, run.Glyphs[i], size, part / 4f, out shapes[part])) return false;
                Stamps.Add((run.Face.Pointer, run.Glyphs[i], size), shapes);
            }
            int near = (int)MathF.Round(x * 4), best = near;
            float most = float.MinValue;
            for (int at = near - 2; at <= near + 2; at++)
            {
                float away = MathF.Abs(at / 4f - x), score = shapes[at & 3].Sharpness - away * Cost;
                if (away > Far || score <= most) continue;
                (most, best) = (score, at);
            }
            var shape = shapes[best & 3];
            if (shape.Width == 0) continue;
            SetGamma(OnScreen ? _gammaOfSystem : 0);
            int x0 = (best >> 2) + shape.X, y0 = (int)y + shape.Y, height = shape.Alpha.Length / shape.Width;
            for (int py = Math.Max(y0, target.Y); py < Math.Min(y0 + height, target.Y + target.Height); py++)
            {
                uint* pixels = target.Row(py);
                for (int px = Math.Max(x0, target.X); px < Math.Min(x0 + shape.Width, target.X + target.Width); px++)
                    Blend(shape.Alpha[(py - y0) * shape.Width + px - x0], color, ref pixels[px]);
            }
        }
        return true;
    }

    static bool Shaped(nint face, ushort glyph, float size, float part, out Stamp shape)
    {
        shape = default;
        nint analysis = 0;
        float advance = 0;
        var run = new GlyphRun { Face = face, Size = size, Count = 1, Glyphs = &glyph, Advances = &advance };
        float* matrix = stackalloc float[6] { 1, 0, 0, 1, part, 0 };
        if (((delegate* unmanaged<nint, GlyphRun*, float*, int, int, int, int, float, float, nint*, int>)Com.Method(Smooth, 30))
            (Smooth, &run, matrix, 5 /* NATURAL_SYMMETRIC */, 0 /* natural */, 2 /* fitted to the grid */, 1 /* grayscale */, 0, 0, &analysis) < 0) return false;
        try
        {
            var bounds = stackalloc int[4];
            if (((delegate* unmanaged<nint, int, int*, int>)Com.Method(analysis, 3))(analysis, 0, bounds) < 0) return false;
            int width = bounds[2] - bounds[0], count = width * (bounds[3] - bounds[1]);
            if (count <= 0) return true;
            var alphas = new byte[count];
            fixed (byte* alpha = alphas)
                if (((delegate* unmanaged<nint, int, int*, byte*, uint, int>)Com.Method(analysis, 4))(analysis, 0, bounds, alpha, (uint)count) < 0) return false;
            float sum = 0, squares = 0;
            foreach (byte a in alphas) (sum, squares) = (sum + a, squares + a * a);
            float gamma, contrast, level;
            if (((delegate* unmanaged<nint, nint, float*, float*, float*, int>)Com.Method(analysis, 5))(analysis, Parameters, &gamma, &contrast, &level) < 0) return false;
            _gammaOfSystem = gamma < 1 ? 0 : Math.Min(12, (int)((gamma - 1f) * 10f));
            SetContrast(1); // as Windows does for letters in grays
            foreach (ref byte a in alphas.AsSpan()) a = Contrast[a];
            shape = new Stamp(bounds[0], bounds[1], width, alphas, sum == 0 ? 0 : squares / (sum * 255));
            return true;
        }
        finally { Com.Release(analysis); }
    }

    /// <summary>Letters with their true shapes and places, as on a Mac. x and y are in pixels.</summary>
    static bool DrawSmooth(Surface target, Run run, float em, float x, float y, float scale, uint color)
    {
        if (em * scale < Large && run.Level == 0 && run.Offsets.AsSpan().IndexOfAnyExcept(0) < 0) return DrawSmall(target, run, em * scale, x, y, scale, color);
        float left = MathF.Floor(x);
        nint analysis = 0;
        fixed (ushort* glyphs = run.Glyphs)
        fixed (float* advances = run.Advances, offsets = run.Offsets)
        {
            var glyphRun = new GlyphRun { Face = run.Face.Pointer, Size = em, Count = run.Glyphs.Length, Glyphs = glyphs, Advances = advances, Offsets = offsets, Level = run.Level };
            float* matrix = stackalloc float[6] { scale, 0, 0, scale, x - left, 0 };
            if (((delegate* unmanaged<nint, GlyphRun*, float*, int, int, int, int, float, float, nint*, int>)Com.Method(Smooth, 30))
                (Smooth, &glyphRun, matrix, 5 /* NATURAL_SYMMETRIC */, 0 /* natural */, 1 /* no grid */, 1 /* grayscale */, 0, 0, &analysis) < 0) return false;
        }
        try
        {
            var bounds = stackalloc int[4];
            if (((delegate* unmanaged<nint, int, int*, int>)Com.Method(analysis, 3))(analysis, 0, bounds) < 0) return false;
            int width = bounds[2] - bounds[0], height = bounds[3] - bounds[1];
            if (width <= 0 || height <= 0) return true;
            if (_alpha.Length < width * height) _alpha = new byte[width * height];
            fixed (byte* alpha = _alpha)
                if (((delegate* unmanaged<nint, int, int*, byte*, uint, int>)Com.Method(analysis, 4))(analysis, 0, bounds, alpha, (uint)(width * height)) < 0) return false;
            float gamma, contrast, level;
            if (((delegate* unmanaged<nint, nint, float*, float*, float*, int>)Com.Method(analysis, 5))(analysis, Parameters, &gamma, &contrast, &level) < 0) return false;
            SetGamma(gamma < 1 || !OnScreen ? 0 : Math.Min(12, (int)((gamma - 1f) * 10f)));
            ApplyContrast(contrast, width * height);
            int x0 = (int)left + bounds[0], y0 = (int)y + bounds[1];
            for (int py = Math.Max(y0, target.Y); py < Math.Min(y0 + height, target.Y + target.Height); py++)
            {
                uint* pixels = target.Row(py);
                for (int px = Math.Max(x0, target.X); px < Math.Min(x0 + width, target.X + target.Width); px++)
                    Blend(_alpha[(py - y0) * width + px - x0], color, ref pixels[px]);
            }
            return true;
        }
        finally { Com.Release(analysis); }
    }

    /// <summary>The pixels touched between two places, as the rasterizer sees them.</summary>
    static (int, int) Pixels(float from, float to, int min, int max)
    {
        static int Sample(float v) => ((((int)MathF.Floor((v - 0.5f) * 16f + 0.5f) + 8) << 3) + 15) >> 4;
        return (Math.Max(min, Sample(from) >> 3), Math.Min(max, (Sample(to) + 7) >> 3));
    }

    static void SetGamma(int index)
    {
        if (index == _gamma) return;
        _gamma = index;
        ReadOnlySpan<float> ratios =
        [
            0.0000f, 0.0000f, 0.0000f, 0.0000f,
            0.0166f, -0.0807f, 0.2227f, -0.0751f,
            0.0350f, -0.1760f, 0.4325f, -0.1370f,
            0.0543f, -0.2821f, 0.6302f, -0.1876f,
            0.0739f, -0.3963f, 0.8167f, -0.2287f,
            0.0933f, -0.5161f, 0.9926f, -0.2616f,
            0.1121f, -0.6395f, 1.1588f, -0.2877f,
            0.1300f, -0.7649f, 1.3159f, -0.3080f,
            0.1469f, -0.8911f, 1.4644f, -0.3234f,
            0.1627f, -1.0170f, 1.6051f, -0.3347f,
            0.1773f, -1.1420f, 1.7385f, -0.3426f,
            0.1908f, -1.2652f, 1.8650f, -0.3476f,
            0.2031f, -1.3864f, 1.9851f, -0.3501f,
        ];
        const float norm13 = (float)((double)0x10000 / (255 * 255) * 4), norm24 = (float)((double)0x100 / 255 * 4);
        float g1 = norm13 * (ratios[4 * index] / 4f), g2 = norm24 * (ratios[4 * index + 1] / 4f), g3 = norm13 * (ratios[4 * index + 2] / 4f), g4 = norm24 * (ratios[4 * index + 3] / 4f);
        for (int i = 0; i < 256; i++)
        {
            float a = i * (float)(1.0 / 255), f1 = a + a * (1 - a) * (g2 * a + g4), f2 = a * (1 - a) * (g1 * a + g3);
            Gamma[i] = ((byte)(int)MathF.Floor(f1 * 255 + 0.5f), (byte)(int)MathF.Floor(f2 * 255 + 0.5f));
        }
    }

    static void SetContrast(float k)
    {
        if (k == _contrast) return;
        _contrast = k;
        for (int i = 1; i < 255; i++)
        {
            float a = i * (1f / 255), more = a * (k + 1) / (a * k + 1);
            Contrast[i] = (byte)(more * 255 + 0.5f);
        }
        Contrast[255] = 255;
    }

    static void ApplyContrast(float k, int count)
    {
        SetContrast(k);
        foreach (ref byte a in _alpha.AsSpan(0, count)) a = Contrast[a];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Blend(uint alpha, uint color, ref uint pixel)
    {
        if (alpha == 0) return;
        uint a = color >> 24;
        if ((alpha & a) == 255)
        {
            pixel = color;
            return;
        }
        uint r = (color >> 16) & 255, g = (color >> 8) & 255, b = color & 255;
        if (a != 255)
        {
            uint reciprocal = 255 * 65536 / a;
            r = (r * reciprocal) >> 16;
            g = (g * reciprocal) >> 16;
            b = (b * reciprocal) >> 16;
        }
        alpha = (alpha * a) >> 8;
        var (f1, f2) = Gamma[alpha];
        alpha = f1 + ((f2 * ((r + g + g + b) >> 2)) >> 8);
        uint d = pixel, rest = 255 - alpha;
        pixel = (((d >> 24) * rest >> 8) + alpha) << 24
            | (((d >> 16) & 255) * rest >> 8) + (r * alpha >> 8) << 16
            | (((d >> 8) & 255) * rest >> 8) + (g * alpha >> 8) << 8
            | ((d & 255) * rest >> 8) + (b * alpha >> 8);
    }

    /// <summary>The colour must be opaque.</summary>
    static void Blend(uint alphaR, uint alphaG, uint alphaB, uint color, ref uint pixel)
    {
        if ((alphaR | alphaG | alphaB) == 0) return;
        if ((alphaR & alphaG & alphaB) == 255)
        {
            pixel = color;
            return;
        }
        uint d = pixel, r = Part(alphaR, 16), g = Part(alphaG, 8), b = Part(alphaB, 0), a = alphaG * 255 >> 8;
        pixel = (((d >> 24) * (255 - a) >> 8) + a) << 24 | r << 16 | g << 8 | b;

        uint Part(uint alpha, int shift)
        {
            uint c = (color >> shift) & 255;
            var (f1, f2) = Gamma[alpha * 255 >> 8];
            alpha = f1 + (f2 * c >> 8);
            return (((d >> shift) & 255) * (255 - alpha) >> 8) + (c * alpha >> 8);
        }
    }

    [DllImport("dwrite.dll")]
    static extern int DWriteCreateFactory(int type, Guid* id, nint* factory);
}
