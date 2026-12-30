namespace TaskbarStats.UI;

/// <summary>The menu of the right click, drawn like the panels.</summary>
public sealed class MenuView : View
{
    const double RowHeight = 34, Edge = 5;
    readonly (string Label, bool Checked, Action Run)[] _items;
    int _hover = -1;

    public MenuView(params (string Label, bool Checked, Action Run)[] items)
    {
        _items = items;
        Width = items.Max(i => Px.Width(i.Label, Look.Text)) / 2 + 56;
        Height = items.Length * RowHeight + 2 * Edge;
        Say(string.Join(", ", items.Select(i => i.Label)));
    }

    int At(Point p) => p.Y >= Edge && (int)((p.Y - Edge) / RowHeight) is var i && i < _items.Length ? i : -1;

    public override bool MouseMove(Point? place)
    {
        int item = place is { } p ? At(p) : -1;
        if (item != _hover)
        {
            _hover = item;
            InvalidateVisual();
        }
        return false;
    }

    public override void MouseUp(Point place)
    {
        if (At(place) is >= 0 and var i) _items[i].Run();
    }

    public override void Paint(Canvas canvas, double dpi)
    {
        var p = new Px(canvas, dpi);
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
