using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;

namespace TaskbarStats.UI;

public sealed partial class BarView : Control
{
    public BarView() => Large = false;

    /// <summary>What is behind the numbers, since they are not inside a taskbar. Gets the size in units of 1/96 inch.</summary>
    public Action<Px, double, double>? Backdrop { get; set; }

    void Say(string description) => AutomationProperties.SetName(this, description);

    /// <summary>Called by the window, which tells a click from a move.</summary>
    public void ClickAt(Point p) => Click(p);

    public override void Render(DrawingContext dc)
    {
        var p = new Px(dc, Scaling.Of(this) * Zoom);
        Backdrop?.Invoke(p, Width, Height);
        Draw(p);
    }
}

public sealed partial class PanelView : Control
{
    static readonly Cursor Hand = new(StandardCursorType.Hand);

    double ViewHeight => Bounds.Height;

    void Say(string description) => AutomationProperties.SetName(this, description);

    protected override Size MeasureOverride(Size available) => Wanted(available);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => ScrollBy(-e.Delta.Y * 96);

    protected override void OnPointerMoved(PointerEventArgs e) =>
        Cursor = Hover(e.GetPosition(this)) ? Hand : null;

    protected override void OnPointerExited(PointerEventArgs e) => Hover(null);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) Press(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left) Release(e.GetPosition(this));
    }

    public override void Render(DrawingContext dc)
    {
        double scale = Scaling.Of(this);
        Draw(new Px(dc, scale), scale);
    }
}

/// <summary>The menu of the right click, drawn like the panels.</summary>
public sealed class MenuView : Control
{
    const double RowHeight = 34, Edge = 5;
    readonly (string Label, bool Checked, Action Run)[] _items;
    int _hover = -1;

    public MenuView(params (string Label, bool Checked, Action Run)[] items)
    {
        _items = items;
        Width = items.Max(i => Px.Width(i.Label, Look.Text)) / 2 + 56;
        Height = items.Length * RowHeight + 2 * Edge;
    }

    int At(Point p) => p.Y >= Edge && (int)((p.Y - Edge) / RowHeight) is var i && i < _items.Length ? i : -1;

    void Hover(int item)
    {
        if (item == _hover) return;
        _hover = item;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e) => Hover(At(e.GetPosition(this)));

    protected override void OnPointerExited(PointerEventArgs e) => Hover(-1);

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (At(e.GetPosition(this)) is >= 0 and var i) _items[i].Run();
    }

    public override void Render(DrawingContext dc)
    {
        var p = new Px(dc, Scaling.Of(this));
        p.Zoom(0.5);
        p.Frame(Px.Pen(Look.Border, 2), 1, 1, Width * 2 - 2, Height * 2 - 2, 16, Look.Background);
        for (int i = 0; i < _items.Length; i++)
        {
            double top = (Edge + i * RowHeight) * 2, middle = top + RowHeight;
            if (i == _hover) p.Box(10, top + 2, Width * 2 - 20, RowHeight * 2 - 4, 8, Look.Button);
            if (_items[i].Checked) p.Line(Px.Pen(Look.White, 3), 30, middle, 37, middle + 8, 51, middle - 8);
            p.Text(_items[i].Label, 72, middle, Look.Text, Look.White);
        }
        p.Pop();
    }
}
