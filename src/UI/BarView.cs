using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace TaskbarStats.UI;

/// <summary>The strip shown in the taskbar. Coordinates are pixels of the 2x screenshot.</summary>
public sealed class BarView : FrameworkElement
{
    public const double BarWidth = 540, BarHeight = 60;

    static readonly (PanelKind Kind, double Left, double Right)[] Zones =
        [(PanelKind.Cpu, 16, 103), (PanelKind.Ram, 103, 197), (PanelKind.Disk, 197, 292), (PanelKind.Net, 292, 455), (PanelKind.Gpu, 455, 532)];

    Snapshot? _data;
    Brush _text = Theme.White;

    /// <summary>Second argument: centre of the clicked item, in this view's units.</summary>
    public event Action<PanelKind, double>? Clicked;

    public BarView()
    {
        Width = BarWidth / 2;
        Height = BarHeight / 2;
        Cursor = Cursors.Hand;
    }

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
        double x = e.GetPosition(this).X * 2;
        foreach (var (kind, left, right) in Zones)
            if (x >= left && x < right) Clicked?.Invoke(kind, (left + right) / 4);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(0.5, 0.5));
        // Alpha 1: invisible, but it receives the clicks between the letters.
        dc.DrawRectangle(Px.Brush("#01000000"), null, new Rect(0, 0, BarWidth, BarHeight));
        if (_data is { } d)
        {
            var p = new Px(dc, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            Item(p, 32, "CPU", d.Cpu.Total);
            Item(p, 126, "RAM", d.Ram.UsedPercent);
            Item(p, 220, "SSD", d.Disk.UsedPercent);
            dc.DrawEllipse(Theme.TaskbarRed, null, new Point(318, 18), 6, 6);
            dc.DrawEllipse(Theme.TaskbarBlue, null, new Point(318, 42), 6, 6);
            p.Text(Format.Rate(d.Net.UploadRate), 438, 18, Theme.TaskbarRate, _text, Align.Right);
            p.Text(Format.Rate(d.Net.DownloadRate), 438, 42, Theme.TaskbarRate, _text, Align.Right);
            Item(p, 470, "GPU", d.Gpu.Load);
        }
        dc.Pop();
    }

    void Item(Px p, double x, string label, double value)
    {
        p.Text(label, x, 16, Theme.TaskbarLabel, _text);
        p.Text(Format.Percent(value), x, 41, Theme.TaskbarValue, _text);
    }
}
