using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using KomuDesk.Core;
using Microsoft.Win32;

namespace KomuDesk.Desktop;

internal sealed partial class DeskWindow : Window
{
    private readonly LocalStore store;
    private SchoolData data;
    private readonly bool demo;
    private DateTime day = DateTime.Today;
    private DateTime lastToday = DateTime.Today;
    private readonly StackPanel body = new();
    private readonly TextBlock clock = new();
    private readonly TextBlock next = new();
    private readonly DispatcherTimer timer = new() { Interval=TimeSpan.FromSeconds(5) };
    private bool closing;
    internal bool SavedOnClose=>closing;
    internal int KeepPrevious=>data.Display.UpdateKeepPrevious;
    private static readonly Brush Paper = BrushOf("#F7F7F5"), Ink = BrushOf("#202020"), Muted = BrushOf("#606060"), Line = BrushOf("#D4D4D4");
    private static Brush BrushOf(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static TextBlock Text(string value, double size=14, bool strong=false, Brush? color=null) => new()
    { Text=value, FontSize=size, FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal, Foreground=color??Ink, TextWrapping=TextWrapping.Wrap, VerticalAlignment=VerticalAlignment.Center };
    private static Button Btn(string label, Action action)
    {
        string? icon=label.StartsWith("追加")?"add":label.StartsWith("削除")?"trash":label.Contains("保存")?"save":label=="取消"||label=="閉じる"?"close":label.StartsWith("編集")?"edit":label.Contains("確定")?"check":label.Contains("集計")?"lesson-count":null;
        var b=WidgetButton(icon==null?(object)label:GlyphText(icon,label),label,action); b.Margin=new Thickness(2); b.Padding=new Thickness(10,5,10,5); b.MinHeight=30;
        return b;
    }
    private static StackPanel Horizontal() => new() { Orientation=Orientation.Horizontal };
    private static void Add(Panel p, params UIElement[] items) { foreach(var x in items) p.Children.Add(x); }
    private static Border Rule() => new() { Height=1, Background=Line, Margin=new Thickness(0,10,0,10) };
    private static Border Badge(string title, string hex)
    {
        var color=(Color)ColorConverter.ConvertFromString(hex);
        double Linear(byte b) { var x=b/255.0; return x<=0.04045?x/12.92:Math.Pow((x+0.055)/1.055,2.4); }
        double l=0.2126*Linear(color.R)+0.7152*Linear(color.G)+0.0722*Linear(color.B);
        var fg=l>0.179?Brushes.Black:Brushes.White;
        return new Border { Background=new SolidColorBrush(color), CornerRadius=new CornerRadius(4), Padding=new Thickness(6,2,6,2), Margin=new Thickness(0,1,4,1), Child=Text(title,12,true,fg) };
    }
    public DeskWindow(LocalStore store, SchoolData data, bool demo)
    {
        this.store=store; this.data=data; this.demo=demo;
        Title="KOMU DESK "+UpdateInstall.Current.ToString(3)+(demo?" · デモ":ValidationProfile.Isolated?" · M20検収専用":ValidationProfile.TestProfile?" · 試験":"");
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        FontFamily=new FontFamily("Yu Gothic UI, Meiryo, Segoe UI");
        Background=Paper; Foreground=Ink; MinWidth=280; MinHeight=260;
        Width=Math.Clamp(data.Display.Width,280,800); Height=Math.Clamp(data.Display.Height,260,1000);
        Topmost=data.Display.Topmost;
        var work=SystemParameters.WorkArea;
        WindowStartupLocation=WindowStartupLocation.Manual;
        Width=Math.Min(Width,work.Width); Height=Math.Min(Height,work.Height);
        Left=data.Display.Left<0?work.Right-Width-12:Math.Clamp(data.Display.Left,work.Left,Math.Max(work.Left,work.Right-Width));
        Top=data.Display.Top<0?work.Top+12:Math.Clamp(data.Display.Top,work.Top,Math.Max(work.Top,work.Bottom-Height));
        BuildWidget();
        if(data.Display.Mini)Height=260;
        timer.Tick+=(_,_)=>Tick(); timer.Start();
        Closing+=OnClosing; Closed+=(_,_)=>DisposeTray(); InitFocus(); InitGoogle(); RefreshAutomaticAcademicContext(); InitUpdates(); Render(); Tick(); InitTray();
    }
    private void Error(Exception e) => MessageBox.Show(this, e is InvalidDataException or ArgumentException or InvalidOperationException or FormatException ? e.Message : "処理に失敗しました。元データは維持されています。", "KOMU DESK");
    private bool Commit(SchoolData candidate,bool renderWidget=true,bool syncTasks=false)
    {
        try { candidate.Validate(); GuardYearBoundary(candidate); SchoolMaster.GuardTransition(data,candidate); GuardRosterMaster(candidate); RefreshAutomaticAcademicGoogle(candidate); if(!GuardAttendanceSchedule(candidate))return false; if(!demo) store.Save(candidate); var previous=data; data=candidate; RefreshAutomaticAcademicGoogle(); if(renderWidget)Render(); if(syncTasks)QueueChangedTasks(previous,candidate); return true; }
        catch(Exception e) { Error(e); return false; }
    }
    private void GuardRosterMaster(SchoolData candidate)
    {
        string Shape(SchoolData d)=>System.Text.Json.JsonSerializer.Serialize(new{d.YearFrom,Classes=d.Classes.Select(c=>new{c.Id,c.GradeId}).OrderBy(c=>c.Id)});
        if(Shape(data)==Shape(candidate)||data.YearFrom!=candidate.YearFrom)return;
        RosterCommit.GuardMaster(data,candidate,ReadRoster());
    }
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if(localGoogleBusy){MessageBox.Show(this,"Google予定の同期中です。終了後に閉じてください。");e.Cancel=true;return;}
        if(updateOperation!=null){CancelInlineUpdate();e.Cancel=true;return;}
        if(!ConfirmCalendarDraftClose()){e.Cancel=true;return;}
        timer.Stop(); if(demo||closing){ShutdownFocus();return;}
        var d=data.Clone(); d.Display.Left=Left; d.Display.Top=Top; d.Display.Width=Width; if(!data.Display.Mini)d.Display.Height=Height;
        try { store.Save(d); closing=true; ShutdownFocus(); }
        catch(Exception ex) { Error(ex); e.Cancel=true; timer.Start(); }
    }
    private void ToggleTop() { var d=data.Clone(); d.Display.Topmost=!Topmost; if(Commit(d)) Topmost=d.Display.Topmost; }
    private void ToggleMini() { var d=data.Clone(); if(!d.Display.Mini)d.Display.Height=Height; d.Display.Mini=!d.Display.Mini; if(Commit(d)) Height=d.Display.Mini?260:Math.Min(SystemParameters.WorkArea.Height,Math.Max(540,d.Display.Height)); }
    private void Tick()
    {
        var now=DateTime.Now;
        if(lastToday!=now.Date){if(day.Date==lastToday)day=now.Date;lastToday=now.Date;Render();}
        var minute=new DateTime(now.Year,now.Month,now.Day,now.Hour,now.Minute,0);
        if(renderedMinute!=minute){UpdateWidgetClock(now);var signature=WidgetLessonSignature(now);if(signature!=widgetLessonSignature){if(widgetDatePicker?.IsKeyboardFocusWithin==true||widgetDatePicker?.IsDropDownOpen==true||System.Windows.Input.Mouse.Captured!=null)return;Render();}renderedMinute=minute;}
    }
    private void Render()=>RenderWidget();
    private void Menu()=>OpenManagement();
    private Window Dialog(string title,double width=760,double height=500)
    {
        var work=SystemParameters.WorkArea;
        var w=new Window{Title=title,Owner=dayDetailWindow??management??this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(width,work.Width),Height=Math.Min(height,work.Height),MinWidth=Math.Min(320,work.Width),MinHeight=Math.Min(240,work.Height),
            FontFamily=FontFamily,Background=Paper,Foreground=Ink,Icon=Icon};
        ApplyDeskChrome(w);return w;
    }
    private static DataGridTextColumn Col(string title,string property)=>new()
    { Header=title, Binding=new Binding(property){UpdateSourceTrigger=UpdateSourceTrigger.LostFocus}, Width=new DataGridLength(1,DataGridLengthUnitType.Star) };
    private static DataGridCheckBoxColumn CheckCol(string title,string property)=>new(){Header=title,Binding=new Binding(property),Width=100};
    private static DataGridComboBoxColumn ComboCol(string title,string property,System.Collections.IEnumerable values,string value,string display)=>new()
    { Header=title, ItemsSource=values, SelectedValuePath=value, DisplayMemberPath=display, SelectedValueBinding=new Binding(property), Width=new DataGridLength(1,DataGridLengthUnitType.Star) };
    private void Edit<T>(string title, string hint, Func<SchoolData,List<T>> get, Action<SchoolData,List<T>> set, params DataGridColumn[] columns) where T:class,new()
    {
        var d=data.Clone(); var rows=new ObservableCollection<T>(get(d)); var w=Dialog(title);var initial=System.Text.Json.JsonSerializer.Serialize(rows);
        var p=new DockPanel { Margin=new Thickness(14) };
        var tip=Text(hint,13,false,Muted); tip.Margin=new Thickness(0,0,0,8); DockPanel.SetDock(tip,Dock.Top); p.Children.Add(tip);
        var grid=Table();grid.ItemsSource=rows;grid.CanUserDeleteRows=false;grid.SelectionMode=DataGridSelectionMode.Extended;grid.Margin=new Thickness(0,0,0,8);
        foreach(var c in columns) grid.Columns.Add(c);
        var finish=ProtectDraft(w,()=>{grid.CommitEdit(DataGridEditingUnit.Cell,true);grid.CommitEdit(DataGridEditingUnit.Row,true);return initial!=System.Text.Json.JsonSerializer.Serialize(rows);});
        var bar=new WrapPanel(); DockPanel.SetDock(bar,Dock.Bottom);
        Add(bar,Btn("追加",()=>{rows.Add(new T());grid.ScrollIntoView(rows.Last());}),Btn("削除",()=>{ if(grid.SelectedItems.Count==0||MessageBox.Show(w,"選択行を削除しますか？（保存で確定）","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;foreach(var row in grid.SelectedItems.Cast<T>().ToList()) rows.Remove(row); }),
            Btn("保存",()=>{ if(!grid.CommitEdit(DataGridEditingUnit.Cell,true)||!grid.CommitEdit(DataGridEditingUnit.Row,true)) return; try{set(d,rows.ToList()); if(Commit(d,syncTasks:typeof(T)==typeof(Todo))) finish();}catch(Exception ex){Error(ex);} }),Btn("取消",w.Close));
        p.Children.Add(bar);p.Children.Add(grid);w.Content=p;w.ShowDialog();
    }
    private record Choice(string Id,string Label){public override string ToString()=>Label;}
    private record WeekdayChoice(int? Id,string Label){public override string ToString()=>Label;}
    private static WeekdayChoice[] WeekdayChoices()=>new[]{new WeekdayChoice(null,"指定なし")}.Concat(new[]{"日曜日","月曜日","火曜日","水曜日","木曜日","金曜日","土曜日"}.Select((name,index)=>new WeekdayChoice(index,name))).ToArray();
    private Choice[] GroupChoices()=>data.Groups.Select(g=>new Choice(g.Id,data.GroupName(g.Id))).ToArray();
    private void Grades()=>SchoolMasterSettings();
    private void Classes()=>SchoolMasterSettings();
    private void Subjects()=>Edit<Subject>("科目","科目名を登録します。",d=>d.Subjects,(d,l)=>d.Subjects=l,Col("科目","Name"));
    private void Groups()=>Edit<TeachingGroup>("担当授業","クラスと科目を選択。補足名は任意です。",d=>d.Groups,(d,l)=>d.Groups=l,ComboCol("クラス","ClassId",data.Classes.Select(c=>new Choice(c.Id,(data.Grades.Find(g=>g.Id==c.GradeId)?.Name??"")+" "+c.Name)).ToArray(),"Id","Label"),ComboCol("科目","SubjectId",data.Subjects,"Id","Name"),Col("補足名","Name"));
    private void Bells()=>Edit<Bell>("時程","時刻は HH:mm。時限は重複不可です。",d=>d.Bells,(d,l)=>{foreach(var b in l){b.Start=Agenda.NormalizeTime(b.Start)??b.Start;b.End=Agenda.NormalizeTime(b.End)??b.End;}d.Bells=l;},Col("時限","Number"),Col("開始","Start"),Col("終了","End"),CheckCol("時数算入","Countable"));
    private void ApplyStandardSchedule()
    {
        if(MessageBox.Show(management??this,"通常1〜6限の開始・終了と木曜の自動時程を変更し、考査テンプレートを登録します。既存の個別変更・確定実績は維持します。適用しますか？","時程設定",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{var d=data.Clone();SchedulePresets.Apply(d);Commit(d);}catch{MessageBox.Show(management??this,"現在の時間割・時程と競合しました。既存設定は変更していません。");}
    }
    private void Versions()=>Edit<Timetable>("時間割の版","有効期間は yyyy-MM-dd。既存版と重複しないように設定します。",d=>d.Timetables,(d,l)=>d.Timetables=l,Col("名称","Name"),Col("開始日","From"),Col("終了日","To"));
    private void Events()=>Edit<LocalEvent>("予定","日付 yyyy-MM-dd、時刻 HH:mm（空欄は終日）。",d=>d.Events,(d,l)=>{foreach(var e in l){e.Time=Agenda.NormalizeTime(e.Time)??e.Time;e.EndTime=Agenda.NormalizeTime(e.EndTime)??e.EndTime;var prior=data.Events.Find(old=>old.Id==e.Id);if(prior==null)EventTiming.Register(e,DateTimeOffset.Now,TimeZoneInfo.Local);else{e.ScheduleChanges=new(prior.ScheduleChanges);EventTiming.RecordScheduleChange(prior,e,DateTimeOffset.Now,TimeZoneInfo.Local);}}d.Events=l;},Col("日付","Date"),Col("開始","Time"),Col("終了","EndTime"),Col("予定名","Title"),Col("メモ","Memo"));
    private void Tasks()=>Edit<Todo>("タスク","期限は yyyy-MM-dd または空欄。",d=>d.Tasks,(d,l)=>d.Tasks=l,Col("タスク","Title"),Col("期限","Due"),CheckCol("完了","Done"));
    private void DayChanges()
    {
        var w=Dialog("日別変更",400,220);var p=new StackPanel{Margin=new Thickness(14)};
        Add(p,Btn("一日単位・曜日変更",()=>{w.Close();Edit<DayChange>("日別変更","曜日を指定しない場合は元の曜日。全休を選ぶと休講。",d=>d.Days,(d,l)=>d.Days=l,Col("日付","Date"),CheckCol("全休","Closed"),CheckCol("通常指定","ForceNormalLessons"),ComboCol("曜日","Weekday",WeekdayChoices(),"Id","Label"),Col("理由","Reason"));}),
            Btn("個別の時限変更",()=>{w.Close();Edit<LessonChange>("個別変更","時限ごとの変更内容と授業の種類を選択します。",d=>d.Changes,(d,l)=>d.Changes=l,Col("日付","Date"),Col("時限","Period"),ComboCol("処理","Action",new[]{new Choice("cancel","休講"),new Choice("replace","置換・追加")},"Id","Label"),ComboCol("授業","GroupId",GroupChoices(),"Id","Label"),ComboCol("種別","Kind",new[]{new Choice("normal","通常授業"),new Choice("exam","考査")},"Id","Label"),Col("理由","Reason"));}));
        w.Content=p;w.ShowDialog();
    }
    private void Weekly()
    {
        if(data.Timetables.Count==0){MessageBox.Show(this,"先に時間割の版を登録してください。");return;}
        var w=Dialog("週間時間割",920,530); var p=new DockPanel{Margin=new Thickness(12)};
        var select=new ComboBox{ItemsSource=data.Timetables.Select(t=>new Choice(t.Id,$"{t.Name}  {t.From} ～ {t.To}")).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",Margin=new Thickness(0,0,0,10)};
        DockPanel.SetDock(select,Dock.Top);p.Children.Add(select);
        var panel=new StackPanel(); var footer=Horizontal(); DockPanel.SetDock(footer,Dock.Bottom);p.Children.Add(footer);
        var area=new ScrollViewer{Content=panel,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};p.Children.Add(area);
        var choices=new[]{new Choice("","空き")}.Concat(GroupChoices()).ToArray();
        var boxes=new List<(int day,int period,ComboBox box)>(); string? versionId=null;
        void Build()
        {
            versionId=select.SelectedValue as string;if(versionId==null)return;
            panel.Children.Clear();boxes.Clear();var t=data.Timetables.Single(x=>x.Id==versionId);
            var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(58)});
            for(int i=1;i<=7;i++)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(113)});
            var bells=data.Bells.OrderBy(b=>b.Number).ToArray();
            for(int i=0;i<=bells.Length;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            void Put(UIElement x,int r,int c){Grid.SetRow(x,r);Grid.SetColumn(x,c);grid.Children.Add(x);}
            string[] names={"月","火","水","木","金","土","日"};
            for(int i=0;i<7;i++)Put(Text(names[i],14,true),0,i+1);
            for(int i=0;i<bells.Length;i++)
            {
                int n=bells[i].Number;Put(Text($"{n}限",13),i+1,0);
                for(int j=0;j<7;j++)
                {
                    int weekday=(j+1)%7;
                    var cb=new ComboBox{ItemsSource=choices,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=t.Slots.FirstOrDefault(x=>x.Day==weekday&&x.Period==n)?.GroupId??"",Margin=new Thickness(2),MinHeight=38};
                    boxes.Add((weekday,n,cb));Put(cb,i+1,j+1);
                }
            }
            panel.Children.Add(grid);
        }
        bool restoring=false;
        bool Dirty()
        {
            if(versionId==null)return false;var original=data.Timetables.Single(t=>t.Id==versionId);
            return boxes.Any(x=>(x.box.SelectedValue as string??"")!=(original.Slots.FirstOrDefault(s=>s.Day==x.day&&s.Period==x.period)?.GroupId??""));
        }
        select.SelectionChanged+=(_,_)=>{
            if(restoring)return;
            if(Dirty()&&MessageBox.Show(w,"未保存の時間割変更があります。破棄して版を切り替えますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)
            {restoring=true;select.SelectedValue=versionId;restoring=false;return;}
            Build();
        };select.SelectedValue=data.Timetables.FirstOrDefault(t=>SchoolData.ParseDate(t.From)<=day&&SchoolData.ParseDate(t.To)>=day)?.Id??data.Timetables[0].Id;
        Add(footer,Btn("選択した版を保存",()=>{if(versionId==null)return;var d=data.Clone();d.Timetables.Single(x=>x.Id==versionId).Slots=boxes.Where(x=>(x.box.SelectedValue as string)!="").Select(x=>new Slot{Day=x.day,Period=x.period,GroupId=(string)x.box.SelectedValue}).ToList();if(Commit(d))w.Close();}),Btn("取消",w.Close));
        panel.Children.Add(Text("版を切り替える際は未保存の変更を確認します。",12,false,Muted));w.Content=p;w.ShowDialog();
    }
    private void Year()
    {
        var w=Dialog("年度・表示設定",400,330);var p=new StackPanel{Margin=new Thickness(14)};
        var from=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearFrom)};var to=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearTo)};
        var exam=new CheckBox{Content="考査を授業数に含める",IsChecked=data.CountExams,Margin=new Thickness(0,10,0,0)};
        var free=new CheckBox{Content="空き時間を表示",IsChecked=data.Display.ShowFree};
        Add(p,Text("年度開始 (yyyy-MM-dd)"),from,Text("年度終了"),to,exam,free,Text("時間割の有効期間も年度内に設定してください。",12,false,Muted),
            Btn("保存",()=>{var d=data.Clone();if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime z)return;d.YearFrom=SchoolData.Iso(a);d.YearTo=SchoolData.Iso(z);d.CountExams=exam.IsChecked==true;d.Display.ShowFree=free.IsChecked==true;if(Commit(d))w.Close();}));
        w.Content=PageScroll(p);w.ShowDialog();
    }
    private void LessonDetail(Lesson l)
    {
        var w=Dialog("授業詳細",420,380);var p=new StackPanel{Margin=new Thickness(14)};
        Add(p,Text($"{l.Date}  {l.Period}限  {data.GroupName(l.GroupId)}",18,true),Text($"{l.Start}–{l.End}  {l.State}",13,false,Muted),Text("実施記録・メモ"));
        var previous=data.Actuals.Where(x=>x.GroupId==l.GroupId&&x.Held&&(string.CompareOrdinal(x.Date,l.Date)<0||(x.Date==l.Date&&x.Period<l.Period))&&!string.IsNullOrWhiteSpace(x.Note)).OrderByDescending(x=>x.Date).ThenByDescending(x=>x.Period).FirstOrDefault();
        if(previous!=null)p.Children.Add(Text("前回 "+previous.Date+"："+previous.Note,12,false,Muted));
        var note=new TextBox{Text=l.Note,AcceptsReturn=true,Height=70,TextWrapping=TextWrapping.Wrap};p.Children.Add(note);
        var a=data.Actuals.Find(x=>x.Date==l.Date&&x.Period==l.Period);
        if(a!=null) Add(p,Btn("メモを保存",()=>{var d=data.Clone();d.Actuals.Single(x=>x.Date==l.Date&&x.Period==l.Period).Note=note.Text;if(Commit(d))w.Close();}));
        else if(l.State=="estimated")
        {
            void Confirm(bool held){var d=data.Clone();try{LessonEngine.Confirm(d,l,held,note.Text);if(Commit(d))w.Close();}catch(Exception e){Error(e);}}
            Add(p,Btn("実施済みとして確定",()=>Confirm(true)),Btn("実施しなかったとして確定",()=>Confirm(false)));
        }
        else p.Children.Add(Text("終了時刻を過ぎた授業を確定できます。",12,false,Muted));
        if(l.State is "confirmed" or "estimated" or "remaining")p.Children.Add(Btn("出欠簿を開く",()=>{w.Close();OpenAttendance(l);}));
        w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};w.ShowDialog();
    }
    private void Counts()
    {
        var w=Dialog("授業数集計",840,450);var p=new DockPanel{Margin=new Thickness(14)};
        var bar=Horizontal();DockPanel.SetDock(bar,Dock.Top);
        var start=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearFrom)};var end=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearTo)};
        var summary=Text("",12,false,Muted);DockPanel.SetDock(summary,Dock.Bottom);
        var grid=Table();grid.IsReadOnly=true;
        foreach(var (label,key) in new[]{("担当授業","Name"),("確定","Confirmed"),("推定","Estimated"),("残予定","Remaining"),("見込み","Forecast"),("休講","Cancelled"),("要確認","Unresolved")})grid.Columns.Add(Col(label,key));
        void Refresh(){try{if(start.SelectedDate==null||end.SelectedDate==null)return;var a=start.SelectedDate.Value;var b=end.SelectedDate.Value;var now=DateTime.Now;var counts=LessonEngine.Count(data,a,b,now);grid.ItemsSource=counts.Select(c=>new{Name=data.GroupName(c.GroupId),c.Confirmed,c.Estimated,c.Remaining,c.Forecast,c.Cancelled,c.Unresolved}).ToList();int missing=0;for(var d=a;d<=b;d=d.AddDays(1))if(!LessonEngine.Day(data,d,now).Configured)missing++;summary.Text=$"考査 {(data.CountExams?"含む":"除く")} / 未設定日 {missing}日 / 推定は未確定";}catch(Exception e){Error(e);}}
        Add(bar,Text("期間 "),start,Text(" ～ "),end,Btn("集計",Refresh));Add(p,bar,summary,grid);w.Content=p;Refresh();w.ShowDialog();
    }
    private void ImportExcel()
    {
        if(demo){MessageBox.Show(this,"通常起動時に利用できます。デモには取り込みません。");return;}
        if(!LegacyImport.IsEmpty(data)){MessageBox.Show(this,"初期移行専用です。既存データがあるため上書きしません。別の初期データへの移行は後続版で対応します。");return;}
        var dlg=new OpenFileDialog{Filter="Excel (*.xlsx)|*.xlsx",CheckFileExists=true,Multiselect=false};
        if(dlg.ShowDialog(this)!=true)return;
        var w=Dialog("Excel初期取り込み",590,500);var p=new StackPanel{Margin=new Thickness(14)};
        var grade=new TextBox{Text="未分類"};var exam=new CheckBox{Content="考査を授業数に含める",IsChecked=true,Margin=new Thickness(0,6,0,6)};
        var preview=Text("まだ読み込んでいません。",13,false,Muted);ImportPlan? plan=null;
        var apply=Btn("確認して取り込む",()=>{if(plan==null||!LegacyImport.IsEmpty(data))return; if(MessageBox.Show(w,"表示した予定・時間割をローカルに登録します。元Excelは変更せず、名列は読み込みません。よろしいですか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;plan.Data.Display=data.Display;if(Commit(plan.Data)){day=SchoolData.ParseDate(plan.Data.Timetables[0].From);Render();w.Close();}});apply.IsEnabled=false;
        void Invalidate(){plan=null;apply.IsEnabled=false;preview.Text="設定が変わりました。再プレビューしてください。";}
        grade.TextChanged+=(_,_)=>Invalidate();exam.Checked+=(_,_)=>Invalidate();exam.Unchecked+=(_,_)=>Invalidate();
        Add(p,Text("授業数管理Excelの既定形式（3シートのみ）",16,true),Text("仮の学年名"),grade,exam,
            Btn("読み込み・プレビュー",()=>{try{plan=LegacyImport.Prepare(dlg.FileName,grade.Text,exam.IsChecked==true);var t=plan.Data.Timetables[0];var counts=LessonEngine.Count(plan.Data,SchoolData.ParseDate(t.From),SchoolData.ParseDate(t.To),SchoolData.ParseDate(t.To).AddDays(1));preview.Text=$"対象期間：{t.From} ～ {t.To}\n日別表 {plan.DailyRows}日 / 年間予定 {plan.EventRows}件 / 担当授業 {plan.GroupCount}件 / 考査 {plan.ExamDays}日\n元の保存値 {plan.TotalCached} / 自動判定前の再計算 {plan.TotalRecalculated}（一致） / 現在の判定込み {counts.Sum(c=>c.Forecast)}\n"+string.Join("\n",counts.Select(c=>plan.Data.GroupName(c.GroupId)+"  "+c.Forecast+"回"))+"\n\n"+string.Join("\n",plan.Warnings);apply.IsEnabled=true;}catch(Exception e){plan=null;apply.IsEnabled=false;Error(e);}}),preview,apply,Btn("取消",w.Close));
        w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};w.ShowDialog();
    }
    private void Backup()
    {
        if(demo){MessageBox.Show(this,"デモモードでは保存しません。");return;}
        var dlg=new SaveFileDialog{Filter="KOMU DESK JSON (*.json)|*.json",FileName="komu-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json",OverwritePrompt=true};
        if(dlg.ShowDialog(this)!=true)return;
        try{store.Backup(data,dlg.FileName);MessageBox.Show(this,"バックアップを作成しました。");}catch(Exception e){Error(e);}
    }
}
