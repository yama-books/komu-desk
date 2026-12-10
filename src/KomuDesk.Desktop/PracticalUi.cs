using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private FrameworkElement? calendarDraft;
    private Func<bool>? calendarDraftDirty;
    private Action? calendarContextChanged;
    private string reportView="ledger";
    private void ClearCalendarDraft(){calendarDraft=null;calendarDraftDirty=null;calendarContextChanged=null;}
    private bool ConfirmCalendarDraftClose()
    {
        if(calendarDraftDirty?.Invoke()!=true)return true;
        if(MessageBox.Show(management??this,"入力途中の予定・タスクがあります。保存せず閉じますか？","入力の確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        ClearCalendarDraft();return true;
    }
    private void StartCalendarDraft(bool task,DateTime date)
    {
        if(calendarDraft!=null&&!ConfirmCalendarDraftClose())return;
        ClearCalendarDraft();
        void End(){ClearCalendarDraft();refreshManagement?.Invoke();}
        void Cancel(){if(ConfirmCalendarDraftClose())End();}
        void Guard(Func<bool> dirty)=>calendarDraftDirty=dirty;
        var editor=task?TaskEditor(null,date,End,Guard,Cancel):EventEditor(date,null,End,Guard,Cancel);
        var p=new DockPanel();var note=Text("カレンダーを見ながら入力できます。閲覧日を変えても入力内容は残ります。",12,false,Muted);note.Margin=new Thickness(9,5,9,0);DockPanel.SetDock(note,Dock.Top);p.Children.Add(note);p.Children.Add(editor);
        calendarDraft=new Border{Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Child=p};refreshManagement?.Invoke();
    }
    private FrameworkElement CalendarDraftContext(DatePicker date,CheckBox? noDue=null)
    {
        var p=new StackPanel{Margin=new Thickness(0,5,0,5)};var rows=new StackPanel();
        void Update(){rows.Children.Clear();if(noDue?.IsChecked==true||date.SelectedDate is not DateTime d){rows.Children.Add(Text("日付を選ぶと、その日の予定を表示します。",12,false,Muted));return;}
            void ListDay(DateTime day,string label){rows.Children.Add(Text(label+" · "+DayText(day),13,true));var list=Rows(day,false).Where(x=>x.State!="done").ToArray();if(list.Length==0)rows.Children.Add(Text("予定はありません。",12,false,Muted));foreach(var row in list){var tone=ToneFor(row);var line=Text(row.Time+"  "+row.Title,12,false,Ink);line.ToolTip=StateText(row);rows.Children.Add(ToneCard(line,tone));}}
            ListDay(agendaDate,"閲覧中");if(agendaDate.Date!=d.Date)ListDay(d,"登録日");}
        calendarContextChanged=Update;date.SelectedDateChanged+=(_,_)=>Update();if(noDue!=null){noDue.Checked+=(_,_)=>Update();noDue.Unchecked+=(_,_)=>Update();}
        Add(p,Tool("calendar","閲覧中の日付を使う",()=>{if(noDue!=null)noDue.IsChecked=false;date.SelectedDate=agendaDate;}),rows);Update();return p;
    }
    private void UpdateGoogleBadge()
    {
        if(googleBadge==null)return;
        var (pending,conflicts)=LocalWriteCounts();
        var warning=conflicts>0||googleStatus.Contains("失敗")||googleStatus.Contains("再認証")||googleStatus.Contains("読み込めません")||googleStatus.Contains("未確認");
        var attention=warning||pending>0;
        googleBadge.Visibility=!demo&&!HasUpdateNotice&&(googleState!=null||attention)?Visibility.Visible:Visibility.Collapsed;
        googleBadge.Content=GlyphText(attention?"connection":"check",warning?"要確認":pending>0?"同期待ち "+pending+"件":googleState?.Snapshot==null?"未取得":"連携済み",12);
        googleBadge.Background=attention?LateTone.Fill:Soft;googleBadge.BorderBrush=attention?LateTone.Accent:Line;
        googleBadge.ToolTip=googleStatus+(ValidationProfile.PreviewSync?" · "+LocalWriteSummary():"")+(googleState?.Snapshot is { } s?" · 最終同期 "+s.LastSuccessUtc.ToLocalTime().ToString("M/d HH:mm"):"");
    }
    private static ScrollViewer WidgetScroll(UIElement child)
    {
        var scroll=new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(0,0,3,0)};
        System.Windows.Automation.AutomationProperties.SetName(scroll,"デスクトップのスクロール");
        if(SystemParameters.HighContrast)return scroll;
        var style=new Style(typeof(ScrollBar));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty,9.0));style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty,9.0));style.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
        style.Setters.Add(new Setter(Control.TemplateProperty,ParseControl("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
          <Grid Background="Transparent" Margin="1,0,1,0">
            <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="Vertical">
              <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
              <Track.Thumb><Thumb MinHeight="24"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border x:Name="grip" Background="#B8B8B3" CornerRadius="4" Margin="1,0"/><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="grip" Property="Background" Value="#797975"/></Trigger><Trigger Property="IsDragging" Value="True"><Setter TargetName="grip" Property="Background" Value="#555550"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
            </Track>
          </Grid>
        </ControlTemplate>
        """)));scroll.Resources[typeof(ScrollBar)]=style;scroll.Loaded+=(_,_)=>{scroll.ApplyTemplate();if(scroll.Template.FindName("PART_VerticalScrollBar",scroll) is ScrollBar bar){bar.Width=9;bar.MinWidth=9;bar.Style=style;}};return scroll;
    }
    internal void CheckM10PracticalUi()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        T Find<T>(string name) where T:FrameworkElement=>Walk(this).OfType<T>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)==name);
        void Click(string name){Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        void AddFromMenu(string name)
        {
            var add=Find<Button>("追加");
            if(Walk(this).OfType<Button>().Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name))throw new InvalidOperationException("duplicate creation control");
            add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
            var menu=add.ContextMenu??throw new InvalidOperationException("add menu missing");
            if(!menu.IsOpen)throw new InvalidOperationException("add menu not opened");
            var choice=menu.Items.OfType<MenuItem>().Single(x=>Equals(x.Header,name));
            menu.IsOpen=false;choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));UpdateLayout();
        }
        var oldDay=day;var empty=Enumerable.Range(0,365).Select(i=>DateTime.Today.AddDays(i)).First(d=>LessonEngine.Day(data,d,DateTime.Now).Lessons.Count==0);
        day=empty;RenderWidget();UpdateLayout();Find<Button>("空の時間割を展開");Click("空の時間割を展開");Find<Button>("時間割を折りたたむ");Click("時間割を折りたたむ");
        var scroll=Find<ScrollViewer>("デスクトップのスクロール");if(!SystemParameters.HighContrast){scroll.ApplyTemplate();if(scroll.Resources[typeof(ScrollBar)] is not System.Windows.Style||scroll.Template.FindName("PART_VerticalScrollBar",scroll) is not ScrollBar sb||sb.Width!=9)throw new InvalidOperationException("slim scrollbar");}
        day=oldDay;RenderWidget();Width=1360;Height=900;agendaDate=DateTime.Today;agendaMode="月";Content=BuildManagementContent("calendar");UpdateLayout();
        if(Walk(this).OfType<Button>().Count(b=>b.MinHeight>=138&&b.Content is StackPanel)<42)throw new InvalidOperationException("large month");
        AddFromMenu("新しい予定");Find<TextBox>("予定名").Text="架空の並行入力";var draft=calendarDraft;Click("次へ");if(!ReferenceEquals(draft,calendarDraft)||Find<TextBox>("予定名").Text!="架空の並行入力")throw new InvalidOperationException("draft lost while navigating");Click("閲覧中の日付を使う");Click("保存");if(calendarDraft!=null||!data.Events.Any(e=>e.Title=="架空の並行入力"&&e.Date==SchoolData.Iso(agendaDate)))throw new InvalidOperationException("inline event save");
        AddFromMenu("新しいタスク");Find<TextBox>("タスク名").Text="架空タスク";Click("保存");if(calendarDraft!=null||!data.Tasks.Any(t=>t.Title=="架空タスク"))throw new InvalidOperationException("inline task save");
        Click("授業管理");Click("授業数");
        var rangeStart=SchoolData.ParseDate(data.YearFrom);var rangeEnd=rangeStart.AddDays(60);
        var pickers=Walk(this).OfType<DatePicker>().ToArray();
        pickers[0].SelectedDate=rangeStart;pickers[1].SelectedDate=rangeEnd;Click("集計");
        var countsGrid=Walk(this).OfType<DataGrid>().Single();
        var chosen=countsGrid.Items.OfType<CountEntry>().First();countsGrid.SelectedItem=chosen;UpdateLayout();
        Click("授業日を確認");
        if(managementPage!="lesson-days"||countFrom!=rangeStart||countTo!=rangeEnd||(string?)Find<ComboBox>("授業日対象授業").SelectedValue!=chosen.Id)throw new InvalidOperationException("lesson workspace context");
        Find<Button>("授業詳細");Click("帳票へ");
        if(managementPage!="reports"||countFrom!=rangeStart||countTo!=rangeEnd||(string?)Find<ComboBox>("帳票対象授業").SelectedValue!=chosen.Id)throw new InvalidOperationException("report workspace context");
        Find<Button>("Excelに保存");
        Find<ComboBox>("帳票対象授業").SelectedValue="";UpdateLayout();
        Click("授業日・進度");if((string?)Find<ComboBox>("授業日対象授業").SelectedValue!="")throw new InvalidOperationException("clear shared group filter");
        Click("カレンダー");AddFromMenu("新しい予定");UpdateLayout();
    }
}
