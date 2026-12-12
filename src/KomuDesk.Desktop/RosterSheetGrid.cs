using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;

// Sparse worksheet canvas: render only visible cells; all source coordinates remain accessible.
internal sealed class RosterSheetGrid : Grid
{
    internal readonly record struct CellRange(int Top,int Left,int Bottom,int Right);
    private readonly Surface canvas;
    private readonly ScrollBar v=new(){Orientation=Orientation.Vertical,SmallChange=1};
    private readonly ScrollBar h=new(){Orientation=Orientation.Horizontal,SmallChange=1};
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(75)};
    private Dictionary<(int,int),RosterCell> cells=new();
    private HashSet<int> hiddenRows=new(),hiddenCols=new();
    private RosterRegion[] regions=Array.Empty<RosterRegion>();
    private readonly Dictionary<int,double> widths=new();
    private int rows=1,cols=1,ar=1,ac=1,br=1,bc=1,dragMode,resizeCol;
    private double resizeX,resizeWidth;
    private bool dragging;
    private const double RH=25,HH=26,LW=48,CW=116;
    public event Action? SelectionChanged;
    internal string SheetName{get;private set;}="";
    internal CellRange Range=>new(Math.Min(ar,br),Math.Min(ac,bc),Math.Max(ar,br),Math.Max(ac,bc));
    internal string Address=>Addr(Range.Top,Range.Left)+(Range.Top==Range.Bottom&&Range.Left==Range.Right?"":":"+Addr(Range.Bottom,Range.Right));
    internal string SelectionSummary=>$"{Range.Bottom-Range.Top+1}行 × {Range.Right-Range.Left+1}列";
    internal string SelectedValue=>cells.GetValueOrDefault((br,bc))?.Value??"";
    private static string Addr(int r,int c)=>LessonReports.ExcelColumn(c)+r;
    internal RosterSheetGrid()
    {
        RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});RowDefinitions.Add(new(){Height=GridLength.Auto});
        ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        canvas=new Surface(this){Focusable=true,ClipToBounds=true};Children.Add(canvas);
        SetColumn(v,1);Children.Add(v);SetRow(h,1);Children.Add(h);
        v.ValueChanged+=(_,_)=>canvas.InvalidateVisual();h.ValueChanged+=(_,_)=>canvas.InvalidateVisual();
        canvas.SizeChanged+=(_,_)=>UpdateScroll();
        timer.Tick+=(_,_)=>{if(!dragging||resizeCol!=0)return;var p=Mouse.GetPosition(canvas);if(dragMode is 0 or 1){if(p.Y<HH)v.Value=Math.Max(0,v.Value-1);else if(p.Y>canvas.ActualHeight-8)v.Value=Math.Min(v.Maximum,v.Value+1);}if(dragMode is 0 or 2){if(p.X<LW)h.Value=Math.Max(0,h.Value-1);else if(p.X>canvas.ActualWidth-8)h.Value=Math.Min(h.Maximum,h.Value+1);}Extend(p);};
        canvas.LostMouseCapture+=(_,_)=>{dragging=false;resizeCol=0;timer.Stop();};
        canvas.MouseLeftButtonDown+=Down;canvas.MouseMove+=Move;
        canvas.MouseLeftButtonUp+=(_,e)=>{if(dragging){if(resizeCol==0)Extend(e.GetPosition(canvas));dragging=false;resizeCol=0;timer.Stop();canvas.ReleaseMouseCapture();e.Handled=true;}};
        canvas.PreviewMouseWheel+=(_,e)=>{var bar=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?h:v;bar.Value=Math.Clamp(bar.Value-(e.Delta/120.0)*3,0,bar.Maximum);e.Handled=true;};
        canvas.PreviewKeyDown+=Key;
        Unloaded+=(_,_)=>{timer.Stop();if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();};
    }
    internal void LoadSheet(RosterSheet? s)
    {
        if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();
        SheetName=s?.Name??"";cells=s?.Cells.ToDictionary(c=>(c.Row,c.Column))??new();
        hiddenRows=(s?.HiddenRows??Array.Empty<int>()).ToHashSet();hiddenCols=(s?.HiddenColumns??Array.Empty<int>()).ToHashSet();
        rows=Math.Min(100000,Math.Max(25,cells.Keys.Select(x=>x.Item1).DefaultIfEmpty(1).Max()));
        cols=Math.Min(16384,Math.Max(12,cells.Keys.Select(x=>x.Item2).DefaultIfEmpty(1).Max()));
        regions=Array.Empty<RosterRegion>();widths.Clear();ar=ac=br=bc=1;h.Value=v.Value=0;UpdateScroll();Notify();
    }
    internal void SetRegions(RosterRegion[] value){regions=value;canvas.InvalidateVisual();}
    private double WidthOf(int c)=>widths.GetValueOrDefault(c,CW);
    private int Row0=>(int)v.Value+1;
    private int Col0=>(int)h.Value+1;
    private void UpdateScroll(){v.Maximum=Math.Max(0,rows-1);h.Maximum=Math.Max(0,cols-1);v.ViewportSize=Math.Max(1,(canvas.ActualHeight-HH)/RH);h.ViewportSize=Math.Max(1,(canvas.ActualWidth-LW)/CW);v.LargeChange=v.ViewportSize;h.LargeChange=h.ViewportSize;canvas.InvalidateVisual();}
    private void Notify(){canvas.InvalidateVisual();SelectionChanged?.Invoke();}
    private (int Row,int Col) Hit(Point p)
    {
        int row=Math.Clamp(Row0+(int)Math.Floor(Math.Max(0,p.Y-HH)/RH),1,rows),col=Col0;
        double x=LW;while(col<cols&&p.X>=x+WidthOf(col)){x+=WidthOf(col);col++;}
        return(row,col);
    }
    private int ResizeAt(Point p)
    {
        if(p.Y<0||p.Y>=HH||p.X<LW)return 0;double x=LW;
        for(int c=Col0;c<=cols&&x<canvas.ActualWidth;c++){x+=WidthOf(c);if(Math.Abs(x-p.X)<=4)return c;}
        return 0;
    }
    private void Down(object sender,MouseButtonEventArgs e)
    {
        canvas.Focus();if(SheetName==""){e.Handled=true;return;}var p=e.GetPosition(canvas);resizeCol=ResizeAt(p);
        dragging=true;canvas.CaptureMouse();
        if(resizeCol!=0){resizeX=p.X;resizeWidth=WidthOf(resizeCol);e.Handled=true;return;}
        BeginSelection(p,Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));timer.Start();e.Handled=true;
    }
    private void BeginSelection(Point p,bool extend)
    {
        var (r,c)=Hit(p);dragMode=p.Y<HH?(p.X<LW?3:2):p.X<LW?1:0;
        if(!extend){ar=r;ac=c;}
        br=r;bc=c;
        if(dragMode is 1 or 3){ac=1;bc=cols;}if(dragMode is 2 or 3){ar=1;br=rows;}
        Notify();
    }
    private void Move(object sender,MouseEventArgs e)
    {
        var p=e.GetPosition(canvas);
        canvas.Cursor=resizeCol!=0||ResizeAt(p)!=0?Cursors.SizeWE:p.X<LW||p.Y<HH?Cursors.Arrow:Cursors.Cross;
        if(!dragging)return;
        if(resizeCol!=0){widths[resizeCol]=Math.Clamp(resizeWidth+p.X-resizeX,42,500);canvas.InvalidateVisual();return;}
        Extend(p);
    }
    private void Extend(Point p)
    {
        var (r,c)=Hit(p);if(dragMode is 0 or 1)br=r;if(dragMode is 0 or 2)bc=c;Notify();
    }
    private void Key(object sender,KeyEventArgs e)
    {
        if(SheetName=="")return;
        int r=br,c=bc;
        switch(e.Key){case System.Windows.Input.Key.Up:r--;break;case System.Windows.Input.Key.Down:r++;break;case System.Windows.Input.Key.Left:c--;break;case System.Windows.Input.Key.Right:c++;break;case System.Windows.Input.Key.Home:c=1;break;case System.Windows.Input.Key.End:c=cols;break;case System.Windows.Input.Key.PageDown:r+=(int)v.LargeChange;break;case System.Windows.Input.Key.PageUp:r-=(int)v.LargeChange;break;default:return;}
        br=Math.Clamp(r,1,rows);bc=Math.Clamp(c,1,cols);
        if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){ar=br;ac=bc;}
        EnsureVisible();Notify();e.Handled=true;
    }
    private void EnsureVisible()
    {
        if(br<Row0||br>=Row0+Math.Max(1,(int)v.ViewportSize))v.Value=Math.Clamp(br-1,0,v.Maximum);
        if(bc<Col0||bc>=Col0+Math.Max(1,(int)h.ViewportSize))h.Value=Math.Clamp(bc-1,0,h.Maximum);
    }
    internal bool SelectAddress(string value)
    {
        if(SheetName=="")return false;
        try{
            var a=value.Trim().ToUpperInvariant().Replace("$","").Split(':');if(a.Length is <1 or >2)return false;
            (int,int) Parse(string s){var m=System.Text.RegularExpressions.Regex.Match(s,@"^([A-Z]{1,3})([1-9][0-9]{0,5})$");if(!m.Success)throw new FormatException();return(int.Parse(m.Groups[2].Value),GenericRoster.ColumnNumber(m.Groups[1].Value));}
            var (r,c)=Parse(a[0]);var (r2,c2)=Parse(a[^1]);if(r>rows||r2>rows||c>cols||c2>cols)return false;
            (ar,ac,br,bc)=(r,c,r2,c2);EnsureVisible();Notify();return true;
        }catch{return false;}
    }
    internal void CheckCoordinateSelection()
    {
        // Same hit testing and anchor/extend logic as mouse event handlers, without global pointer injection.
        h.Value=v.Value=0;
        BeginSelection(new Point(LW+10,HH+10),false);Extend(new Point(LW+CW*2+10,HH+RH+10));
        if(Address!="A1:C2")throw new InvalidOperationException("worksheet drag range");
        BeginSelection(new Point(LW+CW+10,HH+RH+10),true);
        if(Address!="A1:B2")throw new InvalidOperationException("worksheet shift anchor");
        BeginSelection(new Point(10,HH+RH+10),false);if(Range.Left!=1||Range.Right!=cols||Range.Top!=2)throw new InvalidOperationException("worksheet row header");
        BeginSelection(new Point(LW+CW+10,10),false);if(Range.Top!=1||Range.Bottom!=rows||Range.Left!=2)throw new InvalidOperationException("worksheet column header");
        widths[1]=200;BeginSelection(new Point(LW+170,HH+10),false);if(Address!="A1")throw new InvalidOperationException("worksheet resized hit");
        widths.Clear();h.Value=v.Value=0;SelectAddress("A1");
    }
    private sealed class Surface(RosterSheetGrid owner):FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);var w=ActualWidth;var h=ActualHeight;
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,w,h));
            if(w<=LW||h<=HH)return;
            var line=new Pen(new SolidColorBrush(Color.FromRgb(218,222,224)),1);var outline=new Pen(new SolidColorBrush(Color.FromRgb(30,122,74)),2);
            var shade=new SolidColorBrush(Color.FromRgb(226,241,232));var header=new SolidColorBrush(Color.FromRgb(240,242,244));var registered=new SolidColorBrush(Color.FromRgb(231,238,250));
            void DrawText(string value,Rect rect,Brush brush)
            {
                if(value.Length>300)value=value[..300]+"…";value=value.Replace('\n',' ').Replace('\r',' ');
                dc.PushClip(new RectangleGeometry(rect));
                var t=new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Yu Gothic UI"),12,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(t,new Point(rect.X+4,rect.Y+Math.Max(0,(rect.Height-t.Height)/2)));dc.Pop();
            }
            var range=owner.Range;double x=LW;
            for(int c=owner.Col0;c<=owner.cols&&x<w;c++)
            {
                double width=owner.WidthOf(c);var hr=new Rect(x,0,width,HH);
                dc.DrawRectangle(c>=range.Left&&c<=range.Right?shade:header,line,hr);DrawText(LessonReports.ExcelColumn(c)+(owner.hiddenCols.Contains(c)?" ·":""),hr,Brushes.DimGray);
                double y=HH;
                for(int r=owner.Row0;r<=owner.rows&&y<h;r++,y+=RH)
                {
                    var rect=new Rect(x,y,width,RH);bool selected=r>=range.Top&&r<=range.Bottom&&c>=range.Left&&c<=range.Right;
                    bool assigned=owner.regions.Any(g=>r>=Math.Max(1,g.Header==0?g.FirstRow:g.Header)&&r<=g.LastRow&&c>=g.FirstColumn&&c<=g.LastColumn);
                    dc.DrawRectangle(selected?shade:assigned?registered:Brushes.White,line,rect);
                    if(owner.cells.TryGetValue((r,c),out var cell))DrawText(cell.Invalid&&cell.Value==""?"（未計算）":cell.Value,rect,cell.Invalid?Brushes.DarkRed:Brushes.Black);
                    if(selected){if(r==range.Top)dc.DrawLine(outline,rect.TopLeft,rect.TopRight);if(r==range.Bottom)dc.DrawLine(outline,rect.BottomLeft,rect.BottomRight);if(c==range.Left)dc.DrawLine(outline,rect.TopLeft,rect.BottomLeft);if(c==range.Right)dc.DrawLine(outline,rect.TopRight,rect.BottomRight);}
                    if(r==owner.br&&c==owner.bc)dc.DrawRectangle(null,outline,rect);
                }
                x+=width;
            }
            for(int r=owner.Row0,y=0;r<=owner.rows&&HH+y<h;r++,y+=(int)RH){var rect=new Rect(0,HH+y,LW,RH);dc.DrawRectangle(r>=range.Top&&r<=range.Bottom?shade:header,line,rect);DrawText(r.ToString()+(owner.hiddenRows.Contains(r)?" ·":""),rect,Brushes.DimGray);}
            dc.DrawRectangle(header,line,new Rect(0,0,LW,HH));
        }
    }
}
