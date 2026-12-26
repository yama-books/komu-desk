using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    // Original, conventional 24-unit geometric UI symbols. Not a redraw of the cat art.
    private static readonly Dictionary<string,string> GlyphPaths=new()
    {
        ["search"]="M15,15 L21,21 M17,10 A7,7 0 1 1 3,10 A7,7 0 1 1 17,10",
        ["home"]="M3,11 L12,3 21,11 M5,10 V21 H10 V15 H14 V21 H19 V10",
        ["calendar"]="M7,3 V7 M17,3 V7 M6,5 H18 Q21,5 21,8 V18 Q21,21 18,21 H6 Q3,21 3,18 V8 Q3,5 6,5 Z M3,10 H21 M7,14 H8 M12,14 H13 M17,14 H18 M7,17 H8 M12,17 H13",
        ["calendar-month"]="M7,3 V7 M17,3 V7 M6,5 H18 Q21,5 21,8 V18 Q21,21 18,21 H6 Q3,21 3,18 V8 Q3,5 6,5 Z M3,10 H21 M9,10 V21 M15,10 V21 M3,15 H21",
        ["tasks"]="M8,4 H18 Q21,4 21,7 V19 Q21,21 18,21 H6 Q3,21 3,18 V7 Q3,4 6,4 H8 M8,3 H16 V7 H8 Z M7,12 L9,14 12,10 M14,12 H17 M7,17 H17",
        ["settings"]="M10,3 H14 L15,6 18,5 20,8 18,11 21,13 19,17 16,17 14,21 H10 L8,18 5,19 3,15 5,12 3,9 5,6 8,7 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12",
        ["spreadsheet"]="M6,3 H15 L20,8 V19 Q20,21 18,21 H6 Q4,21 4,19 V5 Q4,3 6,3 Z M15,3 V8 H20 M7,11 H17 V18 H7 Z M12,11 V18 M7,14.5 H17",
        ["timetable"]="M6,4 H18 Q21,4 21,7 V18 Q21,21 18,21 H6 Q3,21 3,18 V7 Q3,4 6,4 Z M3,9 H21 M9,9 V21 M15,9 V21 M3,15 H21",
        ["lesson-count"]="M5,19 H21 M6,15 V10 M12,15 V6 M18,15 V3 M3,3 V19",
        ["update"]="M12,3 V14 M7,9 L12,14 17,9 M4,15 V19 Q4,21 6,21 H18 Q20,21 20,19 V15",
        ["printer"]="M7,8 V3 H17 V8 M7,17 H5 Q3,17 3,15 V10 Q3,8 5,8 H19 Q21,8 21,10 V15 Q21,17 19,17 H17 M7,14 H17 V21 H7 Z M17,11 H18",
        ["chevron-down"]="M6,9 L12,15 18,9",
        ["appearance"]="M4,5 H20 V17 H4 Z M9,21 H15 M12,17 V21 M7,9 H17 M7,13 H13",
        ["backup"]="M4,14 H20 V21 H4 Z M12,3 V11 M8,7 L12,3 16,7 M7,18 H9",
        ["restore"]="M4,14 H20 V21 H4 Z M12,3 V11 M8,7 L12,11 16,7 M7,18 H9",
        ["undo"]="M8,13 L4,9 8,5 M4,9 H14 A5.5,5.5 0 0 1 14,20 H9",
        ["bell"]="M5,17 H19 M7,17 V9 A5,5 0 0 1 17,9 V17 M10,20 Q12,22 14,20 M12,3 V4",
        ["classes"]="M11,7 A3,3 0 1 1 5,7 A3,3 0 1 1 11,7 M3,19 V16 Q3,12 8,12 Q13,12 13,16 V19 M16,4 A3,3 0 0 1 16,10 M16,12 Q21,12 21,16 V19",
        ["connection"]="M10,8 L7,5 Q5,3 3,5 Q1,7 3,9 L7,13 Q9,15 11,13 M14,16 L17,19 Q19,21 21,19 Q23,17 21,15 L17,11 Q15,9 13,11 M8,16 L16,8",
        ["notebook"]="M7,3 H19 Q21,3 21,5 V19 Q21,21 19,21 H7 Q5,21 5,19 V5 Q5,3 7,3 Z M3,7 H8 M3,12 H8 M3,17 H8 M11,8 H17 M11,12 H17",
        ["calendar-week"]="M3,5 H21 V21 H3 Z M7,3 V7 M17,3 V7 M3,10 H21 M8,10 V21 M12,10 V21 M16,10 V21",
        ["calendar-day"]="M3,5 H21 V21 H3 Z M7,3 V7 M17,3 V7 M3,10 H21 M8,14 H16 M8,18 H16",
        ["calendar-list"]="M3,5 H21 V21 H3 Z M7,3 V7 M17,3 V7 M3,10 H21 M7,14 H8 M11,14 H18 M7,18 H8 M11,18 H18",
        ["calendar-today"]="M3,5 H21 V21 H3 Z M7,3 V7 M17,3 V7 M3,10 H21 M12,14 L12,17 M10.5,15.5 H13.5",
        ["chevron-left"]="M15,5 L8,12 15,19",["chevron-right"]="M9,5 L16,12 9,19",
        ["filter"]="M3,4 H21 L14,12 V20 L10,18 V12 Z",
        ["sync"]="M20,9 A8,8 0 0 0 6,5 L3,9 M3,3 V9 H9 M4,15 A8,8 0 0 0 18,19 L21,15 M15,15 H21 V21",
        ["add"]="M12,4 V20 M4,12 H20",["edit"]="M4,16 L16,4 20,8 8,20 3,21 Z M14,6 L18,10",
        ["trash"]="M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17",
        ["save"]="M4,3 H17 L21,7 V21 H3 V3 Z M7,3 V10 H16 V3 M7,21 V15 H17 V21",
        ["check"]="M4,12 L10,18 20,6",["close"]="M6,6 L18,18 M18,6 L6,18",
        ["minimize"]="M5,12 H19",["maximize"]="M5,5 H19 V19 H5 Z",
        ["window-restore"]="M8,8 H20 V20 H8 Z M4,16 V4 H16",
        ["pin"]="M9,3 H15 L14,10 18,14 H6 L10,10 Z M12,14 V22",
        ["pin-off"]="M9,3 H15 L14,10 18,14 H6 L10,10 Z M12,14 V22 M3,3 L21,21",
        ["compact"]="M3,5 H21 V19 H3 Z M3,10 H21",
        ["expand"]="M4,10 V4 H10 M14,4 H20 V10 M20,14 V20 H14 M10,20 H4 V14",
        ["clock"]="M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 M12,6 V12 L16,14",
        ["play"]="M8,4 L20,12 8,20 Z",["pause"]="M8,5 V19 M16,5 V19",["switch-time"]="M4,8 H20 M16,4 L20,8 16,12 M20,16 H4 M8,12 L4,16 8,20",["chevron-up"]="M6,15 L12,9 18,15",
        ["grip-stage"]="M9,5 h0.1 M15,5 h0.1 M9,12 h0.1 M15,12 h0.1 M9,19 h0.1 M15,19 h0.1",
        ["menu"]="M4,6 H20 M4,12 H20 M4,18 H20"
    };
    private static FrameworkElement Glyph(string id,double size=18)
    {
        if(!GlyphPaths.TryGetValue(id,out var path))return AssetIcon(id,size);
        var shape=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Stroke=Ink,StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
        var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(shape);
        return new Viewbox{Width=size,Height=size,Child=canvas,IsHitTestVisible=false};
    }
    private static FrameworkElement GlyphText(string id,string label,double size=17)
    {
        var p=Horizontal();var icon=Glyph(id,size);icon.Margin=new Thickness(0,0,5,0);Add(p,icon,Text(label,12));return p;
    }
    private static Button Tool(string id,string label,Action action,bool text=true)
    {
        var b=WidgetButton(text?GlyphText(id,label):Glyph(id),label,action);
        b.MinHeight=32;b.MinWidth=30;b.Margin=new Thickness(2);b.Padding=new Thickness(7,4,7,4);return b;
    }
}
