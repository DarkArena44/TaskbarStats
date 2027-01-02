namespace TaskbarStats.UI;

public enum PanelKind { Cpu, Ram, Disk, Net, Gpu }

public sealed record PanelActions(Action StorageSettings, Action NetworkSettings,
    Action WifiPermission, Action ResetTotals, Action RefreshIp, Action Elevate, Action Update, Func<string> UpdateLabel,
    Func<ProcessStat, bool> CanEnd, Func<ProcessStat, bool> End, Action Clean, Func<string> CleanLabel);

/// <summary>One popup. Coordinates are pixels of the 2x screenshots, relative to the panel's top-left corner.</summary>
public sealed class PanelView(PanelKind kind, Histories history, PanelActions actions) : View
{
    public const double PanelWidth = 592;
    const double Left = 16, Right = 576, ValueRight = 572, HeaderHeight = 72, BottomMargin = 16;

    const double RowHeight = 44, CrossLeft = 536;

    readonly List<(Rect Area, Action Run)> _targets = [];
    readonly Dictionary<(int, long), long> _ended = [];
    readonly HashSet<(int, long)> _refused = [];
    ProcessStat[] _top = [];
    double _firstRow;
    int _rows;
    Point? _mouse;
    (int Row, bool Cross) _hover = (-1, false);
    (int, long)? _aimed;
    Rect _update;
    Snapshot? _data;
    double _scroll, _maxHeight = double.PositiveInfinity, _zoom = 1;

    /// <summary>Above 1 for a bigger panel, as far as the screen has room for it.</summary>
    public double Wanted { get; init; } = 1;

    /// <summary>Height of the whole content, in screenshot pixels.</summary>
    public double ContentHeight { get; private set; } = 1200;

    public void Update(Snapshot data)
    {
        _data = data;
        _top = Steady(kind switch
        {
            PanelKind.Cpu => data.Cpu.Top, PanelKind.Ram => data.Ram.Top, PanelKind.Disk => data.Disk.Top, PanelKind.Net => data.Net.Top, _ => data.Gpu.Top,
        });
        ContentHeight = Draw(new Px(null, 1), data);
        _targets.Clear();
        Say(Describe(data));
        Fit(_maxHeight);
        InvalidateVisual();
    }

    public override void Fit(double maxHeight)
    {
        _maxHeight = maxHeight;
        _zoom = Math.Clamp(maxHeight / (ContentHeight / 2), 1, Wanted);
        (Width, Height) = (PanelWidth / 2 * _zoom, Math.Min(ContentHeight / 2 * _zoom, maxHeight));
    }

    /// <summary>The visible height, in screenshot pixels.</summary>
    double Shown => Height * 2 / _zoom;

    double MaxScroll => Math.Max(0, ContentHeight - Shown);

    Point Inside(Point p) => new(p.X * 2 / _zoom, p.Y * 2 / _zoom);

    public void ScrollBy(double pixels)
    {
        _scroll = Math.Clamp(_scroll + pixels, 0, MaxScroll);
        InvalidateVisual();
    }

    Action? Hit(Point p)
    {
        p = Inside(p);
        if (p.Y < HeaderHeight) return _update.Contains(p) ? actions.Update : null;
        p = new Point(p.X, p.Y + _scroll);
        foreach (var (area, run) in _targets)
            if (area.Contains(p)) return run;
        return null;
    }

    // ---- ending a program from its line ----

    /// <summary>
    /// Without the programs that were just ended. While the mouse is on the list every line keeps its place, even that of an
    /// ended program: another one must not come under the cross just before a click, or a second click.
    /// </summary>
    ProcessStat[] Steady(ProcessStat[] top)
    {
        long now = Environment.TickCount64;
        // One that is still there after a few seconds comes back.
        foreach (var id in _ended.Where(e => e.Value < now && (top.Any(p => p.Id == e.Key) || _top.All(p => p.Id != e.Key))).Select(e => e.Key).ToList())
            _ended.Remove(id);
        top = [.. top.Where(p => !_ended.ContainsKey(p.Id))];
        if (At(_mouse).Row < 0) return top;
        var fresh = top.ToDictionary(p => p.Id);
        var kept = _top.Select(p => fresh.GetValueOrDefault(p.Id, p)).ToList();
        var ids = kept.Select(p => p.Id).ToHashSet();
        return [.. kept.Concat(top.Where(p => !ids.Contains(p.Id))).Take(_rows)];
    }

    (int Row, bool Cross) At(Point? mouse)
    {
        if (mouse is null || mouse.Value.Y >= Height || Inside(mouse.Value) is not { X: >= Left and <= Right, Y: >= HeaderHeight } p) return (-1, false);
        double row = Math.Floor((p.Y + _scroll - _firstRow) / RowHeight + 0.5);
        return row >= 0 && row < Math.Min(_rows, _top.Length) ? ((int)row, p.X >= CrossLeft) : (-1, false);
    }

    bool Locked(ProcessStat program) => _refused.Contains(program.Id) || !actions.CanEnd(program);

    /// <summary>The program whose cross is there.</summary>
    ProcessStat? Aim(Point p) => At(p) is (>= 0 and var row, true) && !_ended.ContainsKey(_top[row].Id) && !Locked(_top[row]) ? _top[row] : null;

    public override bool MouseMove(Point? mouse)
    {
        _mouse = mouse;
        if (At(mouse) != _hover) InvalidateVisual();
        return mouse is { } p && (Aim(p) is not null || Hit(p) is not null);
    }

    /// <summary>For the pictures.</summary>
    internal void PointAt(int row) => _mouse = new Point((CrossLeft + 20) / 2 * _zoom, (_firstRow + row * RowHeight - _scroll) / 2 * _zoom);

    public override void MouseDown(Point p) => _aimed = Aim(p)?.Id;

    public override void MouseUp(Point p)
    {
        var aimed = _aimed;
        _aimed = null;
        if (Aim(p) is not { } program)
        {
            Hit(p)?.Invoke();
            return;
        }
        if (program.Id != aimed) return;
        if (actions.End(program)) _ended[program.Id] = Environment.TickCount64 + 5000;
        else _refused.Add(program.Id);
        InvalidateVisual();
    }

    /// <summary>Marks the line under the mouse, and returns the room that its cross takes from the values.</summary>
    double Mark(Px p, int row, double y)
    {
        if (row != _hover.Row || _ended.ContainsKey(_top[row].Id)) return 0;
        p.Box(12, y - 21, 568, 42, 8, Look.CoreTrack);
        if (Locked(_top[row])) Icons.Lock(p, 558, y);
        else
        {
            if (_hover.Cross) p.Box(542, y - 16, 32, 32, 8, Look.Red);
            Icons.Cross(p, 558, y, _hover.Cross);
        }
        return 40;
    }

    public override void Paint(Canvas canvas, double dpi)
    {
        if (_data is null) return;
        var p = new Px(canvas, dpi *= _zoom);
        double h = Shown;
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        _targets.Clear();
        _hover = At(_mouse);
        p.Zoom(_zoom / 2);
        p.Frame(Px.Pen(Look.Border, 2), 1, 1, PanelWidth - 2, h - 2, 16, Look.Background);
        Header(p);
        p.Clip(0, HeaderHeight, PanelWidth, Math.Max(0, h - HeaderHeight - BottomMargin));
        p.Move(0, -Math.Round(_scroll / 2 * dpi) / dpi * 2);
        Draw(p, _data);
        p.Pop();
        p.Pop();
        p.Pop();
    }

    void Header(Px p)
    {
        double start = 20 + p.Text(Title, 20, 43, Look.Title, Look.White) + 20;
        string label = actions.UpdateLabel();
        double width = Px.Width(label, Look.Text) + 32;
        _update = new Rect(Right - width, 22, width, 42);
        Button(p, _update, label);

        // The hardware, on the line of the title. Without room for it all, the brand goes first.
        if (Part is not { } part) return;
        double room = _update.Left - 16 - start;
        if (Px.Width(part, Look.Caption) > room)
            foreach (var brand in (string[])["AMD ", "Intel ", "NVIDIA ", "Samsung SSD ", "Realtek "])
                if (part.StartsWith(brand, StringComparison.OrdinalIgnoreCase)) part = part[brand.Length..];
        p.Text(part, start, 49, Look.Caption, Look.Sub, maxWidth: room);
    }

    string? Part => kind switch
    {
        PanelKind.Cpu => _data?.Cpu.Name, PanelKind.Ram => _data?.Ram.Name, PanelKind.Disk => _data?.Disk.Name,
        PanelKind.Net => _data?.Net.Name, _ => _data?.Gpu.Name,
    };

    string Title => kind switch
    {
        PanelKind.Cpu => "Processeur", PanelKind.Ram => "RAM", PanelKind.Disk => "Disque", PanelKind.Net => "Réseau", _ => "GPU",
    };

    string Describe(Snapshot d) => kind switch
    {
        PanelKind.Cpu => $"Processeur {Format.Percent(d.Cpu.Total)}",
        PanelKind.Ram => $"RAM {Format.Percent(d.Ram.UsedPercent)}, {Format.Size(d.Ram.Used, 1024)} utilisés",
        PanelKind.Disk => $"Disque {Format.Percent(d.Disk.UsedPercent)}, {Format.DiskSpace(d.Disk.Free)} libres",
        PanelKind.Net => $"Réseau, envoi {Format.Rate(d.Net.UploadRate)}, téléchargement {Format.Rate(d.Net.DownloadRate)}",
        _ => $"GPU {Format.Percent(d.Gpu.Load)}",
    };

    /// <summary>Draws the content and returns its height.</summary>
    double Draw(Px p, Snapshot d) => kind switch
    {
        PanelKind.Cpu => Cpu(p, d.Cpu),
        PanelKind.Ram => Ram(p, d.Ram),
        PanelKind.Disk => Disk(p, d.Disk),
        PanelKind.Net => Net(p, d.Net),
        _ => Gpu(p, d.Gpu),
    };

    // ---- shared pieces ----

    static void Section(Px p, double y, string title) => p.Text(title, 20, y, Look.Strong, Look.White);

    void HeadButton(double y, Action run) => _targets.Add((new Rect(535, y - 22, 44, 44), run));

    static void Row(Px p, double y, Brush? swatch, string label, string value)
    {
        if (swatch is not null) p.Box(22, y - 9, 20, 20, 5, swatch);
        double x = swatch is null ? 20 : 56, room = ValueRight - 16 - x;
        double w = p.Text(label, x, y, Look.Text, Look.Label, maxWidth: 412 - x);
        p.Text(value, ValueRight, y, Look.Text, Look.White, Align.Right, maxWidth: room - w);
    }

    static void Info(Px p, double x, double y, string value, string label)
    {
        p.Text(value, x, y, Look.Strong, Look.White);
        p.Text(label, x, y + 30, Look.Caption, Look.Sub);
    }

    static Brush AreaFill(double top, double bottom) =>
        Px.Gradient(top, bottom, Px.Hex("#8C8C8C"), Px.Hex("#606061"));

    static readonly Pen AreaLine = Px.Pen(Px.Brush("#8C8C8C"), 1.2);
    static readonly Pen RedLine = Px.Pen(Look.Red, 1.4), BlueLine = Px.Pen(Look.RingBlue, 1.4);

    static void Area(Px p, IReadOnlyList<double> values, double top, double bottom) =>
        p.Chart(values, Left, Right, bottom, bottom - top, 100, AreaFill(top, bottom), AreaLine);

    static void TwoWay(Px p, IReadOnlyList<double> up, IReadOnlyList<double> down)
    {
        const double zero = 490, reach = 87;
        double maxUp = Math.Max(1, up.DefaultIfEmpty().Max()), maxDown = Math.Max(1, down.DefaultIfEmpty().Max());
        p.Chart(up, Left, Right, zero, reach, maxUp, Px.Gradient(zero - reach, zero, Px.Hex("#E6EB4C46"), Px.Hex("#8CEB4C46")), RedLine);
        p.Chart(down, Left, Right, zero, -reach, maxDown, Px.Gradient(zero, zero + reach, Px.Hex("#B03F8FF7"), Px.Hex("#FF3F8FF7")), BlueLine);
        p.Text(Format.Rate(up.DefaultIfEmpty().Max()), 20, 415, Look.Caption, Look.White);
        p.Text(Format.Rate(down.DefaultIfEmpty().Max()), 20, 568, Look.Caption, Look.White);
    }

    /// <summary>One-value process table; returns the height of the panel.</summary>
    double Processes(Px p, double header, int rows, Func<double, string> format, double clip = 440)
    {
        p.Text("Processus", 64, header + 1, Look.Caption, Look.Sub);
        p.Text("Utilisation", ValueRight, header + 1, Look.Caption, Look.Sub, Align.Right);
        double y = _firstRow = header + 45.5;
        _rows = rows;
        for (int i = 0; i < rows; i++, y += RowHeight)
        {
            if (i >= _top.Length) { EmptyRow(p, y, ValueRight); continue; }
            if (_ended.ContainsKey(_top[i].Id)) { EndedRow(p, y, _top[i].Name, ValueRight); continue; }
            double cross = Mark(p, i, y);
            Icons.Program(p, _top[i].Path, 22, y + 1);
            p.Text(_top[i].Name, 64, y, Look.Text, Look.Label, maxWidth: Math.Min(clip, 440 - cross) - 64);
            p.Text(format(_top[i].Value), ValueRight - cross, y, Look.Text, Look.White, Align.Right);
        }
        return y - RowHeight + 38;
    }

    double TransferProcesses(Px p, double header, int rows)
    {
        p.Text("Processus", 64, header + 1, Look.Caption, Look.Sub);
        p.Box(416, header - 10.5, 24, 24, 6, Look.Blue);
        p.Box(552, header - 10.5, 24, 24, 6, Look.Red);
        double y = _firstRow = header + 45.5;
        _rows = rows;
        for (int i = 0; i < rows; i++, y += RowHeight)
        {
            if (i >= _top.Length) { EmptyRow(p, y, 435, ValueRight - 1); continue; }
            if (_ended.ContainsKey(_top[i].Id)) { EndedRow(p, y, _top[i].Name, 435, ValueRight - 1); continue; }
            double cross = Mark(p, i, y);
            Icons.Program(p, _top[i].Path, 22, y + 1);
            p.Text(_top[i].Name, 64, y, Look.Text, Look.Label, maxWidth: 310 - cross - 64);
            p.Text(Format.Rate(_top[i].Value), 435 - cross, y, Look.Text, Look.White, Align.Right);
            p.Text(Format.Rate(_top[i].Value2), ValueRight - 1 - cross, y, Look.Text, Look.White, Align.Right);
        }
        return y - RowHeight + 38;
    }

    static void EndedRow(Px p, double y, string name, params ReadOnlySpan<double> columns)
    {
        p.Text(name, 64, y, Look.Text, Look.Gray, maxWidth: 246);
        foreach (double x in columns) p.Text("–", x, y, Look.Text, Look.Gray, Align.Right);
    }

    static void EmptyRow(Px p, double y, params ReadOnlySpan<double> columns)
    {
        p.Text("-", 64, y, Look.Text, Look.Label);
        foreach (double x in columns) p.Text("-", x, y, Look.Text, Look.White, Align.Right);
    }

    // ---- panels ----

    double Cpu(Px p, CpuStats c)
    {
        p.Ring(132, 220, 100, Look.Gray, (c.System, Look.RingRed), (c.User, Look.RingBlue));
        p.Text(Format.Percent(c.Total), 132, 220, Look.Title, Look.White, Align.Center);
        Icons.Pulse(p, 265, 184);
        Info(p, 298, 168, c.FrequencyMHz > 0 ? Format.Number(c.FrequencyMHz / 1000) + " GHz" : "–", "Fréquence");
        Icons.Clock(p, 265, 256);
        Info(p, 298, 240, Format.Uptime(c.Uptime), "Allumé depuis");

        Section(p, 369, "Historique d'utilisation");
        Area(p, history.Cpu, 404, 544);
        CoreBars(p, c.Cores);

        Section(p, 677, "Détails");
        double y = 729;
        void Next(Brush? swatch, string label, string value) { Row(p, y, swatch, label, value); y += 44; }
        Next(Look.Red, "Système", Format.Percent(c.System));
        Next(Look.Blue, "Utilisateur", Format.Percent(c.User));
        Next(Look.Gray, "Inactif", Format.Percent(100 - c.Total));
        if (c.Efficiency is { } e) Next(Look.Teal, "Cœurs efficaces", Format.Percent(e.Load));
        if (c.Performance is { } f) Next(Look.Purple, "Cœurs performants", Format.Percent(f.Load));

        y += 8;
        Section(p, y, "Fréquence");
        y += 52;
        Next(null, "Tous les cœurs", Mhz(c.FrequencyMHz));
        if (c.Efficiency is { } e2) Next(Look.Teal, "Cœurs efficaces", Mhz(e2.FrequencyMHz));
        if (c.Performance is { } f2) Next(Look.Purple, "Cœurs performants", Mhz(f2.FrequencyMHz));

        y += 8;
        Section(p, y, "Processus principaux");
        return Processes(p, y + 50.5, 8, Format.Percent1);
    }

    static string Mhz(double v) => v > 0 ? $"{v:0} MHz" : "–";

    static void CoreBars(Px p, CoreLoad[] cores)
    {
        if (cores.Length == 0) return;
        const double left = 20, right = 568, top = 552, height = 92;
        double gap = cores.Length > 32 ? 2 : 4, w = (right - left - gap * (cores.Length - 1)) / cores.Length, radius = Math.Min(6, w / 3);
        bool mixed = cores.Any(c => c.IsEfficiency);
        for (int i = 0; i < cores.Length; i++)
        {
            double x = left + i * (w + gap), h = height * Math.Clamp(cores[i].Load, 0, 100) / 100, y = top + height - h;
            p.Box(x, top, w, height, radius, Look.CoreTrack);
            if (h < 1) continue;
            var (light, dark) = cores[i].IsEfficiency || !mixed ? ("#5FCEDC", "#47848B") : ("#6F68F0", "#555AA0");
            p.Box(x, y, w, h, Math.Min(radius, h / 2), Px.Gradient(y, top + height, Px.Hex(light), Px.Hex(dark)));
        }
    }

    double Ram(Px p, RamStats r)
    {
        double total = Math.Max(1, r.Used + r.Free);
        double Pct(double v) => 100 * v / total;
        p.Ring(160, 220, 104, Look.Gray, (Pct(r.App), Look.RingBlue), (Pct(r.Wired), Look.RingOrange), (Pct(r.Compressed), Look.RingPink));
        p.Text(Format.Percent(r.UsedPercent), 160, 220, Look.Title, Look.White, Align.Center);
        Icons.Memory(p, 320, 149);
        Info(p, 354, 133, Format.Size(r.Used, 1024), "Utilisation");
        Icons.Pulse(p, 321, 221);
        Info(p, 354, 205, Format.Percent(r.PressurePercent), "Pression mémoire");
        Icons.Clock(p, 320, 293);
        Info(p, 354, 277, Format.Size(r.Swap, 1024), "SWAP");

        Section(p, 369, "Historique d'utilisation");
        Area(p, history.Ram, 402, 580);

        Section(p, 609, "Détails");
        string clean = actions.CleanLabel();
        double width = Px.Width(clean, Look.Text) + 32;
        Button(p, new Rect(Right - width, 589, width, 40), clean, actions.Clean);
        Row(p, 661, null, "Utilisée", Format.Size(r.Used, 1024));
        p.Clip(Left, 690, Right - Left, 20, 8);
        p.Box(Left, 690, Right - Left, 20, 0, Look.BarTrack);
        double x = Left;
        foreach (var (value, brush) in new[] { (r.App, Look.RingBlue), (r.Wired, Look.RingOrange), (r.Compressed, Look.RingPink) })
        {
            double w = (Right - Left) * value / total;
            p.Box(x, 690, w, 20, 0, brush);
            x += w;
        }
        p.Pop();
        Row(p, 737, Look.Blue, "Application", Format.Size(r.App, 1024));
        Row(p, 781, Look.Orange, "Verrouillée", Format.Size(r.Wired, 1024));
        Row(p, 825, Look.Pink, "Compressée", Format.Size(r.Compressed, 1024));
        Row(p, 869, Look.Gray, "Libre", Format.Size(r.Free, 1024));
        Row(p, 913, null, "Pression mémoire", r.Pressure switch
        {
            MemoryPressure.Critical => "Critique", MemoryPressure.Warning => "Avertissement", _ => "Normale",
        });
        Section(p, 965, "Processus principaux");
        return Processes(p, 1015.5, 8, Format.ProcessMemory, clip: 256);
    }

    double Disk(Px p, DiskStats d)
    {
        p.Ring(160, 220, 104, Look.Gray, (d.UsedPercent, Look.RingBlue));
        p.Text(Format.Percent(d.UsedPercent), 160, 220, Look.Title, Look.White, Align.Center);
        Icons.Dot(p, 321, 114, filled: false);
        Info(p, 354, 99, Format.DiskSpace(d.Free), "Libre");
        Icons.Dot(p, 321, 178, filled: true);
        Info(p, 354, 163, Format.DiskSpace(d.Used), "Utilisée");
        Icons.Arrow(p, 321, 242, up: true, Look.Sub, 11, 9, 2);
        Info(p, 354, 227, Format.Rate(d.WriteRate), "Écriture");
        Icons.Arrow(p, 321, 306, up: false, Look.Sub, 11, 9, 2);
        Info(p, 354, 291, Format.Rate(d.ReadRate), "Lecture");

        Section(p, 369, "Historique d'utilisation");
        TwoWay(p, history.DiskWrite, history.DiskRead);

        Section(p, 609, "Détails");
        Icons.Sliders(p, 556, 610);
        HeadButton(610, actions.StorageSettings);
        Row(p, 661, null, "Lectures totales", d.TotalRead is { } tr ? Format.Size(tr) : "–");
        Row(p, 705, null, "Écritures totales", d.TotalWritten is { } tw ? Format.Size(tw) : "–");
        Row(p, 749, null, "Température", d.TemperatureC is { } t ? $"{t:0}°C" : "–");
        Row(p, 793, null, "Santé", d.HealthPercent is { } hp ? Format.Percent(hp) : "–");
        Section(p, 845, "Processus principaux");
        return TransferProcesses(p, 895.5, 5);
    }

    double Net(Px p, NetStats n)
    {
        RateBlock(p, 173, n.UploadRate, "Envoi", up: true, Look.RingRed, Look.UploadTile);
        RateBlock(p, 267, n.DownloadRate, "Téléchargement", up: false, Look.RingBlue, Look.DownloadTile);
        Icons.Globe(p, 321, 149);
        Info(p, 354, 133, n.Online ? "En ligne" : "Hors ligne", "Connexion Internet");
        Icons.Gauge(p, 321, 221);
        Info(p, 354, 205, Milliseconds(n.LatencyMs), "Latence");
        Icons.Pulse(p, 321, 293);
        Info(p, 354, 277, Milliseconds(n.JitterMs), "Gigue");

        Section(p, 369, "Historique d'utilisation");
        TwoWay(p, history.Upload, history.Download);

        Section(p, 609, "Historique de la connectivité");
        // 3 rows of 30, newest at the bottom right.
        for (int i = 0; i < 90; i++)
        {
            int k = i - (90 - n.Connectivity.Length);
            var brush = k < 0 ? Look.CoreTrack : n.Connectivity[k] ? Look.Green : Look.Red;
            p.Box(16 + i % 30 * 18.8, 642 + i / 30 * 20, 15, 16, 2, brush);
        }

        Section(p, 729, "Détails");
        Icons.Refresh(p, 556, 729);
        HeadButton(729, actions.ResetTotals);
        Row(p, 781, Look.Red, "Total des envois", Format.Size(n.TotalUpload));
        Row(p, 825, Look.Blue, "Total des téléchargements", Format.Size(n.TotalDownload));

        Section(p, 877, "Interface");
        Icons.Sliders(p, 556, 878);
        HeadButton(878, actions.NetworkSettings);
        if (n.NetworkName is { } name) Row(p, 929, null, "Réseau", name);
        else
        {
            p.Text("Réseau", 20, 929, Look.Text, Look.Label);
            Button(p, new Rect(178, 910, 398, 40), "Autoriser les détails Wi-Fi", actions.WifiPermission);
        }
        Row(p, 973, null, "Interface", n.InterfaceName);
        Row(p, 1017, null, "Statut", n.InterfaceUp ? "Activée" : "Désactivée");
        Row(p, 1061, null, "Adresse physique", n.MacAddress);

        Section(p, 1113, "Adresse");
        Icons.Refresh(p, 556, 1113);
        HeadButton(1113, actions.RefreshIp);
        Row(p, 1165, null, "IP locale", n.LocalIp);
        double y = PublicIp(p, 1209, n.PublicIp ?? "–", n.CountryCode);

        Section(p, y + 51, "Processus principaux");
        if (n.ProcessRatesAvailable) return TransferProcesses(p, y + 101.5, 8);
        _rows = 0;
        Button(p, new Rect(Left, y + 82, Right - Left, 40), "Afficher le détail (administrateur)", actions.Elevate);
        return y + 122 + 28;
    }

    static string Milliseconds(double? v) =>
        v is { } ms ? Format.Number(ms) + " ms" : "–";

    static void RateBlock(Px p, double cy, double rate, string label, bool up, Brush brush, Brush tile)
    {
        p.Box(32, cy - 28, 56, 56, 10, tile);
        Icons.Arrow(p, 60, cy, up, brush, 12, 10, 3);
        var parts = Format.Rate(rate).Split(' ');
        double w = p.Text(parts[0], 106, cy - 14, Look.Title, brush);
        p.Text(parts[1], 106 + w + 10, cy - 9, Look.Strong, brush);
        p.Text(label, 106, cy + 25, Look.Caption, Look.Sub);
    }

    void Button(Px p, Rect r, string label, Action run)
    {
        Button(p, r, label);
        _targets.Add((r, run));
    }

    static void Button(Px p, Rect r, string label)
    {
        p.Box(r.X, r.Y, r.Width, r.Height, 10, Look.Button);
        p.Text(label, r.X + r.Width / 2, r.Y + r.Height / 2 + 0.5, Look.Text, Look.White, Align.Center);
    }

    /// <summary>Long IPv6 addresses wrap after the fourth group. Returns the y of the last line.</summary>
    static double PublicIp(Px p, double y, string ip, string? country)
    {
        p.Text("IP publique", 20, y, Look.Text, Look.Label);
        string last = ip;
        if (ip.Length > 26)
        {
            var groups = ip.Split(':');
            int keep = Math.Min(4, groups.Length - 1);
            p.Text(string.Join(':', groups.Take(keep)) + ":", ValueRight, y, Look.Text, Look.White, Align.Right);
            last = string.Join(':', groups.Skip(keep));
            y += 33;
        }
        double right = ValueRight;
        if (country == "FR")
        {
            // Windows fonts have no flag emoji. shortcut: only the French flag is drawn, other countries show their code.
            p.Box(538, y - 9, 10, 20, 1, Px.Brush("#2F4C9E"));
            p.Box(548, y - 9, 9, 20, 0, Look.White);
            p.Box(557, y - 9, 10, 20, 1, Px.Brush("#E0373E"));
            right = 527;
        }
        else if (country is not null) last += " " + country;
        p.Text(last, right, y, Look.Text, Look.White, Align.Right);
        return y;
    }

    double Gpu(Px p, GpuStats g)
    {
        p.Ring(160, 220, 104, Look.Gray, (g.Load, Look.RingBlue));
        p.Text(Format.Percent(g.Load), 160, 220, Look.Title, Look.White, Align.Center);
        Icons.Chip(p, 321, 149);
        Info(p, 354, 133, g.VideoDecodeLoad is { } decode ? Format.Percent(decode) : "–", "Décodage vidéo");
        Icons.Memory(p, 320, 221);
        Info(p, 354, 205, Format.Size(g.MemoryUsed, 1024), "Mémoire utilisée");
        Icons.Pulse(p, 321, 293);
        Info(p, 354, 277, $"{g.RefreshRate:0} Hz", "Écran");

        Section(p, 369, "Historique d'utilisation");
        Area(p, history.Gpu, 404, 584);
        Section(p, 617, "Historique d’utilisation de la mémoire");
        Area(p, history.GpuMemory, 652, 742);
        Section(p, 771, "Processus principaux");
        return Processes(p, 822.5, 8, Format.Percent1);
    }
}
