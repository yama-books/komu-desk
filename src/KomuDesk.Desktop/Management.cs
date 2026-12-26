using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private Window? management;
    private string managementPage="home";
    // Stable page IDs remain compatible with widget, search, update and report shortcuts.
    private sealed record NavigationPage(string Id,string Icon,string Label);
    private sealed record NavigationGroup(string Id,string Icon,string Label,NavigationPage[] Pages);
    private static readonly NavigationGroup[] ManagementGroups=
    [
        new("home","home","ホーム",[new("home","home","ホーム")]),
        new("calendar","calendar","カレンダー",[new("calendar","calendar","カレンダー")]),
        new("lessons","notebook","授業管理",[new("timetable","timetable","時間割"),new("swap","switch-time","交換・代わり"),new("counts","lesson-count","授業数"),new("lesson-days","calendar","授業日"),new("reports","printer","帳票")]),
        new("students","classes","生徒・出欠",[new("attendance","spreadsheet","授業出欠"),new("roster","classes","生徒名列")]),
        new("exams","calendar-month","考査管理",[new("exams","calendar","考査日程")]),
        new("tasks","tasks","タスク",[new("tasks","tasks","タスク一覧"),new("timer","clock","タイマー")]),
        new("settings","settings","設定",[new("settings","settings","環境・データ"),new("master","classes","学校・年度"),new("google","connection","Google連携"),new("updates","update","更新")])
    ];
    private readonly Dictionary<string,string> lastManagementPages=new();
    private static NavigationGroup GroupFor(string id)=>ManagementGroups.FirstOrDefault(g=>g.Pages.Any(p=>p.Id==id))??ManagementGroups[0];
    private static string CanonicalPage(string id)=>GroupFor(id).Pages.Any(p=>p.Id==id)?id:"home";
    private DateTime agendaDate=DateTime.Today;
    private string agendaMode="月";
    private DateTime agendaFrom=DateTime.Today,agendaTo=DateTime.Today.AddDays(30);
    // Preserve the user's chosen list span across calendar navigation.
    private void AnchorAgendaList(DateTime selected)
    {
        int length=Math.Clamp((agendaTo.Date-agendaFrom.Date).Days+1,1,366);
        agendaFrom=selected.Date;
        agendaTo=agendaFrom.AddDays(Math.Min(length-1,(DateTime.MaxValue.Date-agendaFrom).Days));
    }
    private void EnsureAgendaListContainsSelection()
    {
        if(agendaDate<agendaFrom||agendaDate>agendaTo)AnchorAgendaList(agendaDate);
    }
    private bool[] agendaSources={true,true,true,true};
    private bool showCompleted;
    private Action? refreshManagement;
    private static readonly string[] SourceIds={"local","google","lesson","task"};
    private static readonly string[] SourceNames={"予定","Google予定","授業","タスク"};
    private static string DayText(DateTime d)=>d.ToString("M月d日（ddd）",System.Globalization.CultureInfo.GetCultureInfo("ja-JP"));
    private static Border CardBox(UIElement child)=>new(){Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(12),Margin=new Thickness(3),Child=child};
    private static ScrollViewer PageScroll(UIElement child)=>new(){Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    private void OpenManagement(string page="home",DateTime? date=null)
    {
        if(date.HasValue){agendaDate=date.Value.Date;EnsureAgendaListContainsSelection();}
        managementPage=CanonicalPage(page);
        if(management!=null){refreshManagement?.Invoke();if(management.WindowState==WindowState.Minimized)management.WindowState=WindowState.Normal;management.Activate();return;}
        var w=Dialog("KOMU DESK · 管理",1360,900,false);
        w.MinWidth=Math.Min(720,SystemParameters.WorkArea.Width);w.MinHeight=Math.Min(480,SystemParameters.WorkArea.Height);
        management=w;w.Closing+=(_,e)=>{if(!ConfirmCalendarDraftClose())e.Cancel=true;};w.Closed+=(_,_)=>{ClearCalendarDraft();management=null;refreshManagement=null;undoHost=null;};
        w.Content=BuildManagementContent(page);
        w.Show();
    }
    private void OpenAgenda()=>OpenManagement("calendar",day);
    internal FrameworkElement BuildManagementContent(string initial)
    {
        managementPage=CanonicalPage(initial);
        var root=new Grid();
        var navCol=new ColumnDefinition{Width=new GridLength(176)};
        root.ColumnDefinitions.Add(navCol);root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var nav=new StackPanel{Margin=new Thickness(7)};
        var panel=new Border{Background=Soft,Child=PageScroll(nav)};Grid.SetColumn(panel,0);root.Children.Add(panel);
        var main=new ContentControl{Margin=new Thickness(5,4,5,6),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var workspace=new Grid();workspace.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});workspace.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});workspace.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});workspace.RowDefinitions.Add(new RowDefinition{Height=new GridLength(0)});workspace.Children.Add(main);
        var draftHost=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,Margin=new Thickness(4),Visibility=Visibility.Collapsed};workspace.Children.Add(draftHost);
        void ArrangeDraft(){bool visible=managementPage=="calendar"&&calendarDraft!=null;bool side=workspace.ActualWidth>=960;draftHost.Visibility=visible?Visibility.Visible:Visibility.Collapsed;workspace.ColumnDefinitions[1].Width=visible&&side?new GridLength(350):new GridLength(0);workspace.RowDefinitions[1].Height=visible&&!side?new GridLength(1,GridUnitType.Star):new GridLength(0);Grid.SetColumn(draftHost,side?1:0);Grid.SetRow(draftHost,side?0:1);if(!ReferenceEquals(draftHost.Content,calendarDraft))draftHost.Content=calendarDraft;}
        workspace.SizeChanged+=(_,_)=>ArrangeDraft();
        var content=new DockPanel{Margin=new Thickness(8,4,8,4)};
        var commandBar=new StackPanel{Margin=new Thickness(8,4,8,0)};
        var quick=new WrapPanel();quick.Children.Add(MenuButton("add","追加",("新しい予定",()=>{if(managementPage=="calendar")StartCalendarDraft(false,agendaDate);else{EditAgendaEvent(DateTime.Today);refreshManagement?.Invoke();}}),("新しいタスク",()=>{if(managementPage=="calendar")StartCalendarDraft(true,agendaDate);else{EditAgendaTask(null);refreshManagement?.Invoke();}})));
        var search=BuildGlobalSearch(false);var subnav=new WrapPanel{Margin=new Thickness(0,2,0,3)};var commandRow=new DockPanel();quick.VerticalAlignment=VerticalAlignment.Top;quick.Margin=new Thickness(4,2,0,0);DockPanel.SetDock(quick,Dock.Right);Add(commandRow,quick,search);undoHost=new ContentControl{HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,4),Focusable=false};Add(commandBar,commandRow,subnav,undoHost);DockPanel.SetDock(commandBar,Dock.Top);content.Children.Add(commandBar);content.Children.Add(workspace);Grid.SetColumn(content,1);root.Children.Add(content);
        root.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.F&&(System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Control)!=0){FocusSearch(search);e.Handled=true;}};
        bool compact=false;bool? manualCompact=null;
        bool ShouldCompact()=>root.ActualWidth>0&&root.ActualWidth<760||(manualCompact??managementPage=="calendar");
        void Select(string id){managementPage=CanonicalPage(id);Refresh();}
        void Nav()
        {
            var active=GroupFor(managementPage);lastManagementPages[active.Id]=managementPage;
            nav.Children.Clear();navCol.Width=new GridLength(compact?52:164);
            var toggle=Tool("menu",compact?"メニュー展開":"メニュー折りたたみ",()=>{manualCompact=!compact;compact=ShouldCompact();Nav();},false);nav.Children.Add(toggle);
            foreach(var group in ManagementGroups)
            {
                if(group.Id=="settings")nav.Children.Add(Hairline());
                var b=Tool(group.Icon,group.Label,()=>Select(lastManagementPages.GetValueOrDefault(group.Id,group.Pages[0].Id)),!compact);
                b.HorizontalContentAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Left;
                if(group.Id==active.Id){b.Background=White;b.BorderBrush=Ink;}
                nav.Children.Add(b);
            }
            subnav.Children.Clear();subnav.Visibility=active.Pages.Length>1?Visibility.Visible:Visibility.Collapsed;
            if(active.Pages.Length>1)foreach(var item in active.Pages)
            {
                var b=Tool(item.Icon,item.Label,()=>Select(item.Id));
                if(item.Id==managementPage){b.Background=Soft;b.BorderBrush=Ink;}
                subnav.Children.Add(b);
            }
            quick.Visibility=managementPage is "home" or "calendar"?Visibility.Visible:Visibility.Collapsed;
        }
        void Modal(Action action){action();if(!closing&&PendingUpdate==null)Refresh();}
        string shown="";
        void Refresh()=>KeepFocus(root,Draw);
        void Draw()
        {
            double offset=shown==managementPage&&main.Content is DependencyObject before?PageScrollOf(before)?.VerticalOffset??0:0;shown=managementPage;
            compact=ShouldCompact();Nav();ShowUndo();
            if(management!=null)management.Title="KOMU DESK · "+GroupFor(managementPage).Pages.First(x=>x.Id==managementPage).Label;
            if(managementPage!="swap"){swapNote="";swapPick=null;}
            main.Content=managementPage switch{
                "calendar"=>BuildAgenda(()=>Refresh(),Modal),
                "timetable"=>BuildTimetablePage(Modal),
                "swap"=>BuildSwapPage(Modal),
                "counts"=>BuildCountsPage(Modal),
                "lesson-days"=>BuildLessonDaysPage(Modal),
                "attendance"=>BuildAttendanceHub(Modal,()=>Select("roster")),
                "roster"=>BuildRosterHub(Modal),
                "exams"=>BuildExamHub(Modal),
                "tasks"=>BuildTasksPage(Modal),
                "timer"=>BuildTimerPage(),
                "reports"=>BuildReportsContent(management??this),
                "google"=>BuildGoogleOverview(Modal),
                "master"=>BuildBasicSettingsPage(Modal),
                "settings"=>BuildSettingsPage(Modal),
                "updates"=>PageScroll(BuildUpdateContent()),
                _=>BuildHome(Select,Modal)
            };if(offset>0&&main.Content is FrameworkElement page)page.Loaded+=(_,_)=>PageScrollOf(page)?.ScrollToVerticalOffset(offset);
            ArrangeDraft();calendarContextChanged?.Invoke();
        }
        root.SizeChanged+=(_,_)=>{bool next=ShouldCompact();if(next!=compact){compact=next;Nav();}};
        refreshManagement=Refresh;
        Refresh();return root;
    }
    private static ScrollViewer? PageScrollOf(DependencyObject node)
    {
        if(node is ScrollViewer s&&s.ScrollableHeight>0)return s;if(node is DataGrid or TextBox or ComboBox)return null;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(PageScrollOf(VisualTreeHelper.GetChild(node,i)) is {} found)return found;
        return null;
    }
    // One set of period buttons for every page that asks for a range.
    private WrapPanel PeriodPresets(Action<DateTime,DateTime> choose)
    {
        var first=SchoolData.ParseDate(data.YearFrom);var last=SchoolData.ParseDate(data.YearTo);var row=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        void Preset(string label,DateTime from,DateTime to){if(from<first)from=first;if(to>last)to=last;if(from<=to)row.Children.Add(Tool("calendar",label,()=>choose(from,to)));}
        var month=Agenda.MonthStart(DateTime.Today);Preset("今月",month,month.AddMonths(1).AddDays(-1));
        foreach(var term in data.Terms.Take(4))Preset(term.Name,SchoolData.ParseDate(term.From),SchoolData.ParseDate(term.To));
        Preset("年度全体",first,last);return row;
    }
    private FrameworkElement BuildRosterHub(Action<Action> modal)
    {
        var p=new StackPanel();Add(p,Text("生徒名列",24,true));var tiles=new WrapPanel{Margin=new Thickness(0,4,0,10)};
        void Tile(UIElement face,string name,string id){var b=WidgetButton(face,name,()=>modal(()=>RosterSettings(false,id)));b.Padding=new Thickness(14,10,14,10);b.Margin=new Thickness(0,2,6,4);b.MinWidth=92;tiles.Children.Add(b);}
        foreach(var c in data.Classes){var grade=data.Grades.Find(g=>g.Id==c.GradeId);var face=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center};if(grade!=null)face.Children.Add(Badge(grade.Name,grade.Color));face.Children.Add(Badge(c.Name,c.Color));Tile(face,"名列を開く "+(grade?.Name??"")+" "+c.Name,c.Id);}
        if(data.Classes.Count!=1)Tile(Text("全クラス",13,true),"名列を開く 全クラス","");p.Children.Add(tiles);
        var actions=new WrapPanel();Add(actions,Primary("spreadsheet","名列取り込み",()=>modal(GenericRosterPreview)),Tool("edit","表を貼り付けて登録",()=>modal(()=>RosterSettings(true,""))));p.Children.Add(actions);
        return PageScroll(p);
    }
    private FrameworkElement BuildAttendanceHub(Action<Action> modal,Action roster)
    {
        var p=new StackPanel();Add(p,Text("授業出欠",24,true));
        var first=SchoolData.ParseDate(data.YearFrom);var last=SchoolData.ParseDate(data.YearTo);
        var from=new DatePicker{SelectedDate=countFrom is DateTime a&&a>=first&&a<=last?a:first};
        var to=new DatePicker{SelectedDate=countTo is DateTime b&&b>=first&&b<=last?b:last};
        System.Windows.Automation.AutomationProperties.SetName(from,"出欠開始日");System.Windows.Automation.AutomationProperties.SetName(to,"出欠終了日");
        var note=Text("",12,false,Muted);
        bool Valid()=>from.SelectedDate is DateTime a&&to.SelectedDate is DateTime b&&a>=first&&a<=b&&b<=last;
        var books=new WrapPanel{Margin=new Thickness(0,4,0,8)};
        foreach(var choice in GroupChoices())
        {
            var labels=new WrapPanel();AddGroupLabels(labels,choice.Id);
            var book=WidgetButton(labels,"出欠簿を開く "+choice.Label,()=>{if(!Valid())return;countFrom=from.SelectedDate;countTo=to.SelectedDate;modal(()=>OpenAttendance(groupId:choice.Id,rangeFrom:countFrom,rangeTo:countTo));});
            book.Padding=new Thickness(12,10,12,10);book.Margin=new Thickness(0,2,6,4);books.Children.Add(book);
        }
        void Check(){books.IsEnabled=Valid();note.Text=data.Groups.Count==0?"担当授業がまだありません。設定の「学校・年度」で登録できます。":books.IsEnabled?"":"年度内の期間を選んでください。";}
        from.SelectedDateChanged+=(_,_)=>Check();to.SelectedDateChanged+=(_,_)=>Check();
        var dates=new WrapPanel();Add(dates,from,Text("～"),to,PeriodPresets((a,b)=>{from.SelectedDate=a;to.SelectedDate=b;}));
        var actions=new WrapPanel();Add(actions,Tool("classes","生徒名列へ",roster));
        var today=LessonEngine.Day(data,DateTime.Today,DateTime.Now).Lessons.Where(l=>l.State is "confirmed" or "estimated" or "remaining").ToArray();
        if(today.Length>0)
        {
            var tiles=new WrapPanel{Margin=new Thickness(0,2,0,10)};
            foreach(var lesson in today){var face=new StackPanel();var labels=new WrapPanel();AddGroupLabels(labels,lesson.GroupId);Add(face,Text(lesson.Period+"限  "+lesson.Start,11,false,Muted),labels);var tile=WidgetButton(face,"今日の出欠 "+lesson.Period+"限",()=>modal(()=>OpenAttendance(lesson)));tile.Padding=new Thickness(12,8,12,8);tile.Margin=new Thickness(0,2,6,2);tile.HorizontalContentAlignment=HorizontalAlignment.Left;if(AttendanceStatus(lesson)=="出欠確認済み")tile.Background=LessonTone.Fill;tiles.Children.Add(tile);}
            Add(p,Text("今日",13,true),tiles);
        }
        Add(p,Text("期間を決めて出欠簿を開く",13,true),dates,books,note,actions);Check();return PageScroll(p);
    }
    private FrameworkElement BuildExamHub(Action<Action> modal)
    {
        var p=new StackPanel();Add(p,Text("考査管理",24,true));
        var auto=new CheckBox{Content="期末考査が始まったら通常授業を自動で止める",ToolTip="終了日が未確認でも開始日から止まります。出欠を入力した授業、実施済みの授業、日別の指定を優先します。",IsChecked=data.AutoAcademicEnabled,Margin=new Thickness(0,8,0,8)};
        auto.Click+=(_,_)=>{var d=data.Clone();d.AutoAcademicEnabled=auto.IsChecked==true;if(!Commit(d))auto.IsChecked=data.AutoAcademicEnabled;else refreshManagement?.Invoke();};
        p.Children.Add(auto);
        var resumeAuto=new CheckBox{Content="始業式の翌日から通常授業を再開する",IsChecked=data.Academic?.ResumeNextDay??data.AutoAcademicResumeNextDay,IsEnabled=data.Academic==null,Margin=new Thickness(0,0,0,8)};
        resumeAuto.Click+=(_,_)=>{var d=data.Clone();d.AutoAcademicResumeNextDay=resumeAuto.IsChecked==true;if(!Commit(d))resumeAuto.IsChecked=data.AutoAcademicResumeNextDay;else refreshManagement?.Invoke();};
        p.Children.Add(resumeAuto);
        if(!data.AutoAcademicContextReady)p.Children.Add(Text("出欠記録を読めないため、自動判定を止めています。",12,true,LateTone.Accent));
        var actions=new WrapPanel{Margin=new Thickness(0,8,0,0)};var attendance=Primary("spreadsheet","考査出欠を開く",()=>modal(OpenExamAttendance));attendance.ToolTip="欠席・欠番・対象外を記録し、採点ナビ向けExcel（仮形式）を出力";Add(actions,attendance,Tool("calendar","学期・考査の設定",()=>modal(AcademicSettings)));
        var preview=AcademicSchedule.Derive(data);var periods=new List<(string From,string To,AcademicDay Day)>();
        foreach(var x in (preview?.Days??Array.Empty<AcademicDay>()).Where(x=>x.State=="exam"))
        {
            bool joins=periods.Count>0&&periods[^1].Day.ExamId==x.ExamId&&periods[^1].Day.Reason==x.Reason&&SchoolData.ParseDate(periods[^1].To).AddDays(1)==SchoolData.ParseDate(x.Date);
            if(joins)periods[^1]=(periods[^1].From,x.Date,periods[^1].Day);else periods.Add((x.Date,x.Date,x));
        }
        var dates=new StackPanel{Margin=new Thickness(3,10,0,10)};var today=SchoolData.Iso(DateTime.Today);
        foreach(var x in periods)
        {
            bool past=string.CompareOrdinal(x.To,today)<0;var mine=data.Academic?.Exams.Count(e=>e.Status=="scheduled"&&e.ExamId==x.Day.ExamId&&string.CompareOrdinal(e.Date,x.From)>=0&&string.CompareOrdinal(e.Date,x.To)<=0)??0;
            var details=new List<string>();details.Add(x.Day.Reason.Contains("期末")?"期末考査":x.Day.Reason.Contains("中間")?"中間考査":"考査期間");
            if(x.Day.AutomaticGradeIds is string[] ids)details.Add(string.Join("・",data.Grades.Where(g=>ids.Contains(g.Id)).Select(g=>g.Name)));if(mine>0)details.Add("担当の考査 "+mine+"件");
            var row=new StackPanel();Add(row,Text(DayText(SchoolData.ParseDate(x.From))+(x.From==x.To?"":" ～ "+DayText(SchoolData.ParseDate(x.To))),15,true,past?Muted:Ink),Text(string.Join(" · ",details)+(past?" · 終了":string.CompareOrdinal(x.From,today)<=0?" · 期間中":""),12,false,Muted));
            var open=WidgetButton(row,"考査の日を開く "+x.From,()=>{agendaDate=SchoolData.ParseDate(x.From);agendaMode="週";managementPage="calendar";refreshManagement?.Invoke();});open.HorizontalContentAlignment=HorizontalAlignment.Left;open.Padding=new Thickness(12,8,12,8);open.Margin=new Thickness(0,3,0,3);dates.Children.Add(open);
        }
        if(periods.Count==0)dates.Children.Add(Text("考査の日程はまだありません。カレンダーに「期末考査開始」「期末考査終了」の予定を入れると、ここに表示します。",13,false,Muted));
        foreach(var issue in preview?.Issues??Array.Empty<string>())dates.Children.Add(Text(issue,12,false,LateTone.Accent));
        p.Children.Insert(1,dates);p.Children.Insert(1,actions);
        return PageScroll(p);
    }
    private FrameworkElement BuildTimerPage()
    {
        var p=new StackPanel{MaxWidth=760,HorizontalAlignment=HorizontalAlignment.Left};Add(p,Text("タイマー",24,true));var actions=new WrapPanel();
        if(focusStorageBlocked)
        {
            bool copy=FocusStore.Previous(FocusPath)!=null;var note=new StackPanel();Add(note,Text("タイマーの記録を読み込めませんでした",15,true,LateTone.Accent),Text((copy?"直前に保存した記録に戻せます。":"使える控えがないので、新しい記録で始めます。")+"読めなかったファイルは消さずに残します。",12,false,Muted),Primary(copy?"undo":"add",copy?"直前の記録に戻す":"新しい記録で始める",RecoverFocus));p.Children.Add(CardBox(note));
        }
        if(focusBook.Active is FocusSession active){var now=new StackPanel();Add(now,Text(focusRunning?"計測中":"一時停止中",11,true,Muted),Text(active.Title,17,true),Text((active.Current?.Title is string stage&&stage!=active.Title?stage+" · ":"")+"作業時間 "+FocusSession.Clock(active.TotalSeconds),12,false,Muted));p.Children.Add(CardBox(now));Add(actions,Primary("clock","タイマーを開く",OpenFocus),Tool("add","新しいタイマー",()=>{OpenFocus();ShowFocusSetup();}));}
        else actions.Children.Add(Primary("add","新しいタイマー",()=>{OpenFocus();ShowFocusSetup();}));
        p.Children.Add(actions);
        if(focusBook.History.Count>0)
        {
            var title=Text("最近の記録",14,true);title.Margin=new Thickness(3,14,0,3);p.Children.Add(title);
            foreach(var s in focusBook.History.OrderByDescending(s=>s.Archived).Take(5)){var row=new StackPanel();Add(row,Text(s.Title,14,true),Text($"{s.Archived?.ToLocalTime():M/d HH:mm} · {FocusSession.Clock(s.TotalSeconds)}"+(s.AllDone?"":" · 未完了あり"),12,false,Muted));p.Children.Add(CardBox(row));}
            p.Children.Add(Tool("notebook","すべての記録",ShowFocusHistory));
        }
        return PageScroll(p);
    }
    private string GoogleSummary(DateTime date)
    {
        var s=googleState?.Snapshot;
        if(googleState==null)return demo?"Google：デモ（通信なし）":"Google：未連携 / "+googleStatus;
        if(s==null)return "Google：未取得 / "+googleStatus;
        return "Google：最終取得 "+s.LastSuccessUtc.ToLocalTime().ToString("M/d HH:mm")+" / "+(string.CompareOrdinal(SchoolData.Iso(date),s.From)<0||string.CompareOrdinal(SchoolData.Iso(date),s.To)>0?"同期範囲外":googleStatus);
    }
    private IReadOnlyList<AgendaRow> Rows(DateTime d,bool filtered=true,LessonDays? days=null)
    {
        var rows=Agenda.Local(data,d,DateTime.Now,showCompleted,days).Select(r=>r.Source=="local"?r with{State=LocalRowSyncState(r.Key)}:r).ToList();
        var s=googleState?.Snapshot;
        if(s!=null&&googleState!=null&&string.CompareOrdinal(SchoolData.Iso(d),s.From)>=0&&string.CompareOrdinal(SchoolData.Iso(d),s.To)<=0)
            rows.AddRange(s.Events.Where(e=>googleState.Session.SelectedIds.Contains(e.CalendarId)&&e.OnDate(d)&&!IsMirroredGoogle(e,rows,filtered)).Select(e=>{
                int? from=null,to=null;
                if(!e.AllDay)
                {
                    var a=DateTimeOffset.Parse(e.Start,System.Globalization.CultureInfo.InvariantCulture).LocalDateTime;
                    var b=DateTimeOffset.Parse(e.End,System.Globalization.CultureInfo.InvariantCulture).LocalDateTime;
                    from=(int)Math.Clamp((a-d.Date).TotalMinutes,0,1439);to=(int)Math.Clamp(Math.Ceiling((b-d.Date).TotalMinutes),0,1440);
                }
                return new AgendaRow(d.Date,"google",e.CalendarId+":"+e.Id+":"+e.Start,e.Title,e.DisplayTime(d),e.AllDay?0:e.DisplayTime(d)=="継続"?1:2,StartMinute:from,EndMinute:to);
            }));
        return Agenda.Sort(rows.Where(r=>!filtered||agendaSources[Array.IndexOf(SourceIds,r.Source)]));
    }
    private static string StateText(AgendaRow r)=>r.Source=="lesson"?(r.Lesson?.Kind=="exam"?"考査 · ":"")+LessonStateText(r.State):r.Source=="task"?(r.State=="done"?"完了":"未完了"):r.Source=="google"?"Google · 読取専用":r.State==""?"":LocalSyncStatus(r.State);
    private static string SourceIcon(string source)=>source switch{"lesson"=>"timetable","task"=>"tasks","google"=>"connection",_=>"calendar"};
    // Ordinary rows need no words. Name only what differs: overdue, unsent, cancelled, recorded.
    private static string LineState(AgendaRow r)
    {
        var state=r.Source=="task"?(r.State=="done"?"完了":r.Day<DateTime.Today?"期限超過":""):r.Source=="google"?"Google":r.Source=="lesson"&&r.State is "remaining" or "estimated"?(r.Lesson?.Kind=="exam"?"考査":""):r.Source=="local"&&r.State==""?"":StateText(r);
        return state==""?"":" · "+state;
    }
    private FrameworkElement AgendaLine(AgendaRow r,Action<Action> modal)
    {
        var tone=ToneFor(r);var line=new DockPanel{Margin=new Thickness(0,2,0,2)};
        var mark=ToneMark(tone,24);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
        var content=new StackPanel();
        var meta=new WrapPanel();var icon=Glyph(SourceIcon(r.Source),13);icon.Margin=new Thickness(0,0,5,0);
        Add(meta,icon,Text(r.Time,11,true,tone.Accent),Text(LineState(r),10,false,tone.Accent));
        var title=Text(r.Title,14,true,Ink);title.TextWrapping=TextWrapping.Wrap;title.TextTrimming=TextTrimming.None;
        System.Windows.Automation.AutomationProperties.SetName(title,"予定名");
        Add(content,meta,title);
        var button=WidgetButton(content,r.Title+" "+StateText(r),()=>modal(()=>OpenAgendaRow(r)),false);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new Thickness(3);button.MinWidth=0;button.ContextMenu=AgendaContextMenu(r,modal);
        if(r.Lesson is Lesson lesson&&lesson.State is "confirmed" or "estimated" or "remaining")
        {var attendance=AttendanceStatus(lesson);var shortcut=Tool("spreadsheet","出欠簿 · "+attendance,()=>modal(()=>OpenAttendance(lesson)),false);if(attendance=="出欠確認済み")shortcut.Background=LessonTone.Fill;if(lesson.State=="confirmed"||LessonRecords.CanRecord(lesson,DateTime.Now)){var check=LessonCheck(lesson);DockPanel.SetDock(check,Dock.Right);line.Children.Add(check);}DockPanel.SetDock(shortcut,Dock.Right);line.Children.Add(shortcut);}
        line.Children.Add(button);return ToneCard(line,tone);
    }
    private void OpenAgendaRow(AgendaRow r)
    {
        if(r.Lesson!=null){LessonDetail(r.Lesson);return;}
        if(r.Source=="local"){EditAgendaEvent(r.Day,r.Key);return;}
        if(r.Source=="task"){EditAgendaTask(r.Key,r.Day);return;}
        var w=Dialog("Google予定",450,340);var p=new StackPanel{Margin=new Thickness(16)};
        Add(p,Text(r.Title,20,true),Text(DayText(r.Day)+" "+r.Time),Text("Google予定は読み取り専用です。Googleカレンダーで該当日を開いて編集し、その後KOMU DESKで手動同期してください。",12,false,Muted));
        var actions=new WrapPanel();Add(actions,Primary("calendar","Googleで該当日を開く",()=>{if(demo)return;try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://calendar.google.com/calendar/r/day/"+r.Day.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture)){UseShellExecute=true});}catch(Exception ex){Error(ex);}}),Tool("close","閉じる",w.Close));if(GoogleEditBuildEnabled&&!ValidationProfile.PreviewSync&&!ValidationProfile.Isolated&&googleState?.Session.EditMode==true&&googleState.Snapshot is {} snapshot){var matches=snapshot.Events.Where(x=>x.CalendarId+":"+x.Id+":"+x.Start==r.Key&&googleState.Session.SelectedIds.Contains(x.CalendarId)).ToArray();if(matches.Length==1)actions.Children.Add(Btn("所有予定を限定編集",()=>GoogleOwnedEdit(matches[0],w)));}
        p.Children.Add(actions);w.Content=PageScroll(p);w.ShowDialog();
    }
    private void EditAgendaEvent(DateTime d,string? id=null)
    {
        var w=Dialog(id==null?"予定を追加":"予定を編集",490,690);Action done=w.Close;
        w.Content=EventEditor(d,id,()=>done(),dirty=>done=ProtectDraft(w,dirty));w.ShowDialog();
    }
    private void EditAgendaTask(string? id,DateTime? due=null)
    {
        var w=Dialog(id==null?"タスクを追加":"タスクを編集",490,520);Action done=w.Close;
        w.Content=TaskEditor(id,due,()=>done(),dirty=>done=ProtectDraft(w,dirty));w.ShowDialog();
    }
    private FrameworkElement DayDetail(DateTime d,Action<Action> modal,bool separate=false)
    {
        var p=new StackPanel();Add(p,Text(DayText(d),18,true),Text(GoogleSummary(d),11,false,Muted));
        if(DayScheduleLabel(d)!="")p.Children.Add(Text(DayScheduleLabel(d),13,true));
        var dayResult=LessonEngine.Day(data,d,DateTime.Now);
        if(!dayResult.Configured)p.Children.Add(Text(dayResult.AcademicState=="unresolved"?"学期の区切りが決まっていないため、ふだんの時間割を仮に表示しています。":"この日の時間割は未設定です。",12,false,Muted));
        var rows=Rows(d);
        if(rows.Count==0)p.Children.Add(Text("表示する予定はありません。",13,false,Muted));
        var lessons=rows.Where(r=>r.Source=="lesson").ToArray();if(lessons.Length>0){p.Children.Add(Text("授業",14,true));p.Children.Add(LessonBadges(lessons,modal));}
        foreach(var section in new[]{("予定",new[]{"local","google"}),("タスク",new[]{"task"})}){var list=rows.Where(r=>section.Item2.Contains(r.Source)).ToArray();if(list.Length==0)continue;p.Children.Add(Text(section.Item1,14,true));foreach(var r in list)p.Children.Add(AgendaLine(r,modal));}
        var actions=new WrapPanel();actions.Children.Add(MenuButton("add","この日に追加・変更",("予定を追加",()=>{if(!separate&&managementPage=="calendar")StartCalendarDraft(false,d);else modal(()=>EditAgendaEvent(d));}),("タスクを追加",()=>{if(!separate&&managementPage=="calendar")StartCalendarDraft(true,d);else modal(()=>EditAgendaTask(null,d));}),("この日の時間割を変更",()=>modal(()=>EditDay(d)))));p.Children.Add(actions);
        return CardBox(p);
    }
    private Window? dayDetailWindow;
    private void OpenDayDetail(DateTime d)
    {
        if(dayDetailWindow!=null)return;
        var w=Dialog(DayText(d)+" · 予定とタスク",660,720);dayDetailWindow=w;
        void Draw(){var page=new StackPanel();if(DeleteUndoBar(Draw) is {} undo)page.Children.Add(undo);page.Children.Add(DayDetail(d,action=>{action();Draw();},true));w.Content=PageScroll(page);}
        try{Draw();w.ShowDialog();}finally{dayDetailWindow=null;refreshManagement?.Invoke();}
    }
    private FrameworkElement BuildAgenda(Action refresh,Action<Action> modal)
    {
        var outer=new DockPanel{AllowDrop=!demo};var header=new StackPanel();
        outer.DragOver+=(_,e)=>{e.Effects=e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] a&&a.Length==1&&System.IO.Path.GetExtension(a[0]).Equals(".xlsx",StringComparison.OrdinalIgnoreCase)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        outer.Drop+=(_,e)=>{if(!demo&&e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] a&&a.Length==1&&System.IO.Path.GetExtension(a[0]).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))modal(()=>ImportEventsFile(a[0]));e.Handled=true;};
        var toolbar=new WrapPanel();
        var span=agendaMode switch{"月"=>agendaDate.ToString("yyyy年M月"),"週"=>Agenda.WeekStart(agendaDate).ToString("yyyy年M月d日")+" ～ "+Agenda.WeekStart(agendaDate).AddDays(6).ToString("M月d日"),"日"=>agendaDate.ToString("yyyy年")+DayText(agendaDate),_=>agendaFrom.ToString("yyyy年M月d日")+" ～ "+agendaTo.ToString("M月d日")};
        var periodTitle=Text(span,22,true);periodTitle.Margin=new Thickness(3,0,14,0);periodTitle.MinWidth=134;toolbar.Children.Add(periodTitle);
        void Shift(int n)
        {
            try
            {
                if(agendaMode=="一覧")
                {
                    int length=(agendaTo-agendaFrom).Days+1;
                    DateTime from=agendaFrom.AddDays(n*length),to=agendaTo.AddDays(n*length);
                    agendaFrom=from;agendaTo=to;agendaDate=from;
                }
                else agendaDate=agendaMode=="月"?agendaDate.AddMonths(n):agendaDate.AddDays(n*(agendaMode=="週"?7:1));
                refresh();
            }
            catch(ArgumentOutOfRangeException){MessageBox.Show(Front(),"表示できる日付の範囲を超えています。");}
        }
        Add(toolbar,Tool("chevron-left","前へ",()=>Shift(-1),false),Tool("calendar-today","今日",()=>{agendaDate=DateTime.Today;if(agendaMode=="一覧")AnchorAgendaList(agendaDate);refresh();}),Tool("chevron-right","次へ",()=>Shift(1),false));
        var pick=new DatePicker{SelectedDate=agendaDate,Width=135,Margin=new Thickness(3),VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(pick,"表示日");
        bool updatingPicker=false;
        pick.SelectedDateChanged+=(_,_)=>{if(!updatingPicker&&pick.SelectedDate is DateTime d){agendaDate=d.Date;if(agendaMode=="一覧")AnchorAgendaList(agendaDate);refresh();}};toolbar.Children.Add(pick);
        foreach(var pair in new[]{("月","calendar-month"),("週","calendar-week"),("日","calendar-day"),("一覧","calendar-list")})
        {var b=Tool(pair.Item2,pair.Item1,()=>{agendaMode=pair.Item1;if(agendaMode=="一覧")EnsureAgendaListContainsSelection();refresh();});if(agendaMode==pair.Item1){b.Background=Soft;b.BorderBrush=Ink;}toolbar.Children.Add(b);}
        header.Children.Add(toolbar);
        toolbar.Children.Add(MenuButton("menu","その他",("Google連携・同期",()=>modal(GoogleSettings)),("Excelから予定を取り込む",()=>modal(ImportMore)),("予定を貼り付ける",()=>modal(PasteEvents)),("時間割の変更候補",()=>modal(ScheduleReview)),("予定の一括編集",()=>modal(Events))));
        var filters=new WrapPanel{Margin=new Thickness(2,3,0,4)};
        for(int i=0;i<SourceIds.Length;i++){int n=i;var name=Horizontal();Add(name,ToneMark(Tone(SourceIds[i]),14),Text(SourceNames[i],12));var cb=new CheckBox{Content=name,IsChecked=agendaSources[i],Margin=new Thickness(3,2,12,2),VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(cb,SourceNames[i]+"を表示");cb.Click+=(_,_)=>{agendaSources[n]=cb.IsChecked==true;refresh();};filters.Children.Add(cb);}
        var completed=new CheckBox{Content=Text("完了済み",12),IsChecked=showCompleted,Margin=new Thickness(3,2,12,2),VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(completed,"完了済みを表示");completed.Click+=(_,_)=>{showCompleted=completed.IsChecked==true;refresh();};filters.Children.Add(completed);header.Children.Add(filters);
        if(agendaMode=="一覧")
        {
            var ranges=new WrapPanel();
            void Range(DateTime a,DateTime b){agendaFrom=a;agendaTo=b;agendaDate=a;refresh();}
            Add(ranges,Btn("今日",()=>Range(DateTime.Today,DateTime.Today)),Btn("今週",()=>Range(Agenda.WeekStart(DateTime.Today),Agenda.WeekStart(DateTime.Today).AddDays(6))),Btn("今月",()=>Range(Agenda.MonthStart(DateTime.Today),Agenda.MonthStart(DateTime.Today).AddMonths(1).AddDays(-1))));
            var a=new DatePicker{SelectedDate=agendaFrom,Width=130};var b=new DatePicker{SelectedDate=agendaTo,Width=130};
            System.Windows.Automation.AutomationProperties.SetName(a,"一覧開始日");System.Windows.Automation.AutomationProperties.SetName(b,"一覧終了日");
            var rangeNote=Text("",12,false,Muted);
            void CheckRange()
            {
                int length=a.SelectedDate is DateTime x&&b.SelectedDate is DateTime z?(z.Date-x.Date).Days+1:0;
                bool ok=length is >=1 and <=366;rangeNote.Text=ok?length+"日間":"終わりの日を、始めの日から366日以内にしてください。";
                if(ok&&(a.SelectedDate!=agendaFrom||b.SelectedDate!=agendaTo))Range(a.SelectedDate!.Value,b.SelectedDate!.Value);
            }
            a.SelectedDateChanged+=(_,_)=>CheckRange();b.SelectedDateChanged+=(_,_)=>CheckRange();CheckRange();
            Add(ranges,a,Text("～"),b,rangeNote);header.Children.Add(ranges);
        }
        DockPanel.SetDock(header,Dock.Top);outer.Children.Add(header);
        if(agendaMode=="日"){outer.Children.Add(PageScroll(DayDetail(agendaDate,modal)));return outer;}
        if(agendaMode=="一覧"){outer.Children.Add(AgendaList(modal));return outer;}
        if(agendaMode=="週"){outer.Children.Add(WeekTimeline(refresh,modal));return outer;}
        var days=new Grid{MinWidth=630};for(int i=0;i<7;i++)days.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        days.RowDefinitions.Add(new RowDefinition{Height=new GridLength(29)});
        int gridRows=agendaMode=="月"?6:1;for(int i=0;i<gridRows;i++)days.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        void Place(UIElement element,int row,int col){Grid.SetRow(element,row);Grid.SetColumn(element,col);days.Children.Add(element);}
        var first=agendaMode=="月"?Agenda.WeekStart(Agenda.MonthStart(agendaDate)):Agenda.WeekStart(agendaDate);
        int headerIndex=0;foreach(string label in new[]{"月","火","水","木","金","土","日"}){var h=Text(label,12,true,Muted);h.TextAlignment=TextAlignment.Center;Place(h,0,headerIndex++);}
        var dayDetailHost=new ContentControl{Content=DayDetail(agendaDate,modal)};
        var cells=new List<(DateTime Date,Button Button)>();
        void ChooseDay(DateTime selected)
        {
            agendaDate=selected;
            updatingPicker=true;try{pick.SelectedDate=selected;}finally{updatingPicker=false;}
            // The visible grid remains stable during clicking/double-clicking an adjacent-month cell.
            dayDetailHost.Content=DayDetail(selected,modal);
            foreach(var cell in cells){cell.Button.Background=cell.Date==selected?Soft:cell.Date.Month!=first.AddDays(15).Month?Paper:White;cell.Button.BorderBrush=cell.Date==selected?Ink:cell.Date==DateTime.Today?Muted:Line;cell.Button.BorderThickness=new Thickness(cell.Date==selected?2:1);}
        }
        int length=agendaMode=="月"?42:7;var lessonDays=new LessonDays(data,DateTime.Now);
        for(int i=0;i<length;i++)
        {
            var d=first.AddDays(i);var rows=Rows(d,true,lessonDays);var content=new StackPanel();
            var dateNumber=Text(d.Day.ToString(),15,d==agendaDate||d==DateTime.Today,d.Month!=agendaDate.Month?Muted:d.DayOfWeek==DayOfWeek.Sunday?LateTone.Accent:d.DayOfWeek==DayOfWeek.Saturday?LocalTone.Accent:Ink);dateNumber.TextAlignment=TextAlignment.Center;if(d==DateTime.Today)dateNumber.Foreground=White;content.Children.Add(new Border{Background=d==DateTime.Today?Ink:Brushes.Transparent,CornerRadius=new CornerRadius(13),Width=28,Height=28,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,4),Child=dateNumber});
            var lessons=rows.Where(r=>r.Source=="lesson").ToArray();if(lessons.Length>0)content.Children.Add(LessonBadges(lessons,modal));
            var ordinary=rows.Where(r=>r.Source!="lesson").ToArray();foreach(var r in ordinary.Take(4))content.Children.Add(MonthEntry(r,modal));if(ordinary.Length>4)content.Children.Add(Text("ほか "+(ordinary.Length-4)+"件",11,false,Muted));
            var b=WidgetButton(content,DayText(d)+" "+rows.Count+"件",()=>ChooseDay(d));b.MinHeight=138;b.Padding=new Thickness(6,5,6,5);b.Margin=new Thickness(2);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Top;
            if(d==agendaDate){b.Background=Soft;b.BorderBrush=Ink;b.BorderThickness=new Thickness(2);}else if(d==DateTime.Today)b.BorderBrush=Muted;else if(d.Month!=agendaDate.Month)b.Background=Paper;
            b.ContextMenu=CalendarDayMenu(d,modal);b.PreviewMouseDoubleClick+=(_,e)=>{e.Handled=true;OpenDayDetail(d);};cells.Add((d,b));
            Place(b,i/7+1,i%7);
        }
        var monthPanel=new StackPanel();Add(monthPanel,days,dayDetailHost);
        var monthScroll=new ScrollViewer{Content=monthPanel,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};monthPanel.Width=630;monthScroll.ScrollChanged+=(_,e)=>{if(e.ViewportWidthChange!=0&&monthScroll.ViewportWidth>0)monthPanel.Width=Math.Max(630,monthScroll.ViewportWidth);};outer.Children.Add(monthScroll);return outer;
    }
    internal void SetAgendaModeForSmoke(string mode){agendaMode=mode;}
    internal void CheckUi3Interactions()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        agendaMode="月";agendaDate=new DateTime(2026,11,27);
        Content=BuildManagementContent("calendar");UpdateLayout();
        IEnumerable<DependencyObject> Walk(DependencyObject node)
        {
            yield return node;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var item in Walk(VisualTreeHelper.GetChild(node,i)))yield return item;
        }
        Button Find(string label)=>Walk(this).OfType<Button>().First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label);
        void Click(string label){Find(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        if(Template.FindName("captionButtons",this) is not StackPanel caption||caption.Children.Count<2)throw new InvalidOperationException("chrome buttons");
        Click("次へ");if(agendaDate.Month!=12)throw new InvalidOperationException("next month");
        Click("前へ");if(agendaDate!=new DateTime(2026,11,27))throw new InvalidOperationException("previous month");
        Click(DayText(new DateTime(2026,11,26))+" "+Rows(new DateTime(2026,11,26)).Count+"件");
        DatePicker Picker(string label)=>Walk(this).OfType<DatePicker>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)==label);
        if(agendaDate.Day!=26||Picker("表示日").SelectedDate!=agendaDate)throw new InvalidOperationException("date selection / picker alignment");
        foreach(string mode in new[]{"週","日","一覧","月"}){Click(mode);if(agendaMode!=mode)throw new InvalidOperationException("calendar mode");}
        // Preserve selected day when entering a distant list range and retain explicit span when jumping.
        agendaFrom=new DateTime(2026,10,1);agendaTo=agendaFrom.AddDays(6);
        Click("一覧");if(agendaFrom!=agendaDate||agendaTo!=agendaDate.AddDays(6))throw new InvalidOperationException("list anchor");
        var from=Picker("一覧開始日");var to=Picker("一覧終了日");
        to.SelectedDate=agendaFrom.AddDays(-1);UpdateLayout();if(agendaTo!=agendaFrom.AddDays(6))throw new InvalidOperationException("invalid list range accepted");
        to.SelectedDate=agendaFrom.AddDays(3);UpdateLayout();if(agendaTo!=agendaFrom.AddDays(3))throw new InvalidOperationException("list range not applied");
        Picker("一覧終了日").SelectedDate=agendaFrom.AddDays(6);UpdateLayout();
        Picker("表示日").SelectedDate=new DateTime(2026,12,5);UpdateLayout();
        if(agendaFrom!=new DateTime(2026,12,5)||agendaTo!=agendaFrom.AddDays(6))throw new InvalidOperationException("list range length on jump");
        Click("次へ");if(agendaFrom!=new DateTime(2026,12,12)||agendaTo!=agendaFrom.AddDays(6))throw new InvalidOperationException("list next range");
        Click("前へ");if(agendaFrom!=new DateTime(2026,12,5))throw new InvalidOperationException("list previous range");
        Picker("表示日").SelectedDate=new DateTime(2026,11,26);UpdateLayout();Click("月");
        if(agendaDate!=new DateTime(2026,11,26))throw new InvalidOperationException("return selected day");
        var box=Walk(this).OfType<CheckBox>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="授業を表示");box.IsChecked=false;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(agendaSources[2])throw new InvalidOperationException("agenda filter");
        Click("タスク");if(managementPage!="tasks")throw new InvalidOperationException("navigation");
        Click("カレンダー");if(managementPage!="calendar"||agendaDate.Day!=26)throw new InvalidOperationException("navigation persistence");
        Click("授業管理");if(managementPage!="timetable")throw new InvalidOperationException("lesson group");
        Click("授業数");if(managementPage!="counts")throw new InvalidOperationException("lesson tab");
        Click("生徒・出欠");if(managementPage!="attendance")throw new InvalidOperationException("student group");
        string attendanceTile="出欠簿を開く "+data.GroupName(data.Groups.First().Id);if(!Find(attendanceTile).IsEnabled)throw new InvalidOperationException("attendance hub selection");
        Click("生徒名列");if(managementPage!="roster")throw new InvalidOperationException("roster tab");
        Find("名列取り込み");var rosterClass=data.Classes.First();string rosterTile="名列を開く "+(data.Grades.Find(g=>g.Id==rosterClass.GradeId)?.Name??"")+" "+rosterClass.Name;Find(rosterTile);
        Click("授業出欠");Find(attendanceTile);
        Click("生徒名列");CheckRosterWorkspace(Find(rosterTile),rosterClass.Id);
        Click("考査管理");if(managementPage!="exams")throw new InvalidOperationException("exam group");
        Click("授業管理");if(managementPage!="counts")throw new InvalidOperationException("group tab memory");
        Click("設定");if(managementPage!="settings")throw new InvalidOperationException("settings group");
        Click("学校・年度");if(managementPage!="master")throw new InvalidOperationException("master tab");
        Click("更新");if(managementPage!="updates")throw new InvalidOperationException("updates tab");
        Click("カレンダー");if(agendaDate.Day!=26||managementPage!="calendar")throw new InvalidOperationException("return calendar");
        agendaSources[2]=true;agendaDate=DateTime.Today;agendaMode="月";Content=BuildManagementContent("calendar");UpdateLayout();
    }
    internal void CheckUiGlyphs(){foreach(var id in GlyphPaths.Keys){var g=Glyph(id);g.Measure(new Size(30,30));}}
    private FrameworkElement BuildHome(Action<string> select,Action<Action> modal)
    {
        var now=Clock();var p=new StackPanel{MaxWidth=1100,HorizontalAlignment=HorizontalAlignment.Stretch};
        p.Children.Add(Text(DayText(now),24,true));
        var moment=MomentView(now,DayFocus.At(data,now));moment.Margin=new Thickness(3,8,3,3);p.Children.Add(moment);
        var daily=new UniformGrid{Columns=3};void Fit(){int n=daily.ActualWidth<560?1:daily.ActualWidth<760?2:3;if(daily.Columns!=n)daily.Columns=n;}daily.SizeChanged+=(_,_)=>Fit();
        StackPanel Section(string title,string page){var card=new StackPanel();var open=Tool("chevron-right",title+"を開く",()=>select(page),false);card.Children.Add(Heading(title,open));daily.Children.Add(CardBox(card));return card;}
        foreach(var (title,page,sources) in new[]{("授業","timetable",new[]{"lesson"}),("予定","calendar",new[]{"local","google"})})
        {
            var card=Section(title,page);var rows=Rows(now.Date,false).Where(r=>sources.Contains(r.Source)).ToArray();
            if(rows.Length==0)card.Children.Add(Small("なし"));
            foreach(var r in rows)card.Children.Add(AgendaLine(r,modal));
        }
        var tasks=Section("タスク","tasks");var focus=DayFocus.Tasks(data.Tasks,now.Date);
        foreach(var t in focus.Urgent)tasks.Children.Add(WidgetTask(t,now.Date));
        if(focus.Urgent.Count==0)tasks.Children.Add(Small("なし"));if(focus.Later.Count>0)tasks.Children.Add(Small("ほか "+focus.Later.Count));
        p.Children.Add(daily);return PageScroll(p);
    }
    private FrameworkElement BuildTimetablePage(Action<Action> modal)
    {
        var start=Agenda.WeekStart(agendaDate);bool weekHasToday=start==Agenda.WeekStart(DateTime.Today);
        var p=new StackPanel();Add(p,Text("時間割",24,true));
        var bar=new WrapPanel();Add(bar,Tool("edit","時間割を編集",()=>modal(PaintWeekly)),Tool("spreadsheet","Excel取り込み",()=>modal(ImportWeeklyFile)),Tool("calendar-day",DayEditorTitle,()=>modal(()=>EditDay(weekHasToday?DateTime.Today:agendaDate))));p.Children.Add(bar);
        var advanced=new WrapPanel();Add(advanced,Tool("calendar","授業なし日をまとめて設定",()=>modal(BulkClosedDays)),Tool("calendar-list","これまでの変更",()=>modal(DayChanges)),Tool("spreadsheet","外部作成の時間割を取り込む",()=>modal(ImportExternalWeekly)),Tool("settings","担当授業・時程の設定",()=>{managementPage="master";refreshManagement?.Invoke();}));p.Children.Add(new Expander{Header="ほかの操作",Content=advanced});
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(64)});
        for(int i=0;i<7;i++)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=96});
        var dates=Enumerable.Range(0,7).Select(i=>start.AddDays(i)).ToArray();
        var lessonDays=new LessonDays(data,DateTime.Now);var days=dates.Select(lessonDays.Day).ToArray();
        var periods=data.Bells.Select(x=>x.Number).Concat(days.SelectMany(d=>d.Lessons.Select(l=>l.Period))).Distinct().Order().ToArray();
        for(int i=0;i<=periods.Length;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        void Put(UIElement element,int r,int c){Grid.SetRow(element,r);Grid.SetColumn(element,c);grid.Children.Add(element);}
        Put(Text("時限",12,true,Muted),0,0);
        for(int j=0;j<7;j++){var d=dates[j];var head=WidgetButton(Text(DayText(d)+(days[j].AcademicState is "exam" or "closed"?(days[j].VisibleLessons.Any(l=>l.Kind=="normal"&&l.State is "remaining" or "estimated")?" · 一部授業なし":" · 授業なし"):days[j].Configured?"":" · 未設定"),11,true),"この日の時間割を変更 "+DayText(d),()=>modal(()=>EditDay(d)));head.Margin=new Thickness(2);if(d==DateTime.Today){head.Background=Soft;head.BorderBrush=Ink;}head.ContextMenu=CalendarDayMenu(d,modal);Put(head,0,j+1);}
        for(int i=0;i<periods.Length;i++)
        {
            int n=periods[i];var bell=data.Bells.Find(b=>b.Number==n);var label=new StackPanel();
            Add(label,Text(n+"限",14,true),Text(bell?.Start??"",10,false,Muted));Put(CardBox(label),i+1,0);
            for(int j=0;j<7;j++)
            {
                var d=dates[j];var l=days[j].VisibleLessons.FirstOrDefault(l=>l.Period==n);
                if(l==null){var empty=WidgetButton(Text(days[j].Configured?"＋":"未設定",11,false,Muted),"授業を入れる "+DayText(d)+" "+n+"限",()=>modal(()=>EditLedgerSlot(d,n)),false);empty.Margin=new Thickness(2);empty.MinHeight=64;Put(empty,i+1,j+1);continue;}
                var labels=new WrapPanel();AddGroupLabels(labels,l.GroupId);
                var cell=new StackPanel();Add(cell,labels,Text(l.Start+"–"+l.End,10,false,Muted));var state=LineState(new AgendaRow(d,"lesson","",data.GroupName(l.GroupId),l.Start,2,l.State,l));if(state!="")cell.Children.Add(Text(state.Trim(' ','·'),10,true,l.State=="unresolved"?LateTone.Accent:Muted));
                var button=WidgetButton(cell,"授業 "+DayText(d)+" "+n+"限",()=>modal(()=>LessonDetail(l)));button.Margin=new Thickness(2);button.MinHeight=64;button.HorizontalContentAlignment=HorizontalAlignment.Left;
                button.ToolTip=DayText(d)+" "+n+"限"+(l.State is "confirmed" or "estimated" or "remaining"?" · "+AttendanceStatus(l):"");{button.ContextMenu=AgendaContextMenu(new AgendaRow(d,"lesson","",data.GroupName(l.GroupId),l.Start,2,l.State,l),modal);}
                Put(button,i+1,j+1);
            }
        }
        var nav=new WrapPanel();Add(nav,Tool("chevron-left","前週",()=>{agendaDate=agendaDate.AddDays(-7);refreshManagement?.Invoke();}),Tool("calendar-today","今週",()=>{agendaDate=DateTime.Today;refreshManagement?.Invoke();}),Tool("chevron-right","翌週",()=>{agendaDate=agendaDate.AddDays(7);refreshManagement?.Invoke();}));nav.Children.Add(Text("  "+DayText(start)+" ～ "+DayText(start.AddDays(6)),14,true));Add(p,nav,new ScrollViewer{Content=grid,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});return PageScroll(p);
    }
    private string lessonGroupFilter="";
    private string ValidLessonGroup()=>data.Groups.Any(g=>g.Id==lessonGroupFilter)?lessonGroupFilter:"";
    private sealed record CountEntry(string Id,string Name,int Confirmed,int Estimated,int Remaining,int Forecast,int Cancelled,int Unresolved);
    private FrameworkElement BuildCountsPage(Action<Action> modal)
    {
        var root=new DockPanel();var top=new StackPanel();Add(top,Text("授業数",24,true));
        var yearStart=SchoolData.ParseDate(data.YearFrom);var yearEnd=SchoolData.ParseDate(data.YearTo);
        var a=new DatePicker{SelectedDate=countFrom is DateTime ca&&ca>=yearStart&&ca<=yearEnd?ca:yearStart};
        var b=new DatePicker{SelectedDate=countTo is DateTime cb&&cb>=yearStart&&cb<=yearEnd?cb:yearEnd};
        var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Single;
        foreach(var (label,key) in new[]{("授業","Name"),("実施済み","Confirmed"),("未記録","Estimated"),("残り","Remaining"),("見込み","Forecast"),("休講","Cancelled"),("要確認","Unresolved")})grid.Columns.Add(Col(label,key));
        var summary=Text("",12,false,Muted);
        var filter=new ComboBox{ItemsSource=new[]{new Choice("","すべての授業")}.Concat(GroupChoices()).ToArray(),SelectedValuePath="Id",DisplayMemberPath="Label",SelectedValue=ValidLessonGroup(),MinWidth=160};
        System.Windows.Automation.AutomationProperties.SetName(filter,"集計対象授業");
        bool valid=false;
        void Count()
        {
            try
            {
                valid=false;
                if(a.SelectedDate is not DateTime from||b.SelectedDate is not DateTime to){grid.ItemsSource=null;summary.Text="期間を指定してください。";return;}
                var group=filter.SelectedValue as string??"";
                var counts=LessonEngine.Count(data,from,to,DateTime.Now).Where(c=>group==""||c.GroupId==group).ToArray();
                lessonGroupFilter=group;valid=true;
                grid.ItemsSource=counts.Select(c=>new CountEntry(c.GroupId,data.GroupName(c.GroupId),c.Confirmed,c.Estimated,c.Remaining,c.Forecast,c.Cancelled,c.Unresolved)).ToArray();
                countFrom=from;countTo=to;
                var days=new LessonDays(data,DateTime.Now);var missing=Enumerable.Range(0,(to-from).Days+1).Count(n=>!days.Day(from.AddDays(n)).Configured);
                summary.Text=$"実施済み {counts.Sum(c=>c.Confirmed)} / 未記録 {counts.Sum(c=>c.Estimated)} / 残り {counts.Sum(c=>c.Remaining)}"+(missing>0?$" / 時間割が未設定の日 {missing}日":"")+$" / 考査は{(data.CountExams?"含む":"除く")}";
            }
            catch(Exception){grid.ItemsSource=null;summary.Text="期間を確認してください。";valid=false;}
        }
        void Go(string page,bool selectedOnly=false)
        {
            var selected=grid.SelectedItem as CountEntry;Count();if(!valid)return;
            if(selected!=null)lessonGroupFilter=selected.Id;
            else if(selectedOnly)return;
            managementPage=page;refreshManagement?.Invoke();
        }
        var bar=new WrapPanel();Add(bar,a,Text("～"),b,PeriodPresets((from,to)=>{a.SelectedDate=from;b.SelectedDate=to;}),filter);a.SelectedDateChanged+=(_,_)=>Count();b.SelectedDateChanged+=(_,_)=>Count();
        var actions=new WrapPanel();var details=Tool("calendar","授業日を確認",()=>Go("lesson-days"));var output=Tool("printer","帳票へ",()=>Go("reports"));var attendance=Tool("spreadsheet","選択授業の出欠簿",()=>{
            var id=(grid.SelectedItem as CountEntry)?.Id??ValidLessonGroup();if(id=="")return;
            Count();if(!valid)return;lessonGroupFilter=id;
            modal(()=>OpenAttendance(groupId:id,rangeFrom:countFrom,rangeTo:countTo));
        });
        var record=Primary("check","終わった授業をまとめて実施済みにする",()=>{
            Count();if(!valid||countFrom is not DateTime from||countTo is not DateTime to)return;var now=DateTime.Now;var group=ValidLessonGroup();
            var pending=LessonRecords.Pending(data,from,to,now).Where(l=>group==""||l.GroupId==group).ToArray();if(pending.Length==0){MessageBox.Show(Front(),"まだ記録していない授業はありません。","授業の記録");return;}
            if(MessageBox.Show(Front(),$"{DayText(SchoolData.ParseDate(pending[0].Date))} ～ {DayText(SchoolData.ParseDate(pending[^1].Date))}\n終わった授業 {pending.Length}コマを実施済みにします。","授業の記録",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK)RecordHeld(pending);
        });Add(actions,record,details,output,attendance);Add(top,bar,summary,actions);if(UndoBar() is FrameworkElement undo){undo.HorizontalAlignment=HorizontalAlignment.Left;top.Children.Add(undo);}DockPanel.SetDock(top,Dock.Top);Add(root,top,grid);
        grid.SelectionChanged+=(_,_)=>{if(grid.SelectedItem is CountEntry item)lessonGroupFilter=item.Id;attendance.IsEnabled=valid&&(grid.SelectedItem is CountEntry||ValidLessonGroup()!="");};
        grid.MouseDoubleClick+=(_,_)=>Go("lesson-days",true);grid.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Go("lesson-days",true);}};
        filter.SelectionChanged+=(_,_)=>{Count();attendance.IsEnabled=valid&&ValidLessonGroup()!="";};Count();attendance.IsEnabled=valid&&ValidLessonGroup()!="";
        return root;
    }
    private FrameworkElement BuildTasksPage(Action<Action> modal)
    {
        var p=new StackPanel{MaxWidth=1100,HorizontalAlignment=HorizontalAlignment.Stretch};Add(p,Text("タスク",24,true));var actions=new WrapPanel();Add(actions,Tool("add","タスク追加",()=>modal(()=>EditAgendaTask(null))),MenuButton("menu","その他",("タスクの一括編集",()=>modal(Tasks)),("Google自動同期の設定",()=>modal(()=>ConfigureTaskSync()))));p.Children.Add(actions);
        var search=new TextBox{Text=taskSearch,MinHeight=32,Width=240,Margin=new Thickness(3),ToolTip="タスクを絞り込む"};System.Windows.Automation.AutomationProperties.SetName(search,"タスクの絞り込み");var completed=new CheckBox{Content="完了済み",IsChecked=taskCompleted,Margin=new Thickness(10,4,4,4),VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};var filterGlyph=Glyph("filter",16);filterGlyph.Margin=new Thickness(12,0,4,0);Add(actions,filterGlyph,search,completed);
        var items=new StackPanel();p.Children.Add(items);
        void Fill(){taskSearch=search.Text;taskCompleted=completed.IsChecked==true;items.Children.Clear();string now=SchoolData.Iso(DateTime.Today);
            string Group(Todo t)=>t.Done?"完了":t.Due==""?"期限なし":string.CompareOrdinal(t.Due,now)<0?"期限超過":t.Due==now?"今日":"近日";
            foreach(string group in new[]{"期限超過","今日","近日","期限なし","完了"})
            {
                var rows=data.Tasks.Where(t=>Group(t)==group&&DeskSearch.Matches(t.Title+" "+t.Due+" "+Group(t),search.Text)).OrderBy(t=>t.Due).ToArray();
                if(rows.Length==0||group=="完了"&&!taskCompleted)continue;items.Children.Add(Text(group+"  "+rows.Length+"件",14,true,group=="期限超過"?LateTone.Accent:Ink));
                foreach(var t in rows){var row=new DockPanel();var cb=new CheckBox{IsChecked=t.Done,Margin=new Thickness(5),VerticalAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(cb,t.Title+" 完了切替");DockPanel.SetDock(cb,Dock.Left);row.Children.Add(cb);var label=Text(t.Title,14,true,t.Done?Muted:Ink);label.TextWrapping=TextWrapping.Wrap;if(t.Done)label.TextDecorations=TextDecorations.Strikethrough;var details=new StackPanel();Add(details,label,Text(DayFocus.DueLabel(t.Due,DateTime.Today)+(t.Memo!=""?"  · メモあり":""),11,false,Muted));var edit=WidgetButton(details,"タスク詳細",()=>modal(()=>EditAgendaTask(t.Id)),false);edit.HorizontalContentAlignment=HorizontalAlignment.Left;edit.ContextMenu=AgendaContextMenu(new AgendaRow(DateTime.Today,"task",t.Id,t.Title,"期限",4,t.Done?"done":"open"),modal);row.Children.Add(edit);var card=TaskVisualCard(row,t.Done?QuietTone:t.Due!=""&&string.CompareOrdinal(t.Due,now)<0?LateTone:TaskTone);items.Children.Add(card);OnToggled(cb,()=>ChangeTaskDone(t.Id,cb,card,false,Fill)); }
            }
            if(items.Children.Count==0)items.Children.Add(Text("タスクはありません。",13,false,Muted));
        }
        search.TextChanged+=(_,_)=>Fill();completed.Click+=(_,_)=>Fill();Fill();return PageScroll(p);
    }
    private FrameworkElement BuildSettingsPage(Action<Action> modal)
    {
        var p=new StackPanel();Add(p,Text("環境・データ",24,true));
        void Section(string title,string hint,params (string Icon,string Label,Action Open)[] items)
        {
            var body=new StackPanel();body.Children.Add(Text(title,15,true));if(hint!="")body.Children.Add(Text(hint,12,false,Muted));var bar=new WrapPanel();
            foreach(var item in items)bar.Children.Add(Tool(item.Icon,item.Label,()=>modal(item.Open)));
            body.Children.Add(bar);p.Children.Add(CardBox(body));
        }
        Section("外観・ウィンドウ","",("appearance","表示設定",DisplayOptions),("cat","アイコン",TraySettings));
        Section("データ管理","バックアップに名列・出欠・認証情報は入りません。",("backup","バックアップ",Backup),("restore","このPCの控えから戻す",RestoreLocalCopy),("restore","ファイルから復元",Restore),("backup","暗号化データの保全・復元",PrivateDataRecovery));
        var advanced=new WrapPanel();Add(advanced,Tool("spreadsheet","Excel初期移行",()=>modal(ImportExcel)),Tool("spreadsheet","Excel予定追加",()=>modal(ImportMore)));
        p.Children.Add(new Expander{Header="詳細なデータ取り込み",Content=advanced});
        p.Children.Add(new Expander{Header="分析・他アプリ連携",Content=Tool("save","予定の時間記録を出力",()=>modal(ExportEventTiming))});
        return PageScroll(p);
    }
}
