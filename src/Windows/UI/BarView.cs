using System.Windows.Automation;
using System.Windows.Input;

namespace TaskbarStats.UI;

public sealed partial class BarView : FrameworkElement
{
    public BarView()
    {
        Large = false;
        Cursor = Cursors.Hand;
    }

    void Say(string description) => AutomationProperties.SetName(this, description);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Click(e.GetPosition(this));

    protected override void OnRender(DrawingContext dc) => Draw(new Px(dc, VisualTreeHelper.GetDpi(this).PixelsPerDip * Zoom));
}
