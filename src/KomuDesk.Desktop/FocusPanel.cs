using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private FocusBook focusBook=new();
    private Window? focusWindow;
    private readonly DispatcherTimer focusTicker=new(){Interval=TimeSpan.FromSeconds(1)};
    private bool focusRunning,focusShutdown,focusStorageBlocked;
    private long focusStamp,focusCheckpoint;
    private string focusError="";
    private TextBlock? focusHeading,focusNumber,focusDetail,focusNext,focusOverall,focusStatus;
    private ProgressBar? focusProgress;
    private Button? focusPause,focusDone,focusMore,focusSwitch,focusArchive,focusReturn;
    private string FocusPath=>Path.Combine(Path.GetDirectoryName(store.PathOnDisk)!,"focus-timers.json");
    private void InitFocus()
    {
        if(!demo)try{focusBook=FocusStore.Load(FocusPath);}catch{focusStorageBlocked=true;focusError="保存記録を読み込めません。元ファイルを保護するため保存を停止しました。";}
        focusTicker.Tick+=(_,_)=>{SyncFocus();if(focusRunning&&Stopwatch.GetElapsedTime(focusCheckpoint).TotalSeconds>=15){SaveFocus();focusCheckpoint=Stopwatch.GetTimestamp();}RefreshFocus();};
    }
    private bool SaveFocus()
    {
        if(demo)return true;
        if(focusStorageBlocked)return false;
        try{FocusStore.Save(FocusPath,focusBook);focusError="";return true;}
        catch{focusError="記録を保存できません。現在の計測は保持しています。";return false;}
    }
    private void SyncFocus()
    {
        if(!focusRunning)return;
        long stamp=Stopwatch.GetTimestamp();
        if(focusBook.Active?.Current!=null)focusBook.Active.Accrue(Stopwatch.GetElapsedTime(focusStamp,stamp).TotalSeconds);
        else focusRunning=false;
        focusStamp=stamp;
    }
    private void SetFocusRunning(bool running)
    {
        SyncFocus();focusRunning=running&&focusBook.Active?.Current!=null;focusStamp=focusCheckpoint=Stopwatch.GetTimestamp();SaveFocus();RefreshFocus();UpdateFocusTicker();
    }
    private void UpdateFocusTicker()=>focusTicker.IsEnabled=!focusShutdown&&(focusRunning||focusWindow?.IsVisible==true);
    private void CaptureFocusPosition()
    {
        if(focusWindow==null)return;
        if(focusWindow.WindowState==WindowState.Normal){focusBook.Left=focusWindow.Left;focusBook.Top=focusWindow.Top;}
        focusBook.Pinned=focusWindow.Topmost;
    }
    private void ShutdownFocus()
    {
        SyncFocus();focusRunning=false;focusShutdown=true;focusTicker.Stop();CaptureFocusPosition();SaveFocus();
        if(focusWindow!=null){focusWindow.Close();focusWindow=null;}
    }
    private Window MakeFocusWindow()
    {
        var work=SystemParameters.WorkArea;
        var w=new Window{Title="タイマー",Width=Math.Min(focusBook.Compact?240:350,work.Width),SizeToContent=SizeToContent.Height,MaxHeight=work.Height,MinWidth=210,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Topmost=focusBook.Pinned,ShowInTaskbar=false,Background=Paper,Foreground=Ink,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
        w.Left=Math.Clamp(focusBook.Left??work.Right-w.Width-20,work.Left,Math.Max(work.Left,work.Right-w.Width));
        w.Top=Math.Clamp(focusBook.Top??work.Top+40,work.Top,Math.Max(work.Top,work.Bottom-220));
        w.Closing+=(_,e)=>{if(focusShutdown)return;e.Cancel=true;CaptureFocusPosition();SyncFocus();SaveFocus();w.Hide();UpdateFocusTicker();};
        return w;
    }
    private void OpenFocus()
    {
        if(focusWindow==null){focusWindow=MakeFocusWindow();BuildFocusFloating();}
        if(!focusWindow.IsVisible)focusWindow.Show();
        focusWindow.Activate();RefreshFocus();UpdateFocusTicker();
    }
    private void OpenFocusForTask(string id,bool reverse)
    {
        var task=data.Tasks.FirstOrDefault(t=>t.Id==id);if(task==null)return;
        OpenFocus();ShowFocusSetup(reverse?"reverse":"elapsed",task.Title,id);
    }
    private void OpenFocusForRow(AgendaRow row)
    {
        if(row.StartMinute is not int m)return;
        // The calendar row already represents the local day and local start minute.
        var local=row.Day.Date.AddMinutes(m);OpenFocus();ShowFocusSetup("deadline",row.Title,"",local);
    }
    private void OpenFocusForNextLesson()
    {
        var now=DateTime.Now;
        var lesson=LessonEngine.Day(data,now.Date,now).Lessons.FirstOrDefault(l=>l.State=="remaining"&&l.Start!=""&&now.Date.Add(SchoolData.ParseTime(l.Start))>now);
        if(lesson==null){OpenFocus();return;}
        OpenFocus();ShowFocusSetup("deadline",data.GroupName(lesson.GroupId),"",now.Date.Add(SchoolData.ParseTime(lesson.Start)));
    }
    private void BuildFocusFloating()
    {
        var w=focusWindow!;var root=new StackPanel{Margin=new Thickness(10)};
        var header=new DockPanel();var tools=Horizontal();DockPanel.SetDock(tools,Dock.Right);
        var pin=Tool(focusBook.Pinned?"pin":"pin-off","最前面を切替",()=>{focusBook.Pinned=!focusBook.Pinned;w.Topmost=focusBook.Pinned;CaptureFocusPosition();SaveFocus();BuildFocusFloating();},false);
        Add(tools,pin,Tool(focusBook.Compact?"expand":"compact","表示サイズを切替",()=>{focusBook.Compact=!focusBook.Compact;w.Width=focusBook.Compact?240:350;CaptureFocusPosition();SaveFocus();BuildFocusFloating();},false),Tool("settings","タイマー設定",()=>ShowFocusSetup(),false));
        header.Children.Add(tools);header.Children.Add(Text("タイマー",12,true,Muted));root.Children.Add(header);
        var card=new StackPanel();
        focusHeading=Text("",14,true);focusHeading.TextAlignment=TextAlignment.Center;focusHeading.MaxHeight=46;
        focusNumber=Text("00:00",focusBook.Compact?36:46,true);focusNumber.FontFamily=new FontFamily("Consolas, Segoe UI");focusNumber.TextAlignment=TextAlignment.Center;
        focusDetail=Text("",11,false,Muted);focusDetail.TextAlignment=TextAlignment.Center;
        focusProgress=new ProgressBar{Height=5,Minimum=0,Maximum=100,Foreground=Ink,Margin=new Thickness(0,6,0,5)};
        focusOverall=Text("",11,false,Muted);focusNext=Text("",11,false,Muted);
        focusStatus=Text("",11,false,Muted);focusStatus.TextAlignment=TextAlignment.Center;
        Add(card,focusHeading,focusNumber,focusDetail,focusProgress,focusStatus);
        if(!focusBook.Compact)Add(card,focusOverall,focusNext);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center};
        focusPause=Tool("play","開始・一時停止",()=>SetFocusRunning(!focusRunning),false);
        focusDone=Tool("check","完了・次の作業",()=>AdvanceFocus(false),false);
        focusMore=Tool("menu","延長・未完了・終了目標",()=>ShowFocusActions(),false);
        focusSwitch=Tool("switch-time","残り時間／経過時間の切替",()=>{focusBook.CountUp=!focusBook.CountUp;SaveFocus();RefreshFocus();},false);
        Add(actions,focusPause,focusDone,focusSwitch,focusMore);card.Children.Add(actions);
        focusReturn=Tool("restore","未完了の工程へ戻る",()=>{if(focusBook.Active==null)return;focusBook.Active.ReturnDeferred();SetFocusRunning(true);});
        focusArchive=Tool("save","作業記録に保存",()=>ArchiveFocus(true));
        Add(card,focusReturn,focusArchive);root.Children.Add(CardBox(card));
        var foot=new WrapPanel();Add(foot,Tool("add","新規",()=>ShowFocusSetup()),Tool("notebook","記録",ShowFocusHistory));root.Children.Add(foot);w.Content=root;
        RefreshFocus();
    }
    private void RefreshFocus()
    {
        if(focusHeading==null||focusWindow==null)return;
        var s=focusBook.Active;var stage=s?.Current;bool active=stage!=null;var now=DateTimeOffset.Now;
        focusHeading.Text=s==null?"作業を選択":stage?.Title??(s.AllDone?"全工程完了":"未完了の工程があります");
        double seconds=0;
        if(s!=null&&stage!=null)
            seconds=s.Mode=="deadline"?s.DeadlineRemaining(now):s.Mode=="elapsed"||focusBook.CountUp?stage.ElapsedSeconds:s.StageRemaining;
        focusNumber!.Text=FocusSession.Clock(seconds);
        bool over=seconds<0;
        focusNumber.Foreground=over?LateTone.Accent:Ink;
        int index=s==null||stage==null?0:s.Stages.IndexOf(stage)+1;
        focusDetail!.Text=s==null?"新規からタイマーを設定":stage==null?s.Title:s.Mode=="deadline"?$"{s.Deadline!.Value.ToLocalTime():M/d HH:mm} まで":s.Mode=="elapsed"?"経過時間":$"工程 {index}/{s.Stages.Count} · 目標 {stage.TargetMinutes}分";
        if(s?.Mode=="reverse"&&focusBook.CountUp&&active)focusDetail.Text+=" · 経過";
        focusProgress!.Visibility=active&&s!.Mode is "reverse" or "duration"?Visibility.Visible:Visibility.Collapsed;
        focusProgress.Value=stage==null||stage.TargetMinutes==0?0:Math.Clamp(stage.ElapsedSeconds/(stage.TargetMinutes*60)*100,0,100);
        focusStatus!.Text=focusError!=""?focusError:s==null?"":!active?(s.AllDone?"記録を保存できます。":"未完了の工程に戻るか、記録を保存してください。"):s.Mode=="deadline"?(over?"指定時刻を経過しました":focusRunning?"計測中":"指定時刻までの時間は進みます"):!focusRunning?"一時停止中":s.Mode is "reverse" or "duration"&&s.StageRemaining<=0?"目標時間を経過しました":"計測中";
        focusOverall!.Text=s?.Deadline is DateTimeOffset due?$"終了目標  {due.ToLocalTime():M/d HH:mm}"+(s.Mode=="reverse"?(s.HasUnestimatedWork?"  ·  残作業の見積り要確認":$"  ·  {(s.SpareSeconds(now)<0?"不足":"余裕")} {FocusSession.Clock(Math.Abs(s.SpareSeconds(now)))}"):""):"";
        focusNext!.Text=s?.Mode=="reverse"&&stage!=null?"次  "+(s.Stages.Skip(index).FirstOrDefault(x=>x.State=="pending")?.Title??"なし")+$"  ·  完了 {s.Stages.Count(x=>x.State=="done")}/{s.Stages.Count}":"";
        focusPause!.IsEnabled=active;focusPause.Content=Glyph(focusRunning?"pause":"play");
        focusDone!.IsEnabled=active;
        focusSwitch!.IsEnabled=active&&s!.Mode is "reverse" or "duration";
        focusMore!.IsEnabled=s!=null;focusReturn!.Visibility=s?.HasDeferred==true&&!active?Visibility.Visible:Visibility.Collapsed;
        focusArchive!.Visibility=s!=null&&!active?Visibility.Visible:Visibility.Collapsed;
    }
    private void AdvanceFocus(bool deferred)
    {
        SyncFocus();var s=focusBook.Active;if(s?.Current==null)return;
        if(deferred)s.Defer();else s.Complete();
        if(s.Current==null)focusRunning=false;
        focusStamp=focusCheckpoint=Stopwatch.GetTimestamp();SaveFocus();RefreshFocus();UpdateFocusTicker();
    }
    private void ArchiveFocus(bool promptLink)
    {
        SyncFocus();var s=focusBook.Active;if(s==null)return;
        if(s.Current!=null&&MessageBox.Show(focusWindow!,"途中の作業を記録して終了しますか？","作業記録",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        focusRunning=false;
        if(promptLink&&s.AllDone&&s.TaskId!=""&&data.Tasks.Any(t=>t.Id==s.TaskId&&!t.Done)&&MessageBox.Show(focusWindow!,"元のタスクも完了にしますか？","タスク",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
        {var d=data.Clone();d.Tasks.Single(t=>t.Id==s.TaskId).Done=true;if(Commit(d))refreshManagement?.Invoke();}
        focusBook.Archive(DateTimeOffset.UtcNow);SaveFocus();RefreshFocus();UpdateFocusTicker();
    }
    private void ShowFocusActions()
    {
        if(focusBook.Active is not FocusSession s)return;
        var menu=new ContextMenu();
        if(s.Current!=null&&s.Mode is "reverse" or "duration")MenuAction(menu,"目標時間を5分延長",()=>{SyncFocus();if(s.Extend(5)){SaveFocus();RefreshFocus();}});
        if(s.Mode=="reverse"&&s.Current!=null){MenuAction(menu,"残り作業時間を設定",()=>EditFocusRemaining(s));MenuAction(menu,"未完了のまま次へ",()=>AdvanceFocus(true));}
        if(s.HasDeferred)MenuAction(menu,"未完了の工程に戻る",()=>{SyncFocus();s.ReturnDeferred();SetFocusRunning(true);});
        if(s.Deadline!=null)MenuAction(menu,"終了目標を変更",()=>EditFocusDeadline(s));
        MenuAction(menu,"記録して終了",()=>ArchiveFocus(true));
        menu.PlacementTarget=focusMore;menu.IsOpen=true;
    }
    private Window FocusDialog(string title,double width,double height)
    {
        var work=SystemParameters.WorkArea;
        return new Window{Title=title,Owner=focusWindow,Width=Math.Min(width,work.Width),Height=Math.Min(height,work.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Paper,Foreground=Ink,FontFamily=FontFamily,ShowInTaskbar=false,Topmost=focusWindow?.Topmost==true};
    }
    private static DateTimeOffset ReadFocusDeadline(DatePicker day,ComboBox time)
    {
        if(day.SelectedDate is not DateTime d||Agenda.NormalizeTime(time.Text) is not string value)throw new InvalidDataException("終了日と時刻を指定してください。");
        DateTime local=DateTime.SpecifyKind(d.Date.Add(SchoolData.ParseTime(value)),DateTimeKind.Unspecified);
        if(TimeZoneInfo.Local.IsInvalidTime(local)||TimeZoneInfo.Local.IsAmbiguousTime(local))throw new InvalidDataException("時刻変更に重なる日時です。別の時刻を指定してください。");
        return new DateTimeOffset(local,TimeZoneInfo.Local.GetUtcOffset(local));
    }
    private void EditFocusRemaining(FocusSession s)
    {
        var w=FocusDialog("残り作業時間",340,240);var minutes=new TextBox{Text="5",MaxLength=4};var p=new StackPanel{Margin=new Thickness(14)};Field(p,"これから必要な時間（分）",minutes);var error=Text("",11,false,LateTone.Accent);Add(p,error,Primary("save","再見積り",()=>{SyncFocus();if(!int.TryParse(minutes.Text,out int value)||!s.EstimateRemaining(value)){error.Text="1〜1440分の範囲で、計画の上限内になるよう指定してください。";return;}SaveFocus();RefreshFocus();w.Close();}));w.Content=PageScroll(p);w.ShowDialog();
    }
    private void EditFocusDeadline(FocusSession s)
    {
        var w=FocusDialog("終了目標",340,270);var local=s.Deadline!.Value.ToLocalTime();var day=new DatePicker{SelectedDate=local.Date};var time=TimeField(local.ToString("HH:mm"));var p=new StackPanel{Margin=new Thickness(14)};Field(p,"日付",day);Field(p,"終了時刻",time);var error=Text("",11,false,LateTone.Accent);Add(p,error,Primary("save","変更する",()=>{try{s.Deadline=ReadFocusDeadline(day,time);SaveFocus();RefreshFocus();w.Close();}catch(Exception ex){error.Text=ex.Message;}}));w.Content=PageScroll(p);w.ShowDialog();
    }
    private void ShowFocusSetup(string initial="deadline",string title="",string taskId="",DateTime? target=null)=>CreateFocusSetup(initial,title,taskId,target).ShowDialog();
    private Window CreateFocusSetup(string initial="deadline",string title="",string taskId="",DateTime? target=null)
    {
        var w=FocusDialog("タイマー設定",540,680);
        var mode=new ComboBox{ItemsSource=new[]{"指定時刻まで","指定時間","逆算","時間計測"},SelectedIndex=initial switch{"duration"=>1,"reverse"=>2,"elapsed"=>3,_=>0}};
        var name=new TextBox{Text=title,MaxLength=200};var due=target??DateTime.Now.AddHours(1);var date=new DatePicker{SelectedDate=due.Date};var time=TimeField(due.ToString("HH:mm"));
        var minutes=new TextBox{Text="20",MaxLength=4};var reserve=new TextBox{Text="5",MaxLength=3};var stages=new ObservableCollection<FocusStage>{new(){Title=title==""?"作業1":title,TargetMinutes=20,OriginalMinutes=20}};
        var grid=Table();grid.ItemsSource=stages;grid.SelectionMode=DataGridSelectionMode.Single;grid.Height=180;grid.Columns.Add(Col("工程名","Title"));grid.Columns.Add(Col("目標（分）","TargetMinutes"));
        var p=new StackPanel{Margin=new Thickness(14)};Field(p,"種類",mode);Field(p,"作業名",name,"空欄の場合はタイマーの種類名を使用します。");
        var dateFields=new StackPanel();Field(dateFields,"終了日",date);Field(dateFields,"終了時刻",time);
        var durationFields=new StackPanel();Field(durationFields,"目標時間（分）",minutes);
        var reverseFields=new StackPanel();var templates=new ComboBox{DisplayMemberPath="Name",ItemsSource=focusBook.Templates.ToArray()};
        Field(reverseFields,"工程テンプレート",templates);templates.SelectionChanged+=(_,_)=>{if(templates.SelectedItem is FocusTemplate t){name.Text=t.Name;reserve.Text=t.ReserveMinutes.ToString();stages.Clear();foreach(var st in t.Stages)stages.Add(st.Fresh());}};
        Field(reverseFields,"予備時間（分）",reserve);
        Add(reverseFields,Text("工程を順に登録",13,true),grid);
        var edit=new WrapPanel();Add(edit,Tool("add","追加",()=>{if(stages.Count<30)stages.Add(new(){Title="作業"+(stages.Count+1),TargetMinutes=15,OriginalMinutes=15});}),Tool("trash","削除",()=>{if(stages.Count>1&&grid.SelectedItem is FocusStage st)stages.Remove(st);}),Tool("chevron-up","上へ",()=>{int i=grid.SelectedIndex;if(i>0)stages.Move(i,i-1);}),Tool("chevron-down","下へ",()=>{int i=grid.SelectedIndex;if(i>=0&&i<stages.Count-1)stages.Move(i,i+1);}));
        reverseFields.Children.Add(edit);var preview=Text("",12,false,Muted);var error=Text("",12,false,LateTone.Accent);
        FocusSession Build()
        {
            if(!grid.CommitEdit(DataGridEditingUnit.Cell,true)||!grid.CommitEdit(DataGridEditingUnit.Row,true))throw new InvalidDataException("工程の入力を確認してください。");
            string kind=mode.SelectedIndex switch{1=>"duration",2=>"reverse",3=>"elapsed",_=>"deadline"};string label=name.Text.Trim();if(label=="")label=(string)mode.SelectedItem;
            var s=new FocusSession{Title=label,Mode=kind,TaskId=taskId,Deadline=kind is "deadline" or "reverse"?ReadFocusDeadline(date,time):null,ReserveMinutes=kind=="reverse"?(int.TryParse(reserve.Text,out int v)?v:-1):0};
            if(kind=="reverse")s.Stages=stages.Select(x=>x.Fresh()).ToList();else {int targetMinutes=kind=="duration"?(int.TryParse(minutes.Text,out int m)?m:-1):0;s.Stages.Add(new(){Title=label,TargetMinutes=targetMinutes,OriginalMinutes=targetMinutes});}
            s.Validate();return s;
        }
        void Preview(){try{var s=Build();error.Text="";if(s.Mode!="reverse"){preview.Text="";return;}var cursor=s.PlannedStart!.Value;var lines=new List<string>{$"開始目安  {cursor.ToLocalTime():M/d HH:mm}  ·  必要 {s.Stages.Sum(x=>x.TargetMinutes)+s.ReserveMinutes}分"};foreach(var st in s.Stages){var end=cursor.AddMinutes(st.TargetMinutes);lines.Add($"{cursor.ToLocalTime():HH:mm}–{end.ToLocalTime():HH:mm}  {st.Title}  {st.TargetMinutes}分");cursor=end;}if(s.SpareSeconds(DateTimeOffset.Now)<s.ReserveMinutes*60)lines.Add("予備時間を含む計画に不足があります。");preview.Text=string.Join("\n",lines);}catch(Exception ex){error.Text=ex.Message;}}
        Add(reverseFields,Tool("clock","逆算を確認",Preview),Tool("save","テンプレート保存",()=>{
            try{var s=Build();if(s.Mode!="reverse")return;var old=focusBook.Templates.FindIndex(t=>t.Name==s.Title);if(old<0&&focusBook.Templates.Count>=50)throw new InvalidDataException("テンプレートは50件までです。");if(old>=0&&MessageBox.Show(w,"同名のテンプレートを置き換えますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;var t=new FocusTemplate{Name=s.Title,ReserveMinutes=s.ReserveMinutes,Stages=s.Stages.Select(x=>x.Fresh()).ToList()};if(old>=0)focusBook.Templates[old]=t;else focusBook.Templates.Add(t);SaveFocus();templates.ItemsSource=focusBook.Templates.ToArray();error.Text=focusError==""?"テンプレートを保存しました。":focusError;}catch(Exception ex){error.Text=ex.Message;}
        }),Tool("trash","テンプレート削除",()=>{if(templates.SelectedItem is FocusTemplate t&&MessageBox.Show(w,"選択したテンプレートを削除しますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;if(templates.SelectedItem is FocusTemplate selected){focusBook.Templates.Remove(selected);SaveFocus();templates.ItemsSource=focusBook.Templates.ToArray();}}),preview);
        void DisplayMode(){dateFields.Visibility=mode.SelectedIndex is 0 or 2?Visibility.Visible:Visibility.Collapsed;durationFields.Visibility=mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;reverseFields.Visibility=mode.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;error.Text="";}
        mode.SelectionChanged+=(_,_)=>DisplayMode();Add(p,dateFields,durationFields,reverseFields,error);
        var actions=new WrapPanel();Add(actions,Primary("play","開始",()=>{
            try{var s=Build();if(s.Deadline is DateTimeOffset d&&d<=DateTimeOffset.Now){error.Text="終了時刻は現在より後にしてください。";return;}if(s.Mode=="reverse"&&s.SpareSeconds(DateTimeOffset.Now)<s.ReserveMinutes*60&&MessageBox.Show(w,"予備時間を含む計画が終了目標に収まりません。このまま開始しますか？","計画の確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                if(focusBook.Active!=null&&MessageBox.Show(w,"現在の作業を記録し、新しいタイマーを開始しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                SyncFocus();focusRunning=false;focusBook.Archive(DateTimeOffset.UtcNow);focusBook.Active=s;SetFocusRunning(true);w.Close();
            }catch(Exception ex){error.Text=ex.Message;}
        }),Tool("close","閉じる",w.Close));p.Children.Add(actions);DisplayMode();w.Content=PageScroll(p);return w;
    }
    private void ShowFocusHistory()
    {
        var w=FocusDialog("作業記録",520,520);var p=new StackPanel{Margin=new Thickness(14)};
        if(focusBook.History.Count==0)p.Children.Add(Text("まだ記録はありません。",13,false,Muted));
        foreach(var s in focusBook.History){var card=new StackPanel();Add(card,Text(s.Title,15,true),Text($"{s.Archived?.ToLocalTime():M/d HH:mm} · 実作業 {FocusSession.Clock(s.TotalSeconds)} · {(s.AllDone?"完了":"未完了あり")}",12,false,Muted));foreach(var st in s.Stages)card.Children.Add(Text($"{(st.State=="done"?"✓":st.State=="deferred"?"未完了":"途中")}  {st.Title}  ·  {(st.OriginalMinutes>0?$"目標 {st.OriginalMinutes}分 / ":"")}{FocusSession.Clock(st.ElapsedSeconds)}",12));p.Children.Add(CardBox(card));}
        p.Children.Add(Tool("trash","記録をすべて削除",()=>{if(MessageBox.Show(w,"保存した作業記録をすべて削除しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;focusBook.History.Clear();SaveFocus();w.Close();}));w.Content=PageScroll(p);w.ShowDialog();
    }
    internal void CheckFocusUi(string? screenshot)
    {
        if(!demo)throw new InvalidOperationException("demo only");
        focusBook.Active=new FocusSession{Title="架空作業",Mode="reverse",Deadline=DateTimeOffset.Now.AddHours(1),ReserveMinutes=5,Stages=new(){new(){Title="架空工程1",TargetMinutes=10,OriginalMinutes=10},new(){Title="架空工程2",TargetMinutes=20,OriginalMinutes=20}}};
        OpenFocus();focusWindow!.UpdateLayout();
        if(focusHeading!.Text!="架空工程1"||!focusWindow.Topmost||focusWindow.ShowInTaskbar)throw new InvalidOperationException("focus floating");
        focusBook.Active.Accrue(700);RefreshFocus();if(!focusNumber!.Text.StartsWith("+"))throw new InvalidOperationException("focus overrun");
        AdvanceFocus(true);if(focusHeading.Text!="架空工程2"||!focusBook.Active.HasDeferred)throw new InvalidOperationException("focus defer");
        AdvanceFocus(false);if(focusArchive!.Visibility!=Visibility.Visible||focusReturn!.Visibility!=Visibility.Visible)throw new InvalidOperationException("focus incomplete");
        focusBook.Active.ReturnDeferred();RefreshFocus();if(focusHeading.Text!="架空工程1")throw new InvalidOperationException("focus resume deferred");
        focusBook.Compact=true;BuildFocusFloating();focusWindow.UpdateLayout();if(focusOverall!.Parent!=null)throw new InvalidOperationException("focus compact");
        SetFocusRunning(true);focusWindow.Close();if(focusWindow.IsVisible||!focusRunning||!focusTicker.IsEnabled)throw new InvalidOperationException("focus hide continues");
        OpenFocus();if(!focusWindow.IsVisible)throw new InvalidOperationException("focus reopen");
        SetFocusRunning(false);AdvanceFocus(false);ArchiveFocus(false);if(focusBook.History.Count!=1||!focusBook.History[0].AllDone)throw new InvalidOperationException("focus archive");
        var setup=CreateFocusSetup("elapsed","架空計測");setup.Show();setup.UpdateLayout();
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        var start=Walk(setup).OfType<Button>().First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="開始");start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(focusBook.Active?.Mode!="elapsed"||!focusRunning||setup.IsVisible)throw new InvalidOperationException("focus setup start");SetFocusRunning(false);AdvanceFocus(false);ArchiveFocus(false);
        focusBook.Active=new FocusSession{Title="架空採点",Mode="reverse",Deadline=DateTimeOffset.Now.AddMinutes(35),ReserveMinutes=5,Stages=new(){new(){Title="採点",TargetMinutes=20,OriginalMinutes=20,ElapsedSeconds=360},new(){Title="確認",TargetMinutes=10,OriginalMinutes=10}}};focusBook.Compact=false;BuildFocusFloating();focusWindow.UpdateLayout();
        if(screenshot!=null){var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(focusWindow.ActualWidth),(int)Math.Ceiling(focusWindow.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(focusWindow);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(Path.GetDirectoryName(screenshot)??"", "m13-floating.png"));encoder.Save(stream);}
        Content=BuildManagementContent("timer");UpdateLayout();
        focusWindow.Close();
    }
}
