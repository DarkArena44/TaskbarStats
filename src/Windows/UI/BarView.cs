namespace TaskbarStats.UI;

public sealed partial class BarView : View
{
    public BarView() => Large = false;

    public override void MouseUp(Point place) => Click(place);

    public override void Paint(Canvas canvas, double dpi) => Draw(new Px(canvas, dpi * Zoom));
}
