namespace TaskbarStats.UI;

/// <summary>What a window shows. Sizes and places are in units of 1/96 inch.</summary>
public abstract class View
{
    public double Width { get; protected set; }
    public double Height { get; protected set; }

    /// <summary>What a screen reader says.</summary>
    public string Description { get; private set; } = "";

    /// <summary>The view must be drawn again.</summary>
    public event Action? Changed;

    public void InvalidateVisual() => Changed?.Invoke();

    protected void Say(string description) => Description = description;

    /// <summary>Gives the view the height it wants, up to this one.</summary>
    public virtual void Fit(double maxHeight) { }

    public abstract void Paint(Canvas canvas, double dpi);

    /// <summary>Null when the mouse leaves. Returns whether a click would do something.</summary>
    public virtual bool MouseMove(Point? place) => true;

    public virtual void MouseDown(Point place) { }

    public virtual void MouseUp(Point place) { }
}
