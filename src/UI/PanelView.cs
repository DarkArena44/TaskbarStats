using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace TaskbarStats.UI;

public enum PanelKind { Cpu, Ram, Disk, Net, Gpu }

public sealed record PanelActions(Action TaskManager, Action Menu, Action StorageSettings, Action NetworkSettings,
    Action WifiPermission, Action ResetTotals, Action RefreshIp, Action Elevate);

/// <summary>One popup. Coordinates are pixels of the 2x screenshots, relative to the panel's top-left corner.</summary>
public sealed class PanelView(PanelKind kind, Histories history, PanelActions actions) : FrameworkElement
{
    public const double PanelWidth = 592;
    const double Left = 16, Right = 576, Middle = 296, ValueRight = 572, HeaderHeight = 72, BottomMargin = 16;

    readonly List<(Rect Area, Action Run, bool Body)> _targets = [];
    Snapshot? _data;
    double _scroll;

    /// <summary>Height of the whole content, in screenshot pixels.</summary>
    public double ContentHeight { get; private set; } = 1200;

    public void Update(Snapshot data)
    {
        _data = data;
        ContentHeight = Draw(null, data);
        AutomationProperties.SetName(this, Describe(data));
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available) =>
        new(PanelWidth / 2, Math.Min(ContentHeight / 2, available.Height));

    double MaxScroll => Math.Max(0, ContentHeight - ActualHeight * 2);

    public void ScrollBy(double pixels)
    {
        _scroll = Math.Clamp(_scroll + pixels, 0, MaxScroll);
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e) => ScrollBy(-e.Delta * 0.8);

    protected override void OnMouseMove(MouseEventArgs e) =>
        Cursor = Hit(e.GetPosition(this)) is null ? null : Cursors.Hand;

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Hit(e.GetPosition(this))?.Invoke();

    Action? Hit(Point p)
    {
        p = new Point(p.X * 2, p.Y * 2);
        foreach (var (area, run, body) in _targets)
        {
            if (body && p.Y < HeaderHeight) continue;
            if (area.Contains(body ? new Point(p.X, p.Y + _scroll) : p)) return run;
        }
        return null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_data is null) return;
        double h = ActualHeight * 2;
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        _targets.Clear();
        dc.PushTransform(new ScaleTransform(0.5, 0.5));
        dc.DrawRoundedRectangle(Theme.Background, Px.Pen(Theme.Border, 2), new Rect(1, 1, PanelWidth - 2, h - 2), 33, 33);
        Header(new Px(dc));
        dc.PushClip(new RectangleGeometry(new Rect(0, HeaderHeight, PanelWidth, Math.Max(0, h - HeaderHeight - BottomMargin))));
        dc.PushTransform(new TranslateTransform(0, -_scroll));
        Draw(new Px(dc), _data);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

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

    void Header(Px p)
    {
        Icons.Bars(p, 37, 42);
        p.Text(Title, Middle, 41, Theme.Title, Theme.White, Align.Center);
        Icons.Command(p, 554, 41);
        _targets.Add((new Rect(10, 14, 54, 54), actions.TaskManager, false));
        _targets.Add((new Rect(527, 14, 54, 54), actions.Menu, false));
    }

    /// <summary>Draws the content and returns its height. A null drawing surface only measures.</summary>
    double Draw(Px? p, Snapshot d)
    {
        // Measuring draws into a throwaway visual, so layout code exists only once.
        if (p is null)
        {
            var dc = new DrawingVisual().RenderOpen();
            double height = Draw(new Px(dc), d);
            dc.Close();
            _targets.Clear();
            return height;
        }
        return kind switch
        {
            PanelKind.Cpu => Cpu(p, d.Cpu),
            PanelKind.Ram => Ram(p, d.Ram),
            PanelKind.Disk => Disk(p, d.Disk),
            PanelKind.Net => Net(p, d.Net),
            _ => Gpu(p, d.Gpu),
        };
    }

    // ---- shared pieces ----

    static void Section(Px p, double y, string title, bool icon = false)
    {
        double w = p.Text(title, Middle, y + 1, Theme.SectionTitle, Theme.Section, Align.Center);
        var pen = Px.Pen(icon ? Theme.FaintRule : Theme.Rule, 2, round: false);
        p.Line(pen, Left, y, Middle - w / 2 - 21, y);
        p.Line(pen, Middle + w / 2 + 21, y, icon ? 520 : Right, y);
    }

    void HeadButton(double y, Action run) => _targets.Add((new Rect(535, y - 22, 44, 44), run, true));

    static void Row(Px p, double y, Brush? swatch, string label, string value, bool small = false)
    {
        if (swatch is not null) p.Box(22, y - 9, 20, 20, 5, swatch);
        double x = swatch is null ? 20 : 56, room = ValueRight - 16 - x;
        double w = p.Text(label, x, y, Theme.Row, Theme.Label, clipRight: 412);
        p.Text(value, ValueRight, small ? y - 1 : y + 1.5, small ? Theme.SmallValue : Theme.RowValue, Theme.White, Align.Right,
            maxWidth: room - Math.Min(w, 412 - x));
    }

    static void Info(Px p, double x, double y, string value, string label)
    {
        p.Text(value, x, y, Theme.InfoTitle, Theme.InfoValue);
        p.Text(label, x, y + 25, Theme.InfoSub, Theme.Sub);
    }

    static Brush AreaFill(double top, double bottom) =>
        Theme.Gradient(top, bottom, Theme.Hex("#8C8C8C"), Theme.Hex("#606061"));

    static readonly Pen AreaLine = Px.Pen(Px.Brush("#8C8C8C"), 1.2);
    static readonly Pen RedLine = Px.Pen(Theme.Red, 1.4), BlueLine = Px.Pen(Theme.RingBlue, 1.4);

    static void Area(Px p, IReadOnlyList<double> values, double top, double bottom) =>
        p.Chart(values, Left, Right, bottom, bottom - top, 100, AreaFill(top, bottom), AreaLine);

    static void TwoWay(Px p, IReadOnlyList<double> up, IReadOnlyList<double> down)
    {
        const double zero = 490, reach = 87;
        double maxUp = Math.Max(1, up.DefaultIfEmpty().Max()), maxDown = Math.Max(1, down.DefaultIfEmpty().Max());
        p.Chart(up, Left, Right, zero, reach, maxUp, Theme.Gradient(zero - reach, zero, Theme.Hex("#E6EB4C46"), Theme.Hex("#8CEB4C46")), RedLine);
        p.Chart(down, Left, Right, zero, -reach, maxDown, Theme.Gradient(zero, zero + reach, Theme.Hex("#B03F8FF7"), Theme.Hex("#FF3F8FF7")), BlueLine);
        p.Text(Format.Rate(up.DefaultIfEmpty().Max()), 20, 415, Theme.ChartLabel, Theme.White);
        p.Text(Format.Rate(down.DefaultIfEmpty().Max()), 20, 568, Theme.ChartLabel, Theme.White);
    }

    /// <summary>One-value process table; returns the height of the panel.</summary>
    static double Processes(Px p, double header, ProcessStat[] top, int rows, Func<double, string> format, double clip = 440)
    {
        p.Text("Processus", 64, header + 1, Theme.ColumnTitle, Theme.Column);
        p.Text("Utilisation", ValueRight, header + 2.5, Theme.ColumnTitle, Theme.Column, Align.Right);
        double y = header + 45.5;
        for (int i = 0; i < rows; i++, y += 44)
        {
            if (i >= top.Length) { EmptyRow(p, y, ValueRight); continue; }
            Icons.Program(p, top[i].Path, 22, y + 1);
            p.Text(top[i].Name, 64, y, Theme.Row, Theme.Label, clipRight: clip);
            p.Text(format(top[i].Value), ValueRight, y + 1.5, Theme.RowValue, Theme.White, Align.Right);
        }
        return y - 44 + 38;
    }

    static double TransferProcesses(Px p, double header, ProcessStat[] top, int rows)
    {
        p.Text("Processus", 64, header + 1, Theme.ColumnTitle, Theme.Column);
        p.Box(416, header - 10.5, 24, 24, 6, Theme.Blue);
        p.Box(552, header - 10.5, 24, 24, 6, Theme.Red);
        double y = header + 45.5;
        for (int i = 0; i < rows; i++, y += 44)
        {
            if (i >= top.Length) { EmptyRow(p, y, 435, ValueRight - 1); continue; }
            Icons.Program(p, top[i].Path, 22, y + 1);
            p.Text(top[i].Name, 64, y, Theme.Row, Theme.Label, clipRight: 330);
            p.Text(Format.Rate(top[i].Value), 435, y + 1.5, Theme.TransferValue, Theme.White, Align.Right);
            p.Text(Format.Rate(top[i].Value2), ValueRight - 1, y + 1.5, Theme.TransferValue, Theme.White, Align.Right);
        }
        return y - 44 + 38;
    }

    static void EmptyRow(Px p, double y, params ReadOnlySpan<double> columns)
    {
        p.Text("-", 64, y, Theme.Row, Theme.Label);
        foreach (double x in columns) p.Text("-", x, y, Theme.SmallValue, Theme.White, Align.Right);
    }

    // ---- panels ----

    double Cpu(Px p, CpuStats c)
    {
        p.Ring(132, 220, 100, Theme.Gray, (c.System, Theme.RingRed), (c.User, Theme.RingBlue));
        p.Text(Format.Percent(c.Total), 132, 220, Theme.Ring, Theme.White, Align.Center);
        Icons.Pulse(p, 265, 191);
        Info(p, 298, 181, (c.FrequencyMHz / 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " GHz", "Fréquence");
        Icons.Clock(p, 265, 249);
        Info(p, 298, 239, Format.Uptime(c.Uptime), "Temps de fonctionnement");

        Section(p, 369, "Historique d'utilisation");
        Area(p, history.Cpu, 404, 544);
        CoreBars(p, c.Cores);

        Section(p, 677, "Détails");
        double y = 729;
        void Next(Brush? swatch, string label, string value) { Row(p, y, swatch, label, value); y += 44; }
        Next(Theme.Red, "Système:", Format.Percent(c.System));
        Next(Theme.Blue, "Utilisateur:", Format.Percent(c.User));
        Next(Theme.Gray, "Inactif:", Format.Percent(100 - c.Total));
        if (c.Efficiency is { } e) Next(Theme.Teal, "Cœurs à haute efficacité énergétique:", Format.Percent(e.Load));
        if (c.Performance is { } f) Next(Theme.Purple, "Cœurs de performance:", Format.Percent(f.Load));

        // Off-centre on purpose: the original draws this title over the value column.
        y += 8;
        p.Text("Fréquence", 498.5, y, Theme.SectionTitle, Theme.Section, Align.Center);
        p.Box(422, y - 1, 2, 2, 0, Theme.Rule);
        p.Box(574, y - 1, 2, 2, 0, Theme.Rule);
        y += 52;
        Next(null, "Tous les cœurs:", $"{c.FrequencyMHz:0} MHz");
        if (c.Efficiency is { } e2) Next(Theme.Teal, "Cœurs à haute efficacité énergétique:", $"{e2.FrequencyMHz:0} MHz");
        if (c.Performance is { } f2) Next(Theme.Purple, "Cœurs de performance:", $"{f2.FrequencyMHz:0} MHz");

        y += 8;
        Section(p, y, "Charge moyenne");
        LoadColumn(p, 107, y, "1 minute", c.Load1);
        LoadColumn(p, 296, y, "5 minutes", c.Load5);
        LoadColumn(p, 484, y, "15 minutes", c.Load15);
        Section(p, y + 132, "Processus principaux");
        return Processes(p, y + 182.5, c.Top, 8, Format.Percent1);
    }

    static void LoadColumn(Px p, double x, double y, string label, double value)
    {
        p.Text(label, x, y + 47.5, Theme.LoadLabel, Theme.Sub, Align.Center);
        p.Text(value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), x, y + 83.5, Theme.LoadValue, Theme.InfoValue, Align.Center);
    }

    static void CoreBars(Px p, CoreLoad[] cores)
    {
        if (cores.Length == 0) return;
        const double left = 20, right = 568, top = 552, height = 92;
        double gap = cores.Length > 32 ? 2 : 4, w = (right - left - gap * (cores.Length - 1)) / cores.Length, radius = Math.Min(6, w / 3);
        bool mixed = cores.Any(c => c.IsEfficiency);
        for (int i = 0; i < cores.Length; i++)
        {
            double x = left + i * (w + gap), h = height * Math.Clamp(cores[i].Load, 0, 100) / 100, y = top + height - h;
            p.Box(x, top, w, height, radius, Theme.CoreTrack);
            if (h < 1) continue;
            var (light, dark) = cores[i].IsEfficiency || !mixed ? ("#5FCEDC", "#47848B") : ("#6F68F0", "#555AA0");
            p.Box(x, y, w, h, Math.Min(radius, h / 2), Theme.Gradient(y, top + height, Theme.Hex(light), Theme.Hex(dark)));
        }
    }

    double Ram(Px p, RamStats r)
    {
        double total = Math.Max(1, r.Used + r.Free);
        double Pct(double v) => 100 * v / total;
        p.Ring(160, 220, 104, Theme.Gray, (Pct(r.App), Theme.RingBlue), (Pct(r.Wired), Theme.RingOrange), (Pct(r.Compressed), Theme.RingPink));
        p.Text(Format.Percent(r.UsedPercent), 160, 220, Theme.Ring, Theme.White, Align.Center);
        Icons.Memory(p, 320, 162);
        Info(p, 354, 152, Format.Size(r.Used, 1024), "Utilisation");
        Icons.Pulse(p, 321, 220);
        Info(p, 354, 210, Format.Percent(r.PressurePercent), "Pression mémoire");
        Icons.Clock(p, 320, 278);
        Info(p, 354, 268, Format.Size(r.Swap, 1024), "SWAP");

        Section(p, 369, "Historique d'utilisation");
        Area(p, history.Ram, 402, 580);

        Section(p, 609, "Détails");
        Row(p, 661, null, "Utilisée:", Format.Size(r.Used, 1024));
        p.Dc.PushClip(new RectangleGeometry(new Rect(Left, 690, Right - Left, 20), 8, 8));
        p.Box(Left, 690, Right - Left, 20, 0, Theme.BarTrack);
        double x = Left;
        foreach (var (value, brush) in new[] { (r.App, Theme.RingBlue), (r.Wired, Theme.RingOrange), (r.Compressed, Theme.RingPink) })
        {
            double w = (Right - Left) * value / total;
            p.Box(x, 690, w, 20, 0, brush);
            x += w;
        }
        p.Dc.Pop();
        Row(p, 737, Theme.Blue, "Application:", Format.Size(r.App, 1024));
        Row(p, 781, Theme.Orange, "Verrouillée:", Format.Size(r.Wired, 1024));
        Row(p, 825, Theme.Pink, "Compressée:", Format.Size(r.Compressed, 1024));
        Row(p, 869, Theme.Gray, "Inactive:", Format.Size(r.Free, 1024));
        Row(p, 913, null, "Pression mémoire:", r.Pressure switch
        {
            MemoryPressure.Critical => "Critique", MemoryPressure.Warning => "Avertissement", _ => "Normale",
        });
        Section(p, 965, "Processus principaux");
        return Processes(p, 1015.5, r.Top, 8, Format.ProcessMemory, clip: 256);
    }

    double Disk(Px p, DiskStats d)
    {
        p.Ring(160, 220, 104, Theme.Gray, (d.UsedPercent, Theme.RingBlue));
        p.Text(Format.Percent(d.UsedPercent), 160, 220, Theme.Ring, Theme.White, Align.Center);
        Icons.Dot(p, 321, 142, filled: false);
        Info(p, 354, 132, Format.DiskSpace(d.Free), "Inactive");
        Icons.Dot(p, 321, 194, filled: true);
        Info(p, 354, 184, Format.DiskSpace(d.Used), "Utilisée");
        Icons.Arrow(p, 321, 246, up: true, Theme.Sub, 11, 9, 2);
        Info(p, 354, 236, Format.Rate(d.WriteRate), "Écriture");
        Icons.Arrow(p, 321, 298, up: false, Theme.Sub, 11, 9, 2);
        Info(p, 354, 288, Format.Rate(d.ReadRate), "Lecture");

        Section(p, 369, "Historique d'utilisation");
        TwoWay(p, history.DiskWrite, history.DiskRead);

        Section(p, 609, "Détails", icon: true);
        Icons.Sliders(p, 556, 610);
        HeadButton(610, actions.StorageSettings);
        Row(p, 661, null, "Lectures totales:", d.TotalRead is { } tr ? Format.Size(tr) : "–", small: true);
        Row(p, 705, null, "Écritures totales:", d.TotalWritten is { } tw ? Format.Size(tw) : "–", small: true);
        Row(p, 749, null, "Température:", d.TemperatureC is { } t ? $"{t:0}°C" : "–", small: true);
        Row(p, 793, null, "Santé:", d.HealthPercent is { } hp ? Format.Percent(hp) : "–", small: true);
        Section(p, 845, "Processus principaux");
        return TransferProcesses(p, 895.5, d.Top, 5);
    }

    double Net(Px p, NetStats n)
    {
        RateBlock(p, 173, n.UploadRate, "Envoi", up: true, Theme.RingRed, Theme.UploadTile);
        RateBlock(p, 267, n.DownloadRate, "Téléchargement", up: false, Theme.RingBlue, Theme.DownloadTile);
        Icons.Globe(p, 321, 162);
        Info(p, 354, 152, n.Online ? "En ligne" : "Hors ligne", "Connexion Internet");
        Icons.Gauge(p, 321, 220);
        Info(p, 354, 210, Milliseconds(n.LatencyMs), "Latence");
        Icons.Pulse(p, 321, 279);
        Info(p, 354, 268, Milliseconds(n.JitterMs), "Gigue");

        Section(p, 369, "Historique d'utilisation");
        TwoWay(p, history.Upload, history.Download);

        Section(p, 609, "Historique de la connectivité");
        // 3 rows of 30, newest at the bottom right.
        for (int i = 0; i < 90; i++)
        {
            int k = i - (90 - n.Connectivity.Length);
            var brush = k < 0 ? Theme.CoreTrack : n.Connectivity[k] ? Theme.Green : Theme.Red;
            p.Box(16 + i % 30 * 18.8, 642 + i / 30 * 20, 15, 16, 2, brush);
        }

        Section(p, 729, "Détails", icon: true);
        Icons.Refresh(p, 556, 729);
        HeadButton(729, actions.ResetTotals);
        Row(p, 781, Theme.Red, "Total des envois:", Format.Size(n.TotalUpload));
        Row(p, 825, Theme.Blue, "Total des téléchargements:", Format.Size(n.TotalDownload));

        Section(p, 877, "Interface", icon: true);
        Icons.Sliders(p, 556, 878);
        HeadButton(878, actions.NetworkSettings);
        if (n.NetworkName is { } name) Row(p, 929, null, "Réseau:", name);
        else
        {
            p.Text("Réseau:", 20, 929, Theme.Row, Theme.Label);
            Button(p, new Rect(178, 910, 398, 40), "Autoriser l'accès aux détails Wi-Fi", actions.WifiPermission);
        }
        Row(p, 973, null, "Interface:", n.InterfaceName);
        Row(p, 1017, null, "Statut:", n.InterfaceUp ? "Activée" : "Désactivée");
        Row(p, 1061, null, "Adresse physique:", n.MacAddress);

        Section(p, 1113, "Adresse", icon: true);
        Icons.Refresh(p, 556, 1113);
        HeadButton(1113, actions.RefreshIp);
        Row(p, 1165, null, "IP locale:", n.LocalIp);
        double y = PublicIp(p, 1209, n.PublicIp ?? "–", n.CountryCode);

        Section(p, y + 51, "Processus principaux");
        if (n.ProcessRatesAvailable) return TransferProcesses(p, y + 101.5, n.Top, 8);
        Button(p, new Rect(Left, y + 82, Right - Left, 40), "Autoriser le détail par processus (administrateur)", actions.Elevate);
        return y + 122 + 28;
    }

    static string Milliseconds(double? v) =>
        v is { } ms ? ms.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms" : "–";

    static void RateBlock(Px p, double cy, double rate, string label, bool up, Brush brush, Brush tile)
    {
        p.Box(32, cy - 28, 56, 56, 10, tile);
        Icons.Arrow(p, 60, cy, up, brush, 12, 10, 3);
        var parts = Format.Rate(rate).Split(' ');
        double w = p.Text(parts[0], 106, cy - 14, Theme.Rate, brush);
        p.Text(parts[1], 106 + w + 16, cy - 7.5, Theme.RateUnit, brush);
        p.Text(label, 104, cy + 25, Theme.RateLabel, Theme.Sub);
    }

    void Button(Px p, Rect r, string label, Action run)
    {
        p.Box(r.X, r.Y, r.Width, r.Height, 10, Theme.Button);
        p.Text(label, r.X + r.Width / 2, r.Y + r.Height / 2 + 0.5, Theme.ButtonLabel, Theme.ButtonText, Align.Center);
        _targets.Add((r, run, true));
    }

    /// <summary>Long IPv6 addresses wrap after the sixth group, as in the original. Returns the y of the last line.</summary>
    static double PublicIp(Px p, double y, string ip, string? country)
    {
        p.Text("IP publique:", 20, y, Theme.Row, Theme.Label);
        string last = ip;
        if (ip.Length > 26)
        {
            var groups = ip.Split(':');
            int keep = Math.Min(6, groups.Length - 1);
            p.Text(string.Join(':', groups.Take(keep)) + ":", ValueRight, y + 1.5, Theme.RowValue, Theme.White, Align.Right);
            last = string.Join(':', groups.Skip(keep));
            y += 33;
        }
        double right = ValueRight;
        if (country == "FR")
        {
            // Windows fonts have no flag emoji. shortcut: only the French flag is drawn, other countries show their code.
            p.Box(538, y - 9, 10, 20, 1, Px.Brush("#2F4C9E"));
            p.Box(548, y - 9, 9, 20, 0, Theme.White);
            p.Box(557, y - 9, 10, 20, 1, Px.Brush("#E0373E"));
            right = 527;
        }
        else if (country is not null) last += " " + country;
        p.Text(last, right, y + 1.5, Theme.RowValue, Theme.White, Align.Right);
        return y;
    }

    double Gpu(Px p, GpuStats g)
    {
        p.Ring(160, 220, 104, Theme.Gray, (g.Load, Theme.RingBlue));
        p.Text(Format.Percent(g.Load), 160, 220, Theme.Ring, Theme.White, Align.Center);
        Icons.Chip(p, 321, 162);
        Info(p, 354, 152, Format.Percent(g.VideoDecodeLoad), "Décodage vidéo");
        Icons.Memory(p, 320, 220);
        Info(p, 354, 210, Format.Size(g.MemoryUsed, 1024), "Utilisation de la mémoire");
        Icons.Pulse(p, 321, 279);
        Info(p, 354, 268, $"{g.Fps:0}", "FPS");

        Section(p, 369, "Historique d'utilisation");
        Area(p, history.Gpu, 404, 584);
        Section(p, 617, "Historique d’utilisation de la mémoire");
        Area(p, history.GpuMemory, 652, 742);
        Section(p, 771, "Processus principaux");
        return Processes(p, 822.5, g.Top, 8, Format.Percent1);
    }
}
