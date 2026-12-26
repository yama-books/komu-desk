using System.Windows;
using KomuDesk.Core;
using Forms=System.Windows.Forms;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private const double MiniHeight=260;
    // Mini shows the clock and the moment card only, so its height follows the card.
    private void FitMini(bool mini){MinHeight=mini?150:260;SizeToContent=mini?SizeToContent.Height:SizeToContent.Manual;}
    private static double SystemScale()=>Forms.Screen.PrimaryScreen is {} primary&&SystemParameters.PrimaryScreenWidth>0?primary.Bounds.Width/SystemParameters.PrimaryScreenWidth:1;
    private static WindowArea[] MonitorAreas()
    {
        double scale=SystemScale();
        return Forms.Screen.AllScreens.Select(s=>new WindowArea(s.WorkingArea.Left/scale,s.WorkingArea.Top/scale,s.WorkingArea.Width/scale,s.WorkingArea.Height/scale)).ToArray();
    }
    private void RestorePlacement()
    {
        var work=SystemParameters.WorkArea;WindowStartupLocation=WindowStartupLocation.Manual;
        Apply(WindowPlacement.Restore(data.Display,Width,Height,new(work.Left,work.Top,work.Width,work.Height),MonitorAreas()));
    }
    private void Apply(WindowArea area){Width=area.Width;Height=area.Height;Left=area.Left;Top=area.Top;}
    // A minimized or maximized window reports temporary bounds. Remember the ordinary ones.
    private void CapturePlacement(Preferences display)
    {
        var bounds=WindowState==WindowState.Normal?new Rect(Left,Top,Width,Height):RestoreBounds;
        if(bounds.IsEmpty||!double.IsFinite(bounds.Left)||!double.IsFinite(bounds.Top))return;
        display.Placed=true;display.Left=bounds.Left;display.Top=bounds.Top;display.Width=bounds.Width;if(!display.Mini)display.Height=bounds.Height;
    }
    private void KeepOnScreen()
    {
        if(WindowState!=WindowState.Normal)return;
        var now=new WindowArea(Left,Top,Width,Height);var next=WindowPlacement.Fit(now,MonitorAreas());
        if(next!=now)Apply(next);
    }
    private void WatchDisplays(bool on)
    {
        if(on)Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplaysChanged;else Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplaysChanged;
    }
    private void DisplaysChanged(object? sender,EventArgs e)=>Dispatcher.BeginInvoke(KeepOnScreen,System.Windows.Threading.DispatcherPriority.Background);
}
