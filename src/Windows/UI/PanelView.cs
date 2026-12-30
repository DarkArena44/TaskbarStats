namespace TaskbarStats.UI;

public sealed partial class PanelView : View
{
    double _maxHeight = double.PositiveInfinity;

    double ViewHeight => Height;

    void InvalidateMeasure() => (Width, Height) = Wanted(new Size(PanelWidth / 2, _maxHeight));

    public override void Fit(double maxHeight)
    {
        _maxHeight = maxHeight;
        InvalidateMeasure();
    }

    public override bool MouseMove(Point? place) => Hover(place);

    public override void MouseDown(Point place) => Press(place);

    public override void MouseUp(Point place) => Release(place);

    public override void Paint(Canvas canvas, double dpi) => Draw(new Px(canvas, dpi), dpi);
}
