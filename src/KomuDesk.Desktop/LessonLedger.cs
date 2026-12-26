using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private sealed record LedgerRow(DateTime Date,string DateLabel,string Weekday,string Events,string[] Cells,Brush[] Fills,int Confirmed,int Estimated,int Remaining);
    private LedgerRow[] LedgerRows(DateTime from,DateTime to,int[] periods,DateTime now,string group="")
    {
        // Validate the same range and counting policy as the existing totals.
        LessonEngine.Count(data,from,to,now);var days=new LessonDays(data,now);
        return Enumerable.Range(0,(to-from).Days+1).Select(i=>{
            var date=from.AddDays(i);var dayResult=days.Day(date);
            var cells=new string[periods.Length];var fills=new Brush[periods.Length];
            for(int j=0;j<periods.Length;j++)
            {
                var l=dayResult.Lessons.FirstOrDefault(x=>x.Period==periods[j]);
                if(l==null||group!=""&&l.GroupId!=group){cells[j]=group==""&&!dayResult.Configured?"未設定":"";fills[j]=White;continue;}
                var state=LessonStateText(l.State);
                cells[j]=data.GroupName(l.GroupId)+"\n"+state+(l.Kind=="exam"?(LessonEngine.CountsLesson(data,l)?" · 考査":" · 考査（除外）"):!l.Countable?" · 計上外":"");
                fills[j]=ToneFor(new AgendaRow(date,"lesson","",data.GroupName(l.GroupId),l.Start,2,l.State,l)).Fill;
            }
            var relevant=dayResult.Lessons.Where(l=>(group==""||l.GroupId==group)&&(l.State=="unresolved"||LessonEngine.CountsLesson(data,l))).ToArray();
            var change=DayScheduleLabel(date,days);var events=string.Join(" / ",Rows(date,false,days).Where(r=>r.Source is "local" or "google").Select(r=>r.Title));
            return new LedgerRow(date,date.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture),new[]{"日","月","火","水","木","金","土"}[(int)date.DayOfWeek],string.Join(" / ",new[]{change,events}.Where(x=>x!="")),cells,fills,relevant.Count(l=>l.State=="confirmed"),relevant.Count(l=>l.State=="estimated"),relevant.Count(l=>l.State=="remaining"));
        }).Where(row=>group==""||row.Cells.Any(cell=>cell!="")).ToArray();
    }
    private static ScrollViewer? PageScrollOfGrid(DependencyObject node){if(node is ScrollViewer s)return s;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(PageScrollOfGrid(VisualTreeHelper.GetChild(node,i)) is {} found)return found;return null;}
    private void LessonLedger()
    {
        var w=Dialog("授業日の一覧",1150,740);w.Content=BuildLedgerContent();w.ShowDialog();
    }
    private FrameworkElement BuildLedgerContent(bool title=true)
    {
        var root=new DockPanel{Margin=new Thickness(12)};
        var top=new StackPanel();if(title)top.Children.Add(Text("授業日の一覧",22,true));
        var from=new DatePicker{SelectedDate=countFrom??SchoolData.ParseDate(data.YearFrom)};
        var to=new DatePicker{SelectedDate=countTo??SchoolData.ParseDate(data.YearTo)};
        var groups=new ComboBox{ItemsSource=new[]{new Choice("","すべての授業")}.Concat(GroupChoices()).ToArray(),SelectedValuePath="Id",DisplayMemberPath="Label",SelectedValue=ValidLessonGroup(),MinWidth=160};
        System.Windows.Automation.AutomationProperties.SetName(groups,"授業日対象授業");
        var summary=Text("",12,true);var grid=Table();grid.IsReadOnly=true;grid.SelectionUnit=DataGridSelectionUnit.Cell;grid.SelectionMode=DataGridSelectionMode.Single;grid.CanUserReorderColumns=false;grid.CanUserSortColumns=false;grid.Cursor=System.Windows.Input.Cursors.Hand;
        grid.EnableRowVirtualization=true;grid.EnableColumnVirtualization=true;
        int[] periods=Array.Empty<int>();
        void Refresh()
        {
            try
            {
                if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime b)return;
                periods=data.Bells.Select(x=>x.Number).Concat(data.Actuals.Select(x=>x.Period)).Concat(data.Changes.Select(x=>x.Period)).Distinct().Order().ToArray();
                var group=groups.SelectedValue as string??"";var rows=LedgerRows(a,b,periods,DateTime.Now,group);lessonGroupFilter=group;
                grid.FrozenColumnCount=0;grid.Columns.Clear();
                DataGridTextColumn Column(string label,string path,double width)
                {
                    var c=Col(label,path);c.Width=new DataGridLength(width);c.ElementStyle=CellText(true);return c;
                }
                grid.Columns.Add(Column("日付","DateLabel",104));grid.Columns.Add(Column("曜","Weekday",40));grid.Columns.Add(Column("予定・時程","Events",170));
                for(int i=0;i<periods.Length;i++)
                {
                    var c=Column(periods[i]+"限","Cells["+i+"]",126);var style=new Style(typeof(DataGridCell));style.Setters.Add(new Setter(Control.BackgroundProperty,new Binding("Fills["+i+"]")));c.CellStyle=style;grid.Columns.Add(c);
                }
                grid.Columns.Add(Column("実施済み","Confirmed",76));grid.Columns.Add(Column("未記録","Estimated",66));grid.Columns.Add(Column("残り","Remaining",58));grid.FrozenColumnCount=2;grid.ItemsSource=rows;
                countFrom=a;countTo=b;summary.Text=$"実施済み {rows.Sum(r=>r.Confirmed)} / 未記録 {rows.Sum(r=>r.Estimated)} / 残り {rows.Sum(r=>r.Remaining)} / 見込み {rows.Sum(r=>r.Confirmed+r.Estimated+r.Remaining)}";
            }catch(Exception){grid.ItemsSource=null;summary.Text="期間を確認してください。";}
        }
        (LedgerRow? row,int period) Selected()
        {
            var row=grid.CurrentCell.Item as LedgerRow;
            int col=grid.CurrentCell.Column?.DisplayIndex??-1;int period=col>=3&&col<3+periods.Length?periods[col-3]:0;if(row!=null&&period>0&&ValidLessonGroup()!=""&&row.Cells[col-3]=="")return(null,0);return(row,period);
        }
        // The same click as on the timetable: a lesson opens the lesson, an empty cell adds one, a date opens that day.
        void Open()
        {
            var (row,period)=Selected();if(row==null)return;
            var before=data;var scroll=PageScrollOfGrid(grid);double offset=scroll?.VerticalOffset??0;
            var l=period==0?null:LessonEngine.Day(data,row.Date,DateTime.Now).Lessons.FirstOrDefault(x=>x.Period==period);
            if(period==0)EditDay(row.Date);else if(l!=null)LessonDetail(l);else EditLedgerSlot(row.Date,period);
            if(ReferenceEquals(before,data))return;Refresh();grid.UpdateLayout();scroll?.ScrollToVerticalOffset(offset);
        }
        var bar=new WrapPanel();Add(bar,from,Text("～"),to,PeriodPresets((a,b)=>{from.SelectedDate=a;to.SelectedDate=b;}),groups);
        Add(top,bar,summary);DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);root.Children.Add(grid);
        grid.PreviewMouseLeftButtonUp+=(_,e)=>
        {
            DependencyObject? at=e.OriginalSource as DependencyObject;while(at!=null&&at is not DataGridCell&&!ReferenceEquals(at,grid))at=at is Visual?VisualTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at);
            if(at is DataGridCell cell&&cell.IsSelected){e.Handled=true;grid.Dispatcher.BeginInvoke(Open);}
        };
        grid.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Open();}};
        from.SelectedDateChanged+=(_,_)=>Refresh();to.SelectedDateChanged+=(_,_)=>Refresh();
        groups.SelectionChanged+=(_,_)=>Refresh();Refresh();
        // A school year is long. Start at today instead of April.
        grid.Loaded+=(_,_)=>{if(grid.Items.OfType<LedgerRow>().FirstOrDefault(r=>r.Date>=DateTime.Today.AddDays(-2)) is {} near&&grid.Items.Count>0){grid.ScrollIntoView(grid.Items[grid.Items.Count-1]);grid.UpdateLayout();grid.ScrollIntoView(near);}};
        return root;
    }
    internal void CheckLedgerAndWidget()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var a=SchoolData.ParseDate(data.YearFrom);var b=SchoolData.ParseDate(data.YearTo);var now=DateTime.Now;
        var rows=LedgerRows(a,b,data.Bells.Select(x=>x.Number).Order().ToArray(),now);var counts=LessonEngine.Count(data,a,b,now);
        if(rows.Sum(r=>r.Confirmed)!=counts.Sum(c=>c.Confirmed)||rows.Sum(r=>r.Estimated)!=counts.Sum(c=>c.Estimated)||rows.Sum(r=>r.Remaining)!=counts.Sum(c=>c.Remaining))throw new Exception("ledger total mismatch");
        foreach(var count in counts)
        {
            var selected=LedgerRows(a,b,data.Bells.Select(x=>x.Number).Order().ToArray(),now,count.GroupId);
            if(selected.Sum(r=>r.Confirmed)!=count.Confirmed||selected.Sum(r=>r.Estimated)!=count.Estimated||selected.Sum(r=>r.Remaining)!=count.Remaining||selected.Any(r=>r.Cells.All(c=>c=="")))throw new Exception("filtered ledger total mismatch");
        }
        RenderWidget();UpdateLayout();
        int FindHeading(string title)=>body.Children.Cast<UIElement>().ToList().FindIndex(x=>x is DockPanel p&&p.Children.OfType<TextBlock>().Any(t=>t.Text.StartsWith(title,StringComparison.Ordinal)));
        if(!(FindHeading("予定")>=0&&FindHeading("予定")<FindHeading("タスク")&&FindHeading("タスク")<FindHeading("時間割")))throw new Exception("widget order");
        var card=AgendaLine(new AgendaRow(DateTime.Today,"google","fictional","架空の予定名称を横書き表示","終日",0),_=>{});
        card.Measure(new Size(220,double.PositiveInfinity));card.Arrange(new Rect(0,0,220,card.DesiredSize.Height));card.UpdateLayout();
        if(card.DesiredSize.Height>130)throw new Exception("narrow agenda row too tall");
        Exception? failure=null;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=Application.Current.Windows.OfType<Window>().SingleOrDefault(x=>x.Title=="授業日の一覧");
            try
            {
                if(w==null)throw new Exception("ledger dialog missing");w.UpdateLayout();
                IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
                var grid=Walk(w).OfType<DataGrid>().Single();
                if(grid.Items.Count!=rows.Length||grid.FrozenColumnCount!=2||grid.Columns.Count<6)throw new Exception("ledger grid contents");
            }
            catch(Exception ex){failure=ex;}
            finally{w?.Close();}
        }));
        LessonLedger();if(failure!=null)throw failure;
    }
}
