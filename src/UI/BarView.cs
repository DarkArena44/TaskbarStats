using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>The strip shown in the taskbar. Coordinates are pixels of the 2x screenshot.</summary>
public sealed class BarView : FrameworkElement
{
    const double BarWidth = 540, BarHeight = 60, LargeGap = 24, LargeScale = 1.25;

    /// <summary>Sizes in units of 1/96 inch. The small one is for taskbars without enough room.</summary>
    public static readonly Size SmallSize = new(BarWidth / 2, BarHeight / 2),
        LargeSize = new((BarWidth + 4 * LargeGap) / 2 * LargeScale, BarHeight / 2 * LargeScale);

    static readonly (PanelKind Kind, double Left, double Right)[] Zones =
        [(PanelKind.Cpu, 16, 103), (PanelKind.Ram, 103, 197), (PanelKind.Disk, 197, 292), (PanelKind.Net, 292, 455), (PanelKind.Gpu, 455, 532)];

    Snapshot? _data;
    Brush _text = Theme.White;

    /// <summary>Second argument: centre of the clicked item, in this view's units.</summary>
    public event Action<PanelKind, double>? Clicked;

    public BarView()
    {
        Large = false;
        Cursor = Cursors.Hand;
    }

    /// <summary>Bigger text, and more room between the items.</summary>
    public bool Large
    {
        get;
        set
        {
            field = value;
            (Width, Height) = value ? (LargeSize.Width, LargeSize.Height) : (SmallSize.Width, SmallSize.Height);
            InvalidateVisual();
        }
    }

    double Zoom => Large ? LargeScale : 1;
    double Gap => Large ? LargeGap : 0;

    public void Update(Snapshot data, bool lightTaskbar)
    {
        _data = data;
        _text = lightTaskbar ? Brushes.Black : Theme.White;
        AutomationProperties.SetName(this,
            $"CPU {Format.Percent(data.Cpu.Total)}, RAM {Format.Percent(data.Ram.UsedPercent)}, SSD {Format.Percent(data.Disk.UsedPercent)}, " +
            $"envoi {Format.Rate(data.Net.UploadRate)}, téléchargement {Format.Rate(data.Net.DownloadRate)}, GPU {Format.Percent(data.Gpu.Load)}");
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        double x = e.GetPosition(this).X * 2 / Zoom;
        foreach (var (kind, left, right) in Zones)
        {
            double shift = (int)kind * Gap;
            if (x >= left + shift - Gap / 2 && x < right + shift + Gap / 2)
            {
                Clicked?.Invoke(kind, ((left + right) / 2 + shift) / 2 * Zoom);
                return;
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(Zoom / 2, Zoom / 2));
        // Alpha 1: invisible, but it receives the clicks between the letters.
        dc.DrawRectangle(Px.Brush("#01000000"), null, new Rect(0, 0, BarWidth + 4 * Gap, BarHeight));
        if (_data is { } d)
        {
            var p = new Px(dc, VisualTreeHelper.GetDpi(this).PixelsPerDip * Zoom);
            double gap = Gap, net = 3 * gap;
            Item(p, 32, "CPU", d.Cpu.Total);
            Item(p, 126 + gap, "RAM", d.Ram.UsedPercent);
            Item(p, 220 + 2 * gap, "SSD", d.Disk.UsedPercent);
            Rate(p, 314 + net, 14, d.Net.UploadRate, up: true);
            Rate(p, 314 + net, 46, d.Net.DownloadRate, up: false);
            Item(p, 470 + 4 * gap, "GPU", d.Gpu.Load);
        }
        dc.Pop();
    }

    void Item(Px p, double x, string label, double value)
    {
        p.Text(label, x, 14, Theme.Caption, _text);
        p.Text(Format.Percent(value), x, 46, Theme.TaskbarValue, _text);
    }

    void Rate(Px p, double x, double y, double rate, bool up)
    {
        Icons.Arrow(p, x + 7, y, up, _text, 8, 6, 2);
        p.Text(Format.Rate(rate), x + 24, y, Theme.Caption, _text);
    }
}
