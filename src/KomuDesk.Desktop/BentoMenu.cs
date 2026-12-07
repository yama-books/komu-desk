using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private static readonly Dictionary<string,BitmapSource> IconCache=new(StringComparer.Ordinal);
    internal static Image AssetIcon(string id,double size=24)
    {
        if(!IconCache.TryGetValue(id,out var image))
        {
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource=new Uri("pack://application:,,,/KOMU-DESK;component/Assets/Icons/"+id+".png");
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            IconCache[id]=image=bitmap;
        }
        return new Image{Source=image,Width=size,Height=size,Stretch=Stretch.Uniform,IsHitTestVisible=false};
    }
    private static FrameworkElement IconText(string id,string label,double size=17)
    {
        var row=Horizontal();row.VerticalAlignment=VerticalAlignment.Center;
        var icon=Glyph(id,size);icon.Margin=new Thickness(0,0,4,0);
        Add(row,icon,Text(label,12));return row;
    }
    private static Button Tile(string id,string label,string hint,Action action)
    {
        var icon=Glyph(id,29);icon.Margin=new Thickness(0,0,0,5);
        var name=Text(label,13,true);name.TextAlignment=TextAlignment.Center;
        var sub=Text(hint,10,false,Muted);sub.TextAlignment=TextAlignment.Center;
        var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center};
        Add(stack,icon,name,sub);
        var button=WidgetButton(stack,label+"："+hint,action);
        button.Padding=new Thickness(8,10,8,10);
        button.MinHeight=86;button.Margin=new Thickness(4);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        return button;
    }
    internal FrameworkElement BuildSettingsContent(Action<Action> open,Action close)
    {
        // Legacy preview entry shares the live settings builder, rather than maintaining a parallel menu.
        var panel=new DockPanel{Margin=new Thickness(12)};
        var footer=Tool("close","閉じる",close);DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
        panel.Children.Add(BuildSettingsPage(open));return panel;
    }
}
