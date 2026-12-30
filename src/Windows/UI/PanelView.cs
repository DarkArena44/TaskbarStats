using System.Windows.Automation;
using System.Windows.Input;

namespace TaskbarStats.UI;

public sealed partial class PanelView : FrameworkElement
{
    double ViewHeight => ActualHeight;

    void Say(string description) => AutomationProperties.SetName(this, description);

    protected override Size MeasureOverride(Size available) => Wanted(available);

    protected override void OnMouseWheel(MouseWheelEventArgs e) => ScrollBy(-e.Delta * 0.8);

    protected override void OnMouseMove(MouseEventArgs e) =>
        Cursor = Hover(e.GetPosition(this)) ? Cursors.Hand : null;

    protected override void OnMouseLeave(MouseEventArgs e) => Hover(null);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => Press(e.GetPosition(this));

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Release(e.GetPosition(this));

    protected override void OnRender(DrawingContext dc)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Draw(new Px(dc, dpi), dpi);
    }
}
