using System.Windows.Automation;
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
        string? icon=label.StartsWith("追加")?"add":label.StartsWith("削除")?"trash":label.Contains("保存")?"save":label=="キャンセル"||label=="閉じる"?"close":label.StartsWith("編集")?"edit":label.Contains("確定")?"check":label.Contains("集計")?"lesson-count":null;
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
        if(data.Display.Mini)Height=MiniHeight;
        RestorePlacement();
        BuildWidget();
        timer.Tick+=(_,_)=>Tick(); timer.Start();
        Closing+=OnClosing; Closed+=(_,_)=>{WatchDisplays(false);DisposeTray();}; InitFocus(); InitGoogle(); RefreshAutomaticAcademicContext(); InitUpdates(); Render(); Tick(); InitTray(); WatchDisplays(true);
    }
    private void Error(Exception e) => MessageBox.Show(Front(), e is InvalidDataException or ArgumentException or InvalidOperationException or FormatException ? e.Message : e is IOException or UnauthorizedAccessException ? "ファイルを読み書きできませんでした。Excelなどで開いたままになっていないか、保存先の空き容量を確認してください。元データは維持されています。" : "処理に失敗しました。元データは維持されています。", "KOMU DESK");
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
        if(localGoogleBusy){MessageBox.Show(Front(),"Google予定の同期中です。終了後に閉じてください。");e.Cancel=true;return;}
        if(updateOperation!=null){CancelInlineUpdate();e.Cancel=true;return;}
        if(!ConfirmCalendarDraftClose()){e.Cancel=true;return;}
        timer.Stop(); if(demo||closing){ShutdownFocus();return;}
        var d=data.Clone(); CapturePlacement(d.Display);
        try { store.Save(d); closing=true; ShutdownFocus(); }
        catch(Exception ex) { Error(ex); e.Cancel=true; timer.Start(); }
    }
    private void ToggleTop() { var d=data.Clone(); d.Display.Topmost=!Topmost; if(Commit(d)) Topmost=d.Display.Topmost; }
    internal void ToggleMini() { var d=data.Clone(); if(!d.Display.Mini)d.Display.Height=Height; d.Display.Mini=!d.Display.Mini; if(Commit(d)){if(!d.Display.Mini)Height=Math.Min(SystemParameters.WorkArea.Height,Math.Max(540,d.Display.Height));UpdateLayout();KeepOnScreen();} }
    private void Tick()
    {
        var now=Clock();
        if(lastToday!=now.Date){if(day.Date==lastToday)day=now.Date;lastToday=now.Date;Render();}
        var minute=new DateTime(now.Year,now.Month,now.Day,now.Hour,now.Minute,0);
        if(renderedMinute!=minute){if(deleted!=null&&!CanUndoDelete()){deleted=null;ShowUndo();}UpdateWidgetClock(now);var signature=WidgetLessonSignature(now);if(signature!=widgetLessonSignature){if(System.Windows.Input.Mouse.Captured!=null)return;Render();}renderedMinute=minute;}
    }
    private void Render()=>RenderWidget();
    private void Menu()=>OpenManagement();
    private Window Dialog(string title,double width=760,double height=500,bool escape=true)
    {
        var owner=Front();if(owner.IsVisible&&owner.WindowState==WindowState.Minimized)owner.WindowState=WindowState.Normal;var work=RoomFor(owner);
        var w=new Window{Title=title,Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(width,work.Width),Height=Math.Min(height,work.Height),MinWidth=Math.Min(320,work.Width),MinHeight=Math.Min(240,work.Height),
            FontFamily=FontFamily,Background=Paper,Foreground=Ink,Icon=Icon};
        ApplyDeskChrome(w);TrackDialog(w);if(escape)CloseOnEscape(w); // step-by-step and sheet windows close only by their buttons
        return w;
    }
    private static DataGridTextColumn Col(string title,string property)=>new()
    { Header=title, Binding=new Binding(property){UpdateSourceTrigger=UpdateSourceTrigger.LostFocus}, Width=new DataGridLength(1,DataGridLengthUnitType.Star), MinWidth=64, ElementStyle=CellText(false) };
    // Same inset as the column header, so values sit under their titles.
    private static Style CellText(bool wrap){var s=new Style(typeof(TextBlock));s.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(9,4,9,4)));s.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center));if(wrap)s.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));return s;}
    // One click ticks the box; the stock column needs a click to select the cell first.
    private static DataGridTemplateColumn CheckCol(string title,string property,string? enabled=null)
    {
        var box=new FrameworkElementFactory(typeof(CheckBox));box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,new Binding(property){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        if(enabled!=null)box.SetBinding(UIElement.IsEnabledProperty,new Binding(enabled));
        box.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);box.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);box.SetValue(AutomationProperties.NameProperty,title);
        return new(){Header=title,Width=100,SortMemberPath=property,CellTemplate=new DataTemplate{VisualTree=box}};
    }
    private sealed class IsoDate:IValueConverter
    {
        public object? Convert(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>DateTime.TryParseExact(value as string,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var d)?d:null;
        public object ConvertBack(object? value,Type target,object parameter,System.Globalization.CultureInfo culture)=>value is DateTime d?SchoolData.Iso(d):"";
    }
    private static DataGridTemplateColumn DateCol(string title,string property,Action? changed=null)
    {
        var picker=new FrameworkElementFactory(typeof(DatePicker));picker.SetBinding(DatePicker.SelectedDateProperty,new Binding(property){Converter=new IsoDate(),Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        if(changed!=null)picker.AddHandler(DatePicker.SelectedDateChangedEvent,new EventHandler<SelectionChangedEventArgs>((_,_)=>changed()));picker.SetValue(FrameworkElement.MarginProperty,new Thickness(3));picker.SetValue(AutomationProperties.NameProperty,title);
        return new(){Header=title,Width=150,SortMemberPath=property,CellTemplate=new DataTemplate{VisualTree=picker}};
    }
    private sealed record Swatch(string Id,string Label){public override string ToString()=>Label;}
    private static readonly Swatch[] Swatches=[new("#DDE5EF","青"),new("#D6EAEE","水色"),new("#D9E8D8","緑"),new("#E6EBCB","黄緑"),new("#F5EBC4","黄"),new("#E9DFCF","茶"),new("#F6DFCB","橙"),new("#EAD9D9","赤"),new("#F3DCE6","桃"),new("#E4DDED","紫"),new("#E5E5E5","灰"),new("#FFFFFF","白")];
    private sealed class SwatchList:IValueConverter
    {
        // A colour typed in an earlier version stays selectable.
        public object Convert(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>value is string id&&Swatches.All(x=>x.Id!=id)?Swatches.Prepend(new(id,"いまの色")).ToArray():Swatches;
        public object ConvertBack(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>Binding.DoNothing;
    }
    private sealed class SwatchBrush:IValueConverter
    {
        public object Convert(object value,Type target,object parameter,System.Globalization.CultureInfo culture){try{return BrushOf((string)value);}catch{return White;}}
        public object ConvertBack(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>Binding.DoNothing;
    }
    private static DataGridTemplateColumn ColorCol(string title,string property)
    {
        var chip=new FrameworkElementFactory(typeof(Border));chip.SetBinding(Border.BackgroundProperty,new Binding("Id"){Converter=new SwatchBrush()});chip.SetValue(Border.BorderBrushProperty,Muted);chip.SetValue(Border.BorderThicknessProperty,new Thickness(1));chip.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));chip.SetValue(FrameworkElement.WidthProperty,18.0);chip.SetValue(FrameworkElement.HeightProperty,18.0);chip.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,6,0));
        var name=new FrameworkElementFactory(typeof(TextBlock));name.SetBinding(TextBlock.TextProperty,new Binding("Label"));name.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        var line=new FrameworkElementFactory(typeof(StackPanel));line.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);line.AppendChild(chip);line.AppendChild(name);
        var box=new FrameworkElementFactory(typeof(ComboBox));box.SetValue(ItemsControl.ItemTemplateProperty,new DataTemplate{VisualTree=line});box.SetValue(System.Windows.Controls.Primitives.Selector.SelectedValuePathProperty,"Id");
        box.SetBinding(ItemsControl.ItemsSourceProperty,new Binding(property){Converter=new SwatchList(),Mode=BindingMode.OneWay});box.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty,new Binding(property){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        box.SetValue(FrameworkElement.MarginProperty,new Thickness(3));box.SetValue(AutomationProperties.NameProperty,title);
        return new(){Header=title,Width=128,SortMemberPath=property,CellTemplate=new DataTemplate{VisualTree=box}};
    }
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
        var bar=new WrapPanel(); DockPanel.SetDock(bar,Dock.Bottom);var problem=Text("",13,true,LateTone.Accent);problem.Visibility=Visibility.Collapsed;problem.Margin=new Thickness(3,0,0,8);AutomationProperties.SetName(problem,"確認が必要な行");DockPanel.SetDock(problem,Dock.Bottom);
        // The row that stops the save: without it, the rest could be saved.
        (T,string)? Problem()
        {
            string? Reason(IEnumerable<T> list){try{var trial=data.Clone();set(trial,System.Text.Json.JsonSerializer.Deserialize<List<T>>(System.Text.Json.JsonSerializer.Serialize(list))!);trial.Validate();return null;}catch(Exception e) when(e is InvalidDataException or ArgumentException or InvalidOperationException or FormatException){return e.Message;}}
            var all=rows.ToList();if(Reason(all) is not string reason)return null;
            if(Reason(Array.Empty<T>())!=null)
            {
                for(int i=all.Count-1;i>=0&&all.Count<=60;i--)if(Reason(all.Where((_,n)=>n!=i))==null)return (all[i],reason);
                return null;
            }
            int good=0,bad=all.Count;while(bad-good>1){int middle=(good+bad)/2;if(Reason(all.Take(middle))==null)good=middle;else bad=middle;}
            return (all[bad-1],Reason(all.Take(bad))??reason);
        }
        // The new row is ready to type into.
        void AddRow()
        {
            var row=new T();rows.Add(row);grid.SelectedItem=row;grid.ScrollIntoView(row);grid.UpdateLayout();
            grid.CurrentCell=new DataGridCellInfo(row,grid.Columns[0]);grid.Focus();grid.BeginEdit();
        }
        Add(bar,Btn("追加",()=>{AddRow();}),Btn("削除",()=>{ if(grid.SelectedItems.Count==0||MessageBox.Show(w,"選択行を削除しますか？（保存で確定）","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;foreach(var row in grid.SelectedItems.Cast<T>().ToList()) rows.Remove(row); }),
            Btn("保存",()=>{ if(!grid.CommitEdit(DataGridEditingUnit.Cell,true)||!grid.CommitEdit(DataGridEditingUnit.Row,true)) return; if(Problem() is (T wrong,string reason)){grid.SelectedItem=wrong;grid.ScrollIntoView(wrong);problem.Text=(grid.Items.IndexOf(wrong)+1)+"行目："+reason;problem.Visibility=Visibility.Visible;return;} problem.Visibility=Visibility.Collapsed;try{set(d,rows.ToList()); if(Commit(d,syncTasks:typeof(T)==typeof(Todo))) finish();}catch(Exception ex){Error(ex);} }),Btn("キャンセル",w.Close));
        p.Children.Add(bar);p.Children.Add(problem);p.Children.Add(grid);w.Content=p;w.ShowDialog();
    }
    private record Choice(string Id,string Label){public override string ToString()=>Label;}
    private record WeekdayChoice(int? Id,string Label){public override string ToString()=>Label;}
    private static WeekdayChoice[] WeekdayChoices()=>new[]{new WeekdayChoice(null,"指定なし")}.Concat(new[]{"日曜日","月曜日","火曜日","水曜日","木曜日","金曜日","土曜日"}.Select((name,index)=>new WeekdayChoice(index,name))).ToArray();
    private Choice[] GroupChoices()=>data.Groups.Select(g=>new Choice(g.Id,data.GroupName(g.Id))).ToArray();
    private void Grades()=>SchoolMasterSettings();
    private void Classes()=>SchoolMasterSettings();
    private void Subjects()=>Edit<Subject>("科目","科目名を登録します。",d=>d.Subjects,(d,l)=>d.Subjects=l,Col("科目","Name"));
    private void Groups()=>Edit<TeachingGroup>("担当授業","クラスと科目を選択。補足名は任意です。",d=>d.Groups,(d,l)=>d.Groups=l,ComboCol("クラス","ClassId",data.Classes.Select(c=>new Choice(c.Id,(data.Grades.Find(g=>g.Id==c.GradeId)?.Name??"")+" "+c.Name)).ToArray(),"Id","Label"),ComboCol("科目","SubjectId",data.Subjects,"Id","Name"),Col("補足名","Name"));
    private void Bells()=>Edit<Bell>("時程","時刻は 8:40 のように入力します。同じ時限は1つだけ登録できます。",d=>d.Bells,(d,l)=>{foreach(var b in l){b.Start=Agenda.ReadTime(b.Start)??b.Start;b.End=Agenda.ReadTime(b.End)??b.End;}d.Bells=l;},Col("時限","Number"),Col("開始","Start"),Col("終了","End"),CheckCol("授業数に入れる","Countable"));
    private void ApplyStandardSchedule()
    {
        if(MessageBox.Show(Front(),"通常1〜6限の開始・終了と木曜の自動時程を変更し、考査テンプレートを登録します。既存の個別変更・実施済みの授業は維持します。適用しますか？","時程設定",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{var d=data.Clone();SchedulePresets.Apply(d);Commit(d);}catch{MessageBox.Show(Front(),"現在の時間割・時程と競合しました。既存設定は変更していません。");}
    }
    private void Versions()=>Edit<Timetable>("時間割の版","使う期間が重ならないように設定します。",d=>d.Timetables,(d,l)=>d.Timetables=l,Col("名称","Name"),DateCol("開始日","From"),DateCol("終了日","To"));
    private void Events()=>Edit<LocalEvent>("予定の一括編集","時刻を空にすると終日になります。時刻は 9:30 のように入力します。",d=>d.Events,(d,l)=>{foreach(var e in l){e.Time=Agenda.ReadTime(e.Time)??e.Time;e.EndTime=Agenda.ReadTime(e.EndTime)??e.EndTime;var prior=data.Events.Find(old=>old.Id==e.Id);if(prior==null)EventTiming.Register(e,DateTimeOffset.Now,TimeZoneInfo.Local);else{e.ScheduleChanges=new(prior.ScheduleChanges);EventTiming.RecordScheduleChange(prior,e,DateTimeOffset.Now,TimeZoneInfo.Local);}}d.Events=l;},DateCol("日付","Date"),Col("開始","Time"),Col("終了","EndTime"),Col("予定名","Title"),Col("メモ","Memo"));
    private void Tasks()=>Edit<Todo>("タスクの一括編集","期限がないタスクは、期限を空にします。",d=>d.Tasks,(d,l)=>d.Tasks=l,Col("タスク","Title"),DateCol("期限","Due"),CheckCol("完了","Done"));
    private void DayChanges()
    {
        var w=Dialog("これまでの変更",400,220);var p=new StackPanel{Margin=new Thickness(14)};
        Add(p,Btn("1日の変更",()=>{w.Close();Edit<DayChange>("1日の変更","まとめて見直すための一覧です。1日ずつ変えるときは「1日だけ変更」を使います。",d=>d.Days,(d,l)=>d.Days=l,DateCol("日付","Date"),CheckCol("授業なし","Closed"),CheckCol("考査中も授業","ForceNormalLessons"),ComboCol("時間割の曜日","Weekday",WeekdayChoices(),"Id","Label"),Col("理由","Reason"));}),
            Btn("時限の変更",()=>{w.Close();Edit<LessonChange>("時限の変更","まとめて見直すための一覧です。",d=>d.Changes,(d,l)=>d.Changes=l,DateCol("日付","Date"),Col("時限","Period"),ComboCol("変更","Action",new[]{new Choice("cancel","休講"),new Choice("replace","ほかの授業")},"Id","Label"),ComboCol("授業","GroupId",GroupChoices(),"Id","Label"),ComboCol("種別","Kind",new[]{new Choice("normal","通常授業"),new Choice("exam","考査")},"Id","Label"),Col("理由","Reason"));}));
        w.Content=p;w.ShowDialog();
    }
    private void Year()
    {
        var w=Dialog("年度・表示設定",400,330);var p=new StackPanel{Margin=new Thickness(14)};
        var from=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearFrom)};var to=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearTo)};
        var exam=new CheckBox{Content="考査を授業数に含める",IsChecked=data.CountExams,Margin=new Thickness(0,10,0,0)};
        var free=new CheckBox{Content="空き時間を表示",IsChecked=data.Display.ShowFree};
        var done=ProtectFields(w);
        void Save(){var d=data.Clone();if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime z)return;d.YearFrom=SchoolData.Iso(a);d.YearTo=SchoolData.Iso(z);d.CountExams=exam.IsChecked==true;d.Display.ShowFree=free.IsChecked==true;if(Commit(d))done();}
        SubmitOnEnter(p,Save);
        Add(p,Text("年度の開始日"),from,Text("年度の終了日"),to,exam,free,Text("時間割の有効期間も年度内に設定してください。",12,false,Muted),
            Primary("save","保存",Save),Btn("キャンセル",w.Close));
        w.Content=PageScroll(p);w.ShowDialog();
    }
    private void ImportExcel()
    {
        if(demo){MessageBox.Show(Front(),"通常起動時に利用できます。デモには取り込みません。");return;}
        if(!LegacyImport.IsEmpty(data)){MessageBox.Show(Front(),"初期移行専用です。既存データがあるため上書きしません。別の初期データへの移行は後続版で対応します。");return;}
        var dlg=new OpenFileDialog{Filter="Excel (*.xlsx)|*.xlsx",CheckFileExists=true,Multiselect=false};
        if(dlg.ShowDialog(Front())!=true)return;
        var w=Dialog("Excel初期取り込み",590,500);var p=new StackPanel{Margin=new Thickness(14)};
        var grade=new TextBox{Text="未分類"};var exam=new CheckBox{Content="考査を授業数に含める",IsChecked=true,Margin=new Thickness(0,6,0,6)};
        var preview=Text("まだ読み込んでいません。",13,false,Muted);ImportPlan? plan=null;
        var apply=Btn("確認して取り込む",()=>{if(plan==null||!LegacyImport.IsEmpty(data))return; if(MessageBox.Show(w,"表示した予定・時間割をこのPCに登録します。元Excelは変更せず、名列は読み込みません。よろしいですか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;plan.Data.Display=data.Display;if(Commit(plan.Data)){day=SchoolData.ParseDate(plan.Data.Timetables[0].From);Render();w.Close();}});apply.IsEnabled=false;
        void Invalidate(){plan=null;apply.IsEnabled=false;preview.Text="設定が変わりました。再プレビューしてください。";}
        grade.TextChanged+=(_,_)=>Invalidate();exam.Checked+=(_,_)=>Invalidate();exam.Unchecked+=(_,_)=>Invalidate();
        Add(p,Text("授業数管理Excelの既定形式（3シートのみ）",16,true),Text("仮の学年名"),grade,exam,
            Btn("読み込み・プレビュー",()=>{try{plan=LegacyImport.Prepare(dlg.FileName,grade.Text,exam.IsChecked==true);var t=plan.Data.Timetables[0];var counts=LessonEngine.Count(plan.Data,SchoolData.ParseDate(t.From),SchoolData.ParseDate(t.To),SchoolData.ParseDate(t.To).AddDays(1));preview.Text=$"対象期間：{t.From} ～ {t.To}\n日別表 {plan.DailyRows}日 / 年間予定 {plan.EventRows}件 / 担当授業 {plan.GroupCount}件 / 考査 {plan.ExamDays}日\n元の保存値 {plan.TotalCached} / 自動判定前の再計算 {plan.TotalRecalculated}（一致） / 現在の判定込み {counts.Sum(c=>c.Forecast)}\n"+string.Join("\n",counts.Select(c=>plan.Data.GroupName(c.GroupId)+"  "+c.Forecast+"回"))+"\n\n"+string.Join("\n",plan.Warnings);apply.IsEnabled=true;}catch(Exception e){plan=null;apply.IsEnabled=false;Error(e);}}),preview,apply,Btn("キャンセル",w.Close));
        w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};w.ShowDialog();
    }
    // Copies and exported sheets never replace a file, so a name that is taken is asked again.
    private static string? NewFile(Window owner,string filter,string name)
    {
        while(true)
        {
            var dlg=new SaveFileDialog{Filter=filter,FileName=name,OverwritePrompt=false};if(dlg.ShowDialog(owner)!=true)return null;
            if(!File.Exists(dlg.FileName))return dlg.FileName;
            MessageBox.Show(owner,"同じ名前のファイルがあります。別の名前を付けてください。","KOMU DESK");name=Path.GetFileName(dlg.FileName);
        }
    }
    private void Backup()
    {
        if(demo){MessageBox.Show(Front(),"デモモードでは保存しません。");return;}
        if(NewFile(Front(),"KOMU DESK JSON (*.json)|*.json","komu-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json") is not string path)return;
        try{store.Backup(data,path);MessageBox.Show(Front(),"バックアップを作成しました。");}catch(Exception e){Error(e);}
    }
}
