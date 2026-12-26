namespace KomuDesk.Core;

public readonly record struct WindowArea(double Left,double Top,double Width,double Height)
{
    public double Right=>Left+Width;
    public double Bottom=>Top+Height;
}
// Keeps a remembered window inside a connected monitor, including monitors left of or above the primary one.
public static class WindowPlacement
{
    private static double Overlap(WindowArea a,WindowArea b)=>Math.Max(0,Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left))*Math.Max(0,Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top));
    private static double Distance(WindowArea a,WindowArea b)
    {
        double x=a.Left+a.Width/2-Math.Clamp(a.Left+a.Width/2,b.Left,b.Right),y=a.Top+a.Height/2-Math.Clamp(a.Top+a.Height/2,b.Top,b.Bottom);return x*x+y*y;
    }
    public static WindowArea Fit(WindowArea window,IReadOnlyList<WindowArea> monitors)
    {
        if(monitors.Count==0||!double.IsFinite(window.Left)||!double.IsFinite(window.Top))return window;
        var area=monitors.OrderByDescending(m=>Overlap(window,m)).ThenBy(m=>Distance(window,m)).First();
        double width=Math.Min(window.Width,area.Width),height=Math.Min(window.Height,area.Height);
        return new(Math.Clamp(window.Left,area.Left,area.Right-width),Math.Clamp(window.Top,area.Top,area.Bottom-height),width,height);
    }
    // Older releases never set Placed; there a negative coordinate meant "not placed yet".
    public static WindowArea Restore(Preferences saved,double width,double height,WindowArea primary,IReadOnlyList<WindowArea> monitors)
    {
        width=Math.Min(width,primary.Width);height=Math.Min(height,primary.Height);
        double left=saved.Placed||saved.Left>=0?saved.Left:primary.Right-width-12,top=saved.Placed||saved.Top>=0?saved.Top:primary.Top+12;
        return Fit(new(left,top,width,height),monitors);
    }
}
