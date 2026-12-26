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
        LessonEngine.Count(data,from,to,now);
        return Enumerable.Range(0,(to-from).Days+1).Select(i=>{
            var date=from.AddDays(i);var dayResult=LessonEngine.Day(data,date,now);
            var cells=new string[periods.Length];var fills=new Brush[periods.Length];
            for(int j=0;j<periods.Length;j++)
            {
                var l=dayResult.Lessons.FirstOrDefault(x=>x.Period==periods[j]);
                if(l==null||group!=""&&l.GroupId!=group){cells[j]=group==""&&!dayResult.Configured?"未設定":"";fills[j]=White;continue;}
                var state=l.State switch{"confirmed"=>"確定","estimated"=>"推定","remaining"=>"予定","cancelled"=>"休講",_=>"要確認"};
                cells[j]=data.GroupName(l.GroupId)+"\n"+state+(l.Kind=="exam"?(LessonEngine.CountsLesson(data,l)?" · 考査":" · 考査（除外）"):!l.Countable?" · 計上外":"");
                fills[j]=ToneFor(new AgendaRow(date,"lesson","",data.GroupName(l.GroupId),l.Start,2,l.State,l)).Fill;
            }
            var relevant=dayResult.Lessons.Where(l=>(group==""||l.GroupId==group)&&(l.State=="unresolved"||LessonEngine.CountsLesson(data,l))).ToArray();
            var change=DayScheduleLabel(date);var events=string.Join(" / ",Rows(date,false).Where(r=>r.Source is "local" or "google").Select(r=>r.Title));
            return new LedgerRow(date,SchoolData.Iso(date),new[]{"日","月","火","水","木","金","土"}[(int)date.DayOfWeek],string.Join(" / ",new[]{change,events}.Where(x=>x!="")),cells,fills,relevant.Count(l=>l.State=="confirmed"),relevant.Count(l=>l.State=="estimated"),relevant.Count(l=>l.State=="remaining"));
        }).Where(row=>group==""||row.Cells.Any(cell=>cell!="")).ToArray();
    }
    private void LessonLedger()
    {
        var w=Dialog("授業時数 · 実施授業一覧",1150,740);w.Content=BuildLedgerContent();w.ShowDialog();
    }
    private FrameworkElement BuildLedgerContent(bool title=true)
    {
        var root=new DockPanel{Margin=new Thickness(12)};
        var top=new StackPanel();if(title)top.Children.Add(Text("実施授業一覧",22,true));
        var from=new DatePicker{SelectedDate=countFrom??SchoolData.ParseDate(data.YearFrom)};
        var to=new DatePicker{SelectedDate=countTo??SchoolData.ParseDate(data.YearTo)};
        var groups=new ComboBox{ItemsSource=new[]{new Choice("","すべての授業")}.Concat(GroupChoices()).ToArray(),SelectedValuePath="Id",DisplayMemberPath="Label",SelectedValue=ValidLessonGroup(),MinWidth=160};
        System.Windows.Automation.AutomationProperties.SetName(groups,"授業日対象授業");
        var summary=Text("",12,true);var grid=Table();grid.IsReadOnly=true;grid.SelectionUnit=DataGridSelectionUnit.Cell;grid.SelectionMode=DataGridSelectionMode.Single;grid.CanUserReorderColumns=false;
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
                grid.Columns.Add(Column("日付","DateLabel",98));grid.Columns.Add(Column("曜","Weekday",40));grid.Columns.Add(Column("予定・時程","Events",170));
                for(int i=0;i<periods.Length;i++)
                {
                    var c=Column(periods[i]+"限","Cells["+i+"]",126);var style=new Style(typeof(DataGridCell));style.Setters.Add(new Setter(Control.BackgroundProperty,new Binding("Fills["+i+"]")));c.CellStyle=style;grid.Columns.Add(c);
                }
                grid.Columns.Add(Column("確定","Confirmed",58));grid.Columns.Add(Column("推定","Estimated",58));grid.Columns.Add(Column("残","Remaining",58));grid.FrozenColumnCount=2;grid.ItemsSource=rows;
                countFrom=a;countTo=b;summary.Text=$"確定 {rows.Sum(r=>r.Confirmed)} / 推定 {rows.Sum(r=>r.Estimated)} / 残予定 {rows.Sum(r=>r.Remaining)} / 合計見込み {rows.Sum(r=>r.Confirmed+r.Estimated+r.Remaining)}";
            }catch(Exception){grid.ItemsSource=null;summary.Text="期間を確認してください。";}
        }
        (LedgerRow? row,int period) Selected()
        {
            var row=grid.CurrentCell.Item as LedgerRow;
            int col=grid.CurrentCell.Column?.DisplayIndex??-1;int period=col>=3&&col<3+periods.Length?periods[col-3]:0;if(row!=null&&period>0&&ValidLessonGroup()!=""&&row.Cells[col-3]=="")return(null,0);return(row,period);
        }
        void Detail()
        {
            var (row,period)=Selected();if(row==null)return;
            if(period==0){EditDay(row.Date);Refresh();return;}
            var l=LessonEngine.Day(data,row.Date,DateTime.Now).Lessons.FirstOrDefault(x=>x.Period==period);
            if(l!=null)LessonDetail(l);else EditLedgerSlot(row.Date,period);Refresh();
        }
        var bar=new WrapPanel();Add(bar,Text("期間"),from,Text("～"),to,groups,Primary("calendar","表示",Refresh));
        var selection=Text("",12,true);var actions=new WrapPanel();var dayButton=Tool("edit","日別変更",()=>{var(r,_)=Selected();if(r!=null){EditDay(r.Date);Refresh();}});var slotButton=Tool("edit","時限変更",()=>{var(r,n)=Selected();if(r!=null&&n>0){EditLedgerSlot(r.Date,n);Refresh();}});var detailButton=Tool("check","授業詳細",Detail);var attendanceButton=Tool("spreadsheet","出欠簿",()=>{var(row,n)=Selected();if(row==null||n<=0)return;var l=LessonEngine.Day(data,row.Date,DateTime.Now).Lessons.FirstOrDefault(x=>x.Period==n);if(l!=null)OpenAttendance(l);});Add(actions,dayButton,slotButton,detailButton,attendanceButton);
        void SelectionChanged(){var(r,n)=Selected();var lesson=r==null||n==0?null:LessonEngine.Day(data,r.Date,DateTime.Now).Lessons.FirstOrDefault(x=>x.Period==n);selection.Text=r==null?"":DayText(r.Date)+(n>0?" · "+n+"限"+(lesson!=null?" · "+data.GroupName(lesson.GroupId):" · 空き"):" · 日別");dayButton.IsEnabled=r!=null;slotButton.IsEnabled=r!=null&&n>0;detailButton.IsEnabled=lesson!=null;attendanceButton.IsEnabled=lesson!=null&&lesson.State is "confirmed" or "estimated" or "remaining";}grid.CurrentCellChanged+=(_,_)=>SelectionChanged();SelectionChanged();
        Add(top,bar,summary,selection,actions);DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);root.Children.Add(grid);grid.MouseDoubleClick+=(_,_)=>Detail();
        groups.SelectionChanged+=(_,_)=>Refresh();Refresh();
        // A school year is long. Start at today instead of April.
        grid.Loaded+=(_,_)=>{if(grid.Items.OfType<LedgerRow>().FirstOrDefault(r=>r.Date>=DateTime.Today.AddDays(-2)) is {} near&&grid.Items.Count>0){grid.ScrollIntoView(grid.Items[grid.Items.Count-1]);grid.UpdateLayout();grid.ScrollIntoView(near);}};
        return root;
    }
    private void EditLedgerSlot(DateTime date,int period)
    {
        string iso=SchoolData.Iso(date);
        if(data.Actuals.Any(a=>a.Date==iso&&a.Period==period)){MessageBox.Show("確定済み実績はこの操作では変更しません。");return;}
        var current=data.Changes.FirstOrDefault(x=>x.Date==iso&&x.Period==period);
        var w=Dialog("個別時限変更",510,460);var p=new StackPanel();
        var action=new ComboBox{ItemsSource=new[]{new Choice("normal","基本時間割に戻す"),new Choice("cancel","休講"),new Choice("replace","授業を置換・追加")},DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=current?.Action??"normal"};
        var group=new ComboBox{ItemsSource=GroupChoices(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=current?.GroupId??LessonEngine.Day(data,date,DateTime.Now).Lessons.FirstOrDefault(l=>l.Period==period)?.GroupId};
        var kind=new ComboBox{ItemsSource=new[]{new Choice("normal","通常授業"),new Choice("exam","考査")},DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=current?.Kind??"normal"};
        var reason=new TextBox{Text=current?.Reason??""};
        var modes=new WrapPanel();var selection=Text("",12,true,Muted);var target=new StackPanel();Field(target,"変更先の授業",group);Field(target,"種別",kind);
        void State(){selection.Text="選択中："+((action.SelectedItem as Choice)?.Label??"");target.Visibility=(string?)action.SelectedValue=="replace"?Visibility.Visible:Visibility.Collapsed;}
        foreach(var item in new[]{("restore","基本に戻す","normal"),("close","休講","cancel"),("timetable","置換・追加","replace")}){var id=item.Item3;modes.Children.Add(Tile(item.Item1,item.Item2,"クリックして選択",()=>{action.SelectedValue=id;State();}));}Add(p,modes,selection,target);State();Field(p,"理由",reason);
        var actions=new WrapPanel();Add(actions,Primary("save","保存",()=>{
            var mode=action.SelectedValue as string;if(mode=="replace"&&group.SelectedValue==null){MessageBox.Show(w,"授業を選択してください。");return;}
            var draft=data.Clone();if(draft.Actuals.Any(a=>a.Date==iso&&a.Period==period))return;
            draft.Changes.RemoveAll(c=>c.Date==iso&&c.Period==period);
            if(mode is "cancel" or "replace")draft.Changes.Add(new LessonChange{Date=iso,Period=period,Action=mode,GroupId=mode=="replace"?(string)group.SelectedValue:"",Kind=(string?)kind.SelectedValue??"normal",Reason=reason.Text.Trim()});
            if(Commit(draft))w.Close();
        }),Tool("close","取消",w.Close));
        w.Content=FormLayout(DayText(date)+" "+period+"限","通常時程・全休・確定実績の規則は維持します。",p,actions);w.ShowDialog();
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
            var w=Application.Current.Windows.OfType<Window>().SingleOrDefault(x=>x.Title=="授業時数 · 実施授業一覧");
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
