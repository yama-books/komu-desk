using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private FocusBook focusBook=new();
    private Window? focusWindow,focusEditor,focusHistoryWindow;
    private bool focusEditing;
    private Popup? microPopup;
    private FrameworkElement? microSurface,microControls;
    private ContextMenu? microCommandMenu;
    private StackPanel? microTimeline;
    private string? microTimelineSignature;
    private TextBlock? microPlanFinish,microPaceFinish,microFastFinish,microTimelineNote,microDelay;
    private TextBlock? focusDelay;
    private WrapPanel? focusOverrunActions;
    private Button? focusExtend,focusReplan;
    private static string DelayLabel(FocusDelay delay)=>delay.Seconds>0?$"{(delay.Provisional?"暫定 ":"")}遅延 +{delay.Percent:0.#}%（{Math.Ceiling(delay.Seconds/60)}分）":delay.Provisional?"遅延率未確定":"遅延 0%";
    private static string PredictionLabel(FocusForecast? prediction,DateTimeOffset now)=>prediction?.Finish is DateTimeOffset finish?$"{(prediction.NeedsEstimate?"暫定予測":prediction.BasedOnActual?"終了予測":"終了目安")} {TimelineTime(finish,now)}":prediction?.NeedsEstimate==true?"残り時間を再見積り":"";
    private void ExtendFocus(){if(focusEditing)return;SyncFocus();if(focusBook.Active?.Extend(5)==true){SaveFocus();RefreshFocus();}}
    private readonly List<(FocusStage Stage,TextBlock Label,TextBlock Time)> microRows=new();
    private static string TimelineTime(DateTimeOffset? time,DateTimeOffset now)=>time is DateTimeOffset t?(t.LocalDateTime.Date==now.LocalDateTime.Date?t.LocalDateTime.ToString("HH:mm"):t.LocalDateTime.ToString("M/d HH:mm")):"未定";
    private void RefreshMicroTimeline()
    {
        if(microPopup?.IsOpen!=true||microTimeline==null)return;
        var session=focusBook.Active;var now=DateTimeOffset.Now;
        var plan=session?.Timeline(now);
        microTimeline.Visibility=plan!=null&&plan.Rows.Count>0?Visibility.Visible:Visibility.Collapsed;
        if(plan==null||plan.Rows.Count==0){microTimelineSignature=null;microRows.Clear();return;}
        string signature=string.Join("|",plan.Rows.Select(row=>$"{session!.Stages.IndexOf(row.Stage)}:{row.Stage.State}:{row.Current}"));
        if(microTimelineSignature!=signature||microRows.Count!=plan.Rows.Count||microRows.Where((row,index)=>!ReferenceEquals(row.Stage,plan.Rows[index].Stage)).Any()){
            microTimelineSignature=signature;microRows.Clear();microTimeline.Children.Clear();microTimeline.Children.Add(Text("これからの作業",12,true));
            var rows=new StackPanel();foreach(var row in plan.Rows){var item=new StackPanel{Margin=new Thickness(6,3,6,3)};var label=Text("",12,true);label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;var time=Text("",11,false,Muted);Add(item,label,time);rows.Children.Add(new Border{Background=row.Current?Soft:White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Margin=new Thickness(0,2,0,2),Child=item});microRows.Add((row.Stage,label,time));}
            microTimeline.Children.Add(new ScrollViewer{MaxHeight=Math.Min(250,Math.Max(95,SystemParameters.WorkArea.Height*0.34)),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=rows});
            microPlanFinish=Text("",12,true);microPaceFinish=Text("",12,true);microFastFinish=Text("",12,true);microTimelineNote=Text("",10,false,Muted);microDelay=Text("",11,true);Add(microTimeline,microPlanFinish,microPaceFinish,microDelay,microFastFinish,microTimelineNote);
        }
        for(int i=0;i<plan.Rows.Count;i++){var row=plan.Rows[i];var target=microRows[i];target.Label.Text=(row.Current?"進行中 · ":row.Stage.State=="deferred"?"保留 · ":"")+row.Stage.Title;target.Time.Text=$"目標 {row.Stage.TargetMinutes}分 · "+(row.RemainingSeconds is double sec?$"残り {Math.Ceiling(sec/60)}分":"再見積りが必要")+$"\n{TimelineTime(row.Start,now)} ～ {TimelineTime(row.End,now)}";}
        var prediction=session!.Forecast(now);
        microPlanFinish!.Text="予定終了  "+TimelineTime(plan.PlannedFinish,now);
        microPaceFinish!.Text=PredictionLabel(prediction,now);
        var delay=session.Delay(prediction);microDelay!.Text=delay!=null?DelayLabel(delay):"";microDelay.Foreground=delay?.Seconds>0?LateTone.Accent:Muted;
        if(prediction.NeedsEstimate)microPaceFinish.Text+=" · 残り未確定";
        microFastFinish!.Text="最短目安  "+(plan.FastFinish!=null?TimelineTime(plan.FastFinish,now):plan.FastExhausted?"再見積りが必要":"最短時間を設定");
        microTimelineNote!.Text=(focusRunning?"今から連続して進めた場合":"今すぐ再開した場合")+" · 予備・休憩を含まない"+(plan.IncludesDeferred?"\n保留工程は最後に再開する想定です。":"")+(session.Deadline is DateTimeOffset due?$"\n終了目標 {TimelineTime(due,now)}":"");
    }
    private readonly DispatcherTimer microDismiss=new(){Interval=TimeSpan.FromMilliseconds(400)};
    private bool microKeyboard;
    private void CloseMicroControls(){microDismiss.Stop();microKeyboard=false;if(microPopup!=null)microPopup.IsOpen=false;}
    private void RevealMicroControls(bool keyboard=false){if(microPopup==null||focusWindow?.IsVisible!=true)return;microDismiss.Stop();microKeyboard|=keyboard;microPopup.IsOpen=true;RefreshMicroTimeline();}
    private void ScheduleMicroDismiss(){microDismiss.Stop();microDismiss.Start();}
    private void DismissMicroIfOutside(){microDismiss.Stop();if(microPopup==null)return;if(microSurface?.IsMouseOver==true||microControls?.IsMouseOver==true||microCommandMenu?.IsOpen==true||microKeyboard&&microControls?.IsKeyboardFocusWithin==true)return;CloseMicroControls();}

    private TextBlock? focusForecast;
    private bool focusResumeAfterEdit;
    private FocusSession? focusUndo;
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
        if(!demo)try{focusBook=FocusStore.Load(FocusPath);focusBook.Active?.FreezeDelayBasis();}catch{focusStorageBlocked=true;focusError="記録を読み込めません。管理画面の「タイマー」から戻せます。";}
        microDismiss.Tick+=(_,_)=>DismissMicroIfOutside();
        focusTicker.Tick+=(_,_)=>{SyncFocus();if(focusRunning&&Stopwatch.GetElapsedTime(focusCheckpoint).TotalSeconds>=15){SaveFocus();focusCheckpoint=Stopwatch.GetTimestamp();}RefreshFocus();};
    }
    private void RecoverFocus()
    {
        SyncFocus();
        try{focusBook=FocusStore.Recover(FocusPath,focusBook,DateTimeOffset.Now);focusStorageBlocked=false;focusError="";}catch(Exception e){Error(e);return;}
        if(focusBook.Active?.Current==null)focusRunning=false;
        if(focusWindow!=null)RefreshFocus();refreshManagement?.Invoke();
    }
    private bool SaveFocus()
    {
        if(demo)return true;
        if(focusStorageBlocked)return false;
        try{focusBook.Active?.FreezeDelayBasis();FocusStore.Save(FocusPath,focusBook);focusError="";return true;}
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
        if(focusEditing&&running)return;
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
        SyncFocus();focusRunning=false;focusShutdown=true;focusTicker.Stop();CloseMicroControls();if(focusEditor!=null)focusEditor.Close();if(focusHistoryWindow!=null)focusHistoryWindow.Close();CaptureFocusPosition();SaveFocus();
        if(focusWindow!=null){focusWindow.Close();focusWindow=null;}
    }
    private Window MakeFocusWindow()
    {
        var work=SystemParameters.WorkArea;
        var w=new Window{Title="タイマー",Width=Math.Min(FocusWidth(),work.Width),SizeToContent=SizeToContent.Height,MaxHeight=work.Height,MinWidth=120,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Topmost=focusBook.Pinned,ShowInTaskbar=false,Background=Paper,Foreground=Ink,FontFamily=FontFamily,UseLayoutRounding=true,SnapsToDevicePixels=true};
        double beside=Left-w.Width-12>=work.Left?Left-w.Width-12:Left+Width+12+w.Width<=work.Right?Left+Width+12:work.Left+12;
        w.Left=Math.Clamp(focusBook.Left??beside,work.Left,Math.Max(work.Left,work.Right-w.Width));
        w.Top=Math.Clamp(focusBook.Top??work.Top+40,work.Top,Math.Max(work.Top,work.Bottom-220));
        w.Closing+=(_,e)=>{if(focusShutdown)return;e.Cancel=true;if(focusEditor!=null&&focusEditor.IsVisible){focusEditor.Activate();return;}CloseMicroControls();CaptureFocusPosition();SyncFocus();SaveFocus();w.Hide();UpdateFocusTicker();};
        return w;
    }
    private void OpenFocus()
    {
        if(focusWindow==null){focusWindow=MakeFocusWindow();BuildFocusFloating();}
        if(!focusWindow.IsVisible)focusWindow.Show();
        RefreshFocus();UpdateFocusTicker();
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
    private double FocusWidth()=>focusBook.EffectiveDisplayMode switch{2=>146,1=>224,_=>286};
    private void CycleFocusSize(){focusBook.DisplayMode=(focusBook.EffectiveDisplayMode+1)%3;focusBook.Compact=focusBook.DisplayMode!=0;BuildFocusFloating();CaptureFocusPosition();SaveFocus();}
    private void BuildFocusFloating()
    {
        CloseMicroControls();microPopup=null;microSurface=null;microControls=null;microCommandMenu=null;microTimeline=null;microTimelineSignature=null;microRows.Clear();
        var w=focusWindow!;int mode=focusBook.EffectiveDisplayMode;bool micro=mode==2,full=mode==0;w.Width=Math.Min(FocusWidth(),SystemParameters.WorkArea.Width);
        var root=new StackPanel{Margin=new Thickness(micro?5:7),Background=Brushes.Transparent};
        var header=new DockPanel();var tools=Horizontal();DockPanel.SetDock(tools,Dock.Right);
        Button SmallButton(string glyph,string label,Action action){var b=Tool(glyph,label,action,false);b.Width=25;b.MinWidth=25;b.MinHeight=24;b.Padding=new Thickness(3);b.Margin=new Thickness(0);return b;}
        Add(tools,SmallButton(focusBook.Pinned?"pin":"pin-off","最前面を切替",()=>{focusBook.Pinned=!focusBook.Pinned;w.Topmost=focusBook.Pinned;CaptureFocusPosition();SaveFocus();BuildFocusFloating();}),SmallButton("compact","表示サイズを切替",CycleFocusSize),SmallButton("close","タイマーを隠す",w.Close));
        header.Children.Add(tools);var grip=Text("···",12,true,Muted);grip.ToolTip="ドラッグで移動";grip.Background=Brushes.Transparent;grip.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)try{w.DragMove();}catch(InvalidOperationException){}};header.Children.Add(grip);if(!micro)root.Children.Add(header);
        var card=new StackPanel();
        focusHeading=Text("",micro?10:13,true);focusHeading.TextAlignment=TextAlignment.Center;focusHeading.TextTrimming=TextTrimming.CharacterEllipsis;focusHeading.TextWrapping=TextWrapping.NoWrap;
        focusNumber=Text("00:00",micro?26:mode==1?34:40,true);focusNumber.FontFamily=new FontFamily("Consolas, Segoe UI");focusNumber.TextAlignment=TextAlignment.Center;focusNumber.TextWrapping=TextWrapping.NoWrap;
        focusDetail=Text("",11,false,Muted);focusDetail.TextAlignment=TextAlignment.Center;
        focusProgress=new ProgressBar{Height=4,Minimum=0,Maximum=100,Foreground=Ink,Margin=new Thickness(0,4,0,3)};
        focusOverall=Text("",11,false,Muted);focusNext=Text("",11,false,Muted);focusForecast=Text("",micro?10:11,false,Muted);focusForecast.TextAlignment=TextAlignment.Center;
        focusStatus=Text("",10,false,Muted);focusStatus.TextAlignment=TextAlignment.Center;
        Add(card,focusHeading,focusNumber);
        if(!micro)Add(card,focusDetail,focusProgress,focusStatus);
        focusDelay=Text("",10,false,Muted);focusDelay.TextAlignment=TextAlignment.Center;
        focusOverrunActions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Visibility=Visibility.Collapsed};
        focusExtend=Tool("add",micro?"+5分":"5分延長",ExtendFocus);focusReplan=Tool("edit",micro?"見直す":"計画を見直す",()=>{CloseMicroControls();OpenFocusEditor();});
        if(micro){foreach(var b in new[]{focusExtend,focusReplan}){b.MinHeight=24;b.MinWidth=0;b.Padding=new Thickness(3,2,3,2);b.Margin=new Thickness(1);b.Content=Text(b==focusExtend?"+5分":"見直す",10,true);}}
        Add(focusOverrunActions,focusExtend,focusReplan);
        Add(card,focusForecast,focusDelay,focusOverrunActions);
        if(full)Add(card,focusOverall,focusNext);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center};
        focusPause=SmallButton("play","開始・一時停止",()=>SetFocusRunning(!focusRunning));
        focusDone=SmallButton("check","完了・次の作業",()=>AdvanceFocus(false));
        focusMore=SmallButton("menu","計画編集・延長・その他",ShowFocusActions);
        focusSwitch=SmallButton("switch-time","残り時間／経過時間の切替",()=>{focusBook.CountUp=!focusBook.CountUp;SaveFocus();RefreshFocus();});
        Add(actions,focusPause,focusDone,focusSwitch,SmallButton("edit","計画・設定を編集",OpenFocusEditor),focusMore);if(!micro)card.Children.Add(actions);
        focusReturn=Tool("undo","未完了の工程へ戻る",()=>{if(focusEditing||focusBook.Active==null)return;focusUndo=focusBook.Active.Copy();focusBook.Active.ReturnDeferred();SetFocusRunning(true);});
        focusArchive=Tool("save","作業記録に保存",()=>ArchiveFocus(true));
        if(!micro)Add(card,focusReturn,focusArchive);root.Children.Add(card);
        var frame=new Border{Background=White,BorderBrush=micro?Brushes.Transparent:Line,BorderThickness=new Thickness(micro?0:1),CornerRadius=new CornerRadius(8),Child=root};w.Content=frame;
        if(micro){
            // Separate popup: the clock's layout never changes when controls appear.
            var panel=new StackPanel{Margin=new Thickness(6)};Add(panel,header,actions,focusReturn,focusArchive);microTimeline=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,4,0,0)};panel.Children.Add(microTimeline);
            var flyout=new Border{Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Width=256,Child=panel};
            microSurface=frame;microControls=flyout;microPopup=new Popup{PlacementTarget=frame,Placement=PlacementMode.Bottom,StaysOpen=true,AllowsTransparency=true,PopupAnimation=SystemParameters.ClientAreaAnimation?PopupAnimation.Fade:PopupAnimation.None,Focusable=false,Child=flyout};
            frame.Focusable=true;System.Windows.Automation.AutomationProperties.SetName(frame,"極小タイマー。Enterで操作メニュー、Escで閉じる。ドラッグで移動。");
            frame.ToolTip="カーソルを重ねると操作メニュー · 右クリックでも操作できます";
            frame.MouseEnter+=(_,_)=>RevealMicroControls();frame.MouseLeave+=(_,_)=>ScheduleMicroDismiss();flyout.MouseEnter+=(_,_)=>microDismiss.Stop();flyout.MouseLeave+=(_,_)=>ScheduleMicroDismiss();
            frame.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){CloseMicroControls();OpenFocusEditor();e.Handled=true;return;}if(e.LeftButton==MouseButtonState.Pressed){try{w.DragMove();CaptureFocusPosition();SaveFocus();}catch(InvalidOperationException){}RevealMicroControls();}};
            frame.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space){RevealMicroControls(true);focusPause.Focus();if(!focusPause.IsEnabled)focusMore.Focus();e.Handled=true;}else if(e.Key==Key.Escape){CloseMicroControls();e.Handled=true;}};
            flyout.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){CloseMicroControls();frame.Focus();e.Handled=true;}};flyout.IsKeyboardFocusWithinChanged+=(_,_)=>{if(!flyout.IsKeyboardFocusWithin)ScheduleMicroDismiss();};
        }
        w.ContextMenu=new ContextMenu();MenuAction(w.ContextMenu,"計画・設定を編集",()=>OpenFocusEditor());MenuAction(w.ContextMenu,"表示サイズを切替",CycleFocusSize);
        MenuAction(w.ContextMenu,"作業記録",ShowFocusHistory);MenuAction(w.ContextMenu,"タイマーを隠す",w.Close);
        if(micro){MenuAction(w.ContextMenu,"開始・一時停止",()=>SetFocusRunning(!focusRunning));MenuAction(w.ContextMenu,"完了・次の作業",()=>AdvanceFocus(false));MenuAction(w.ContextMenu,"残り時間／経過時間",()=>{focusBook.CountUp=!focusBook.CountUp;SaveFocus();RefreshFocus();});MenuAction(w.ContextMenu,"最前面を切替",()=>{focusBook.Pinned=!focusBook.Pinned;w.Topmost=focusBook.Pinned;SaveFocus();BuildFocusFloating();});MenuAction(w.ContextMenu,"その他の操作",()=>ShowFocusActions(true));}
        RefreshFocus();
    }
    private void RefreshFocus()
    {
        if(focusHeading==null||focusWindow==null)return;
        var s=focusBook.Active;var stage=s?.Current;bool active=stage!=null;var now=DateTimeOffset.Now;
        focusHeading.Text=s==null?"設定して開始":stage?.Title??(s.AllDone?"全工程完了":"未完了の工程があります");
        double seconds=0;
        if(s!=null&&stage!=null)
            seconds=s.Mode=="deadline"?s.DeadlineRemaining(now):s.Mode=="elapsed"||focusBook.CountUp?stage.ElapsedSeconds:s.StageRemaining;
        focusNumber!.Text=FocusSession.Clock(seconds);
        bool stageOver=active&&s!.Mode is "reverse" or "duration"&&s.StageRemaining<=0;
        bool over=seconds<0||stageOver;
        focusNumber.Foreground=over?LateTone.Accent:Ink;
        if(focusBook.EffectiveDisplayMode==2){focusHeading.Text=focusError!=""?"保存を確認":focusEditing?"編集中":active&&!focusRunning&&s!.Mode!="deadline"?"一時停止 · "+stage!.Title:focusHeading.Text;focusNumber.Opacity=active&&!focusRunning&&s!.Mode!="deadline"?0.65:1;focusNumber.FontSize=focusNumber.Text.Length>8?18:focusNumber.Text.Length>6?21:26;}
        int index=s==null||stage==null?0:s.Stages.IndexOf(stage)+1;
        focusDetail!.Text=s==null?"編集アイコンから設定":stage==null?s.Title:s.Mode=="deadline"?$"{s.Deadline!.Value.ToLocalTime():M/d HH:mm} まで":s.Mode=="elapsed"?"経過時間":$"工程 {index}/{s.Stages.Count} · 目標 {stage.TargetMinutes}分";
        if(s?.Mode=="reverse"&&focusBook.CountUp&&active)focusDetail.Text+=" · 経過";
        focusProgress!.Visibility=active&&s!.Mode is "reverse" or "duration"?Visibility.Visible:Visibility.Collapsed;
        focusProgress.Value=stage==null||stage.TargetMinutes==0?0:Math.Clamp(stage.ElapsedSeconds/(stage.TargetMinutes*60)*100,0,100);
        focusStatus!.Text=focusError!=""?focusError:focusEditing?"計画編集中":s==null?"":!active?(s.AllDone?"記録を保存できます。":"未完了の工程に戻るか、記録を保存してください。"):s.Mode=="deadline"?(over?"指定時刻を経過しました":focusRunning?"計測中":"指定時刻までの時間は進みます"):!focusRunning?"一時停止中":s.Mode is "reverse" or "duration"&&s.StageRemaining<=0?"目標時間を経過しました":"計測中";
        focusOverall!.Text=s?.Deadline is DateTimeOffset due?$"終了目標  {due.ToLocalTime():M/d HH:mm}"+(s.Mode=="reverse"?(s.HasUnestimatedWork?"  ·  残作業の見積り要確認":$"  ·  {(s.SpareSeconds(now)<0?"不足":"余裕")} {FocusSession.Clock(Math.Abs(s.SpareSeconds(now)))}"):""):"";
        focusNext!.Text=s?.Mode=="reverse"&&stage!=null?"次  "+(s.Stages.Skip(index).FirstOrDefault(x=>x.State=="pending")?.Title??"なし")+$"  ·  完了 {s.Stages.Count(x=>x.State=="done")}/{s.Stages.Count}":"";
        var prediction=s?.Forecast(now);focusForecast!.Text=s?.Mode=="deadline"?"":PredictionLabel(prediction,now);
        if(prediction?.NeedsEstimate==true&&!stageOver)focusForecast.Text+=" · 要見積り";
        var delay=prediction!=null?s?.Delay(prediction):null;
        focusDelay!.Text=delay!=null?DelayLabel(delay):"";focusDelay.Foreground=delay?.Seconds>0?LateTone.Accent:Muted;focusDelay.Visibility=delay!=null?Visibility.Visible:Visibility.Collapsed;
        focusOverrunActions!.Visibility=stageOver&&!focusEditing?Visibility.Visible:Visibility.Collapsed;focusExtend!.IsEnabled=stageOver&&s!.CanExtend(5);focusReplan!.IsEnabled=stageOver&&!focusEditing;
        if(focusBook.EffectiveDisplayMode==2&&s?.Mode=="deadline"&&s.Deadline is DateTimeOffset fixedDue)focusForecast.Text=$"{fixedDue.ToLocalTime():HH:mm} まで";
        focusForecast.Visibility=focusForecast.Text==""?Visibility.Collapsed:Visibility.Visible;
        focusPause!.IsEnabled=active&&!focusEditing;focusPause.Content=Glyph(focusRunning?"pause":"play");
        focusDone!.IsEnabled=active&&!focusEditing;
        focusSwitch!.IsEnabled=active&&s!.Mode is "reverse" or "duration";
        focusMore!.IsEnabled=true;focusReturn!.Visibility=s?.HasDeferred==true&&!active?Visibility.Visible:Visibility.Collapsed;
        focusArchive!.Visibility=s!=null&&!active?Visibility.Visible:Visibility.Collapsed;focusReturn.IsEnabled=!focusEditing;focusArchive.IsEnabled=!focusEditing;RefreshMicroTimeline();
    }
    private void AdvanceFocus(bool deferred)
    {
        if(focusEditing)return;SyncFocus();var s=focusBook.Active;if(s?.Current==null)return;
        focusUndo=s.Copy();
        if(deferred)s.Defer();else s.Complete();
        if(s.Current==null)focusRunning=false;
        focusStamp=focusCheckpoint=Stopwatch.GetTimestamp();SaveFocus();RefreshFocus();UpdateFocusTicker();
    }
    private void ArchiveFocus(bool promptLink)
    {
        if(focusEditing)return;SyncFocus();var s=focusBook.Active;if(s==null)return;
        if(s.Current!=null&&MessageBox.Show(focusWindow!,"途中の作業を記録して終了しますか？","作業記録",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        focusRunning=false;
        if(promptLink&&s.AllDone&&s.TaskId!=""&&data.Tasks.Any(t=>t.Id==s.TaskId&&!t.Done)&&MessageBox.Show(focusWindow!,"元のタスクも完了にしますか？","タスク",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
        {var d=data.Clone();d.Tasks.Single(t=>t.Id==s.TaskId).Done=true;if(Commit(d,syncTasks:true))refreshManagement?.Invoke();}
        focusBook.Archive(DateTimeOffset.UtcNow);focusUndo=null;SaveFocus();RefreshFocus();UpdateFocusTicker();
    }
    private void ShowFocusActions()=>ShowFocusActions(false);
    private void ShowFocusActions(bool fromWindow)
    {
        var menu=new ContextMenu();
        MenuAction(menu,focusBook.Active==null?"タイマーを設定":"計画・内容を編集",OpenFocusEditor);
        MenuAction(menu,"新しいタイマー",()=>ShowFocusSetup());
        if(focusBook.Active is FocusSession s&&!focusEditing)
        {
            if(focusUndo!=null)MenuAction(menu,"直前の工程操作を戻す",()=>{SyncFocus();var old=focusUndo;focusUndo=null;if(old==null)return;
                // Preserve all elapsed measurements accumulated since the operation.
                if(s.Stages.Count==old.Stages.Count){for(int n=0;n<s.Stages.Count;n++)s.Stages[n].State=old.Stages[n].State;SetFocusRunning(false);}});
            if(s.Current!=null&&s.Mode is "reverse" or "duration")MenuAction(menu,"目標時間を5分延長",ExtendFocus);
            if(s.Mode=="reverse"&&s.Current!=null){MenuAction(menu,"残り作業時間を設定",()=>EditFocusRemaining(s));MenuAction(menu,"未完了のまま次へ",()=>AdvanceFocus(true));}
            if(s.HasDeferred)MenuAction(menu,"未完了の工程に戻る",()=>{SyncFocus();focusUndo=s.Copy();s.ReturnDeferred();SetFocusRunning(true);});
            MenuAction(menu,"記録して終了",()=>ArchiveFocus(true));
        }
        MenuAction(menu,"作業記録",ShowFocusHistory);
        menu.PlacementTarget=fromWindow?focusWindow:focusMore;microCommandMenu=menu;menu.Closed+=(_,_)=>{microCommandMenu=null;if(microPopup!=null)ScheduleMicroDismiss();};menu.IsOpen=true;
    }
    private void OpenFocusEditor(){if(focusBook.Active==null)ShowFocusSetup();else ShowFocusSetup(edit:true);}
    private Window FocusDialog(string title,double width,double height)
    {
        var work=SystemParameters.WorkArea;
        return new Window{Title=title,Owner=focusWindow,Width=Math.Min(width,work.Width),Height=Math.Min(height,work.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Paper,Foreground=Ink,FontFamily=FontFamily,ShowInTaskbar=false,Topmost=false};
    }
    private static DateTimeOffset ReadFocusDeadline(DatePicker day,ComboBox time)
    {
        if(day.SelectedDate is not DateTime d||Agenda.ReadTime(time.Text) is not string value)throw new InvalidDataException("終了日と時刻を指定してください。");
        DateTime local=DateTime.SpecifyKind(d.Date.Add(SchoolData.ParseTime(value)),DateTimeKind.Unspecified);
        if(TimeZoneInfo.Local.IsInvalidTime(local)||TimeZoneInfo.Local.IsAmbiguousTime(local))throw new InvalidDataException("時刻変更に重なる日時です。別の時刻を指定してください。");
        return new DateTimeOffset(local,TimeZoneInfo.Local.GetUtcOffset(local));
    }
    private void OpenFocusEditWindow(Window w)
    {
        focusResumeAfterEdit=focusRunning;SetFocusRunning(false);focusEditing=true;focusEditor=w;
        w.Closed+=(_,_)=>{focusEditor=null;focusEditing=false;if(!focusShutdown)SetFocusRunning(focusResumeAfterEdit);};
        w.Show();RefreshFocus();
    }
    private void EditFocusRemaining(FocusSession s)
    {
        if(focusEditor!=null){focusEditor.Activate();return;}
        var w=FocusDialog("残り作業時間",340,240);var minutes=new TextBox{Text="5",MaxLength=4};var p=new StackPanel{Margin=new Thickness(14)};Field(p,"これから必要な時間（分）",minutes);var error=Text("",11,false,LateTone.Accent);void Save(){SyncFocus();if(Agenda.ReadNumber(minutes.Text) is not int value||!s.EstimateRemaining(value)){error.Text="1〜1440分の範囲で、計画の上限内になるよう指定してください。";return;}SaveFocus();RefreshFocus();w.Close();}
        Add(p,error,Primary("save","再見積り",Save));SubmitOnEnter(p,Save,minutes);CloseOnEscape(w);w.Content=PageScroll(p);OpenFocusEditWindow(w);
    }
    private void EditFocusDeadline(FocusSession s)
    {
        var w=FocusDialog("終了目標",340,270);var local=s.Deadline!.Value.ToLocalTime();var day=new DatePicker{SelectedDate=local.Date};var time=TimeField(local.ToString("HH:mm"));var p=new StackPanel{Margin=new Thickness(14)};Field(p,"日付",day);Field(p,"終了時刻",time);var error=Text("",11,false,LateTone.Accent);void Save(){try{s.Deadline=ReadFocusDeadline(day,time);SaveFocus();RefreshFocus();w.Close();}catch(Exception ex){error.Text=ex.Message;}}
        Add(p,error,Primary("save","変更する",Save));SubmitOnEnter(p,Save,time);CloseOnEscape(w);w.Content=PageScroll(p);w.Show();
    }
    private void ShowFocusSetup(string initial="deadline",string title="",string taskId="",DateTime? target=null,bool edit=false)
    {
        if(focusEditor!=null){focusEditor.Activate();return;}
        var existing=edit?focusBook.Active:null;SyncFocus();existing?.FreezeDelayBasis();
        var w=CreateFocusSetup(initial,title,taskId,target,existing);OpenFocusEditWindow(w);
    }
    private Window CreateFocusSetup(string initial="deadline",string title="",string taskId="",DateTime? target=null,FocusSession? existing=null)
    {
        var w=FocusDialog(existing==null?"タイマー設定":"計画を編集",560,680);
        if(existing!=null){initial=existing.Mode;title=existing.Title;taskId=existing.TaskId;target=existing.Deadline?.LocalDateTime;}
        string kind=initial;var name=new TextBox{Text=title,MaxLength=200,MinHeight=36};
        var due=target??DateTime.Now.AddHours(1);var date=new DatePicker{SelectedDate=due.Date};var time=TimeField(due.ToString("HH:mm"));
        var minutes=new TextBox{Text=(existing?.Stages.FirstOrDefault()?.TargetMinutes??20).ToString(),MaxLength=4,FontSize=21,MinHeight=42,TextAlignment=TextAlignment.Center};
        var reserve=new TextBox{Text=(existing?.ReserveMinutes??5).ToString(),MaxLength=3,TextAlignment=TextAlignment.Center};
        var stages=existing?.Stages.Select(x=>x.Copy()).ToList()??new List<FocusStage>{new(){Title=title==""?"作業1":title,TargetMinutes=20,OriginalMinutes=20}};
        var stageInputs=new List<(FocusStage Stage,TextBox Name,TextBox Time,TextBox Fast)>();
        var rawStageInputs=new Dictionary<FocusStage,(string Name,string Time,string Fast)>();
        FocusStage? expandedStage=null,draggedStage=null;
        (FocusStage Target,bool After)? pendingDrop=null;
        var dropMarkers=new List<Border>();var stageGrips=new Dictionary<FocusStage,Border>();
        long lastDragScroll=0;
        string dragToken=Guid.NewGuid().ToString("N");const string dragFormat="KOMU-DESK.FocusStage.LocalDraft";
        var p=new StackPanel{Margin=new Thickness(14)};var modes=new WrapPanel();var modeButtons=new List<(string Kind,Button Button)>();
        var summary=Text("",14,true);var preview=Text("",12,false,Muted);var error=Text("",12,false,LateTone.Accent);
        var dateFields=new StackPanel();var durationFields=new StackPanel();var reverseFields=new StackPanel();var stagePanel=new StackPanel();
        void NumberRow(Panel panel,TextBox box,params int[] choices)
        {
            var row=new WrapPanel();Add(row,Tool("chevron-left","5分減らす",()=>box.Text=Math.Max(0,(Agenda.ReadNumber(box.Text)??0)-5).ToString(),false),box,Text("分",12),Tool("add","5分増やす",()=>box.Text=Math.Min(1440,(Agenda.ReadNumber(box.Text)??0)+5).ToString(),false));panel.Children.Add(row);
            box.Width=72;var presets=new WrapPanel();foreach(var n in choices)presets.Children.Add(Btn(n+"分",()=>box.Text=n.ToString()));panel.Children.Add(presets);
        }
        void SyncInputs(){foreach(var entry in stageInputs){rawStageInputs[entry.Stage]=(entry.Name.Text,entry.Time.Text,entry.Fast.Text);entry.Stage.Title=entry.Name.Text.Trim();entry.Stage.TargetMinutes=Agenda.ReadNumber(entry.Time.Text)??-1;entry.Stage.FastMinutes=string.IsNullOrWhiteSpace(entry.Fast.Text)?null:Agenda.ReadNumber(entry.Fast.Text)??-1;}}
        FocusSession Build()
        {
            SyncInputs();string label=name.Text.Trim();if(label=="")label=kind switch{"reverse"=>"逆算","duration"=>"指定時間","elapsed"=>"時間計測",_=>"指定時刻"};
            var result=existing?.Copy()??new FocusSession();result.Title=label;result.Mode=kind;result.TaskId=taskId;result.Deadline=kind is "deadline" or "reverse"?ReadFocusDeadline(date,time):null;result.ReserveMinutes=kind=="reverse"?(Agenda.ReadNumber(reserve.Text)??-1):0;
            if(kind=="reverse"){result.Stages=stages.Select(x=>{var copy=x.Copy();if(existing==null||copy.CanRemove)copy.OriginalMinutes=copy.TargetMinutes;return copy;}).ToList();}
            else {int targetMinutes=kind=="duration"?(Agenda.ReadNumber(minutes.Text)??-1):0;var st=existing?.Stages[0].Copy()??new FocusStage();st.Title=label;st.TargetMinutes=targetMinutes;if(existing==null||st.CanRemove)st.OriginalMinutes=targetMinutes;result.Stages=new(){st};}
            result.Validate();result.FreezeDelayBasis();return result;
        }
        void Preview()
        {
            try{var result=Build();error.Text="";var forecast=result.Forecast(DateTimeOffset.Now);summary.Text=kind=="reverse"?$"合計 {result.Stages.Sum(x=>x.TargetMinutes)}分 ＋ 予備 {result.ReserveMinutes}分":kind=="duration"?$"{result.Stages[0].TargetMinutes}分":kind=="deadline"?$"{result.Deadline!.Value.ToLocalTime():M/d HH:mm} まで":"経過時間を計測";
                if(kind=="reverse"){var lines=new List<string>();if(existing==null)lines.Add($"開始目安 {result.PlannedStart!.Value.ToLocalTime():M/d HH:mm}");lines.Add(PredictionLabel(forecast,DateTimeOffset.Now)+(forecast.NeedsEstimate?" · 残作業の見積り要確認":""));if(result.Delay(forecast) is FocusDelay delay)lines.Add(DelayLabel(delay));if(result.SpareSeconds(DateTimeOffset.Now)<result.ReserveMinutes*60)lines.Add("予備時間を含む計画に不足があります。");preview.Text=string.Join("\n",lines);}else preview.Text="";
            }catch(Exception ex){summary.Text="入力を確認してください";preview.Text="";error.Text=ex.Message;}
        }
        void ClearDropMarkers(){foreach(var marker in dropMarkers)marker.Visibility=Visibility.Collapsed;}
        bool OwnDrag(DragEventArgs e)=>draggedStage!=null&&e.Data.GetDataPresent(dragFormat,false)&&e.Data.GetData(dragFormat,false) is string token&&token==dragToken;
        void ScrollForDrag(DragEventArgs e)
        {
            if(Environment.TickCount64-lastDragScroll<70)return;
            DependencyObject? parent=stagePanel;
            while(parent!=null&&parent is not ScrollViewer)parent=VisualTreeHelper.GetParent(parent);
            if(parent is not ScrollViewer scroll)return;
            double y=e.GetPosition(scroll).Y;
            if(y<32)scroll.ScrollToVerticalOffset(Math.Max(0,scroll.VerticalOffset-28));
            else if(y>scroll.ActualHeight-32)scroll.ScrollToVerticalOffset(Math.Min(scroll.ScrollableHeight,scroll.VerticalOffset+28));
            else return;
            lastDragScroll=Environment.TickCount64;
        }
        void MoveBlock(FocusStage source,FocusStage target,bool after,bool restoreFocus=false)
        {
            SyncInputs();if(!FocusSession.MoveStage(stages,source,target,after))return;
            RenderStages();Preview();if(restoreFocus&&stageGrips.TryGetValue(source,out var grip)){grip.Focus();grip.BringIntoView();}
        }
        void RenderStages()
        {
            stageInputs.Clear();stagePanel.Children.Clear();dropMarkers.Clear();stageGrips.Clear();
            var detailsByStage=new Dictionary<FocusStage,(FrameworkElement Details,ContentControl Arrow,Button Toggle)>();
            void ToggleBlock(FocusStage stage)
            {
                SyncInputs();expandedStage=ReferenceEquals(expandedStage,stage)?null:stage;
                foreach(var (key,value) in detailsByStage)
                {
                    bool open=ReferenceEquals(key,expandedStage);value.Details.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                    value.Arrow.Content=Glyph(open?"chevron-up":"chevron-down",14);
                    System.Windows.Automation.AutomationProperties.SetName(value.Toggle,(open?"工程を折りたたむ ":"工程を展開 ")+(stages.IndexOf(key)+1));
                }
            }
            for(int index=0;index<stages.Count;index++)
            {
                int pos=index;var st=stages[pos];var row=new StackPanel();
                var header=new DockPanel{MinHeight=38};var grip=new Border{Width=30,Background=Brushes.Transparent,Cursor=Cursors.SizeNS,Child=Glyph("grip-stage",16),Focusable=true,ToolTip="ドラッグで移動 · Alt+↑/↓でも移動できます"};
                stageGrips[st]=grip;System.Windows.Automation.AutomationProperties.SetName(grip,"工程を移動 "+(pos+1));DockPanel.SetDock(grip,Dock.Left);header.Children.Add(grip);
                var heading=new DockPanel();var arrow=new ContentControl{Content=Glyph(ReferenceEquals(expandedStage,st)?"chevron-up":"chevron-down",14),VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(arrow,Dock.Right);heading.Children.Add(arrow);
                if(st.State!="pending"){var stateIcon=Glyph(st.State=="done"?"check":"undo",13);stateIcon.ToolTip=st.State=="done"?"完了":"保留";stateIcon.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(stateIcon,Dock.Right);heading.Children.Add(stateIcon);}
                var label=Text(st.Title==""?"（作業名未入力）":st.Title,13,true);label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;heading.Children.Add(label);
                var toggle=WidgetButton(heading,(ReferenceEquals(expandedStage,st)?"工程を折りたたむ ":"工程を展開 ")+(pos+1),()=>ToggleBlock(st),false);toggle.HorizontalContentAlignment=HorizontalAlignment.Stretch;toggle.Margin=new Thickness(0);toggle.Padding=new Thickness(4,4,6,4);header.Children.Add(toggle);row.Children.Add(header);
                var details=new StackPanel{Margin=new Thickness(8,4,8,8),Visibility=ReferenceEquals(expandedStage,st)?Visibility.Visible:Visibility.Collapsed};
                detailsByStage[st]=(details,arrow,toggle);
                var raw=rawStageInputs.TryGetValue(st,out var saved)?saved:(st.Title,st.TargetMinutes.ToString(),st.FastMinutes?.ToString()??"");
                var titleBox=new TextBox{Text=raw.Item1,MaxLength=200,MinHeight=32};Field(details,"作業名",titleBox);System.Windows.Automation.AutomationProperties.SetName(titleBox,"工程名 "+(pos+1));
                var duration=new TextBox{Text=raw.Item2,MaxLength=4,FontSize=16,MinHeight=32,TextAlignment=TextAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(duration,"目標時間 "+(pos+1));details.Children.Add(Text("目標時間",12,true));
                var fastTime=new TextBox{Text=raw.Item3,MaxLength=4,Width=80,HorizontalAlignment=HorizontalAlignment.Left,MinHeight=32};
                stageInputs.Add((st,titleBox,duration,fastTime));NumberRow(details,duration,5,10,15,20,30,45,60);
                Field(details,"最短所要時間（分・任意）",fastTime,"無理なく早く終えられる場合の合計時間。空欄なら最短目安は未計算。目標時間以下で指定。");System.Windows.Automation.AutomationProperties.SetName(fastTime,"最短時間 "+(pos+1));
                var tools=new WrapPanel();
                var up=Tool("chevron-up","上へ",()=>{if(pos>0)MoveBlock(st,stages[pos-1],false);},false);up.IsEnabled=pos>0;
                var down=Tool("chevron-down","下へ",()=>{if(pos<stages.Count-1)MoveBlock(st,stages[pos+1],true);},false);down.IsEnabled=pos<stages.Count-1;
                var del=Tool("trash","未着手の工程を削除",()=>{SyncInputs();if(stages.Count>1&&st.CanRemove){stages.Remove(st);rawStageInputs.Remove(st);if(ReferenceEquals(expandedStage,st))expandedStage=null;RenderStages();Preview();}},false);del.IsEnabled=stages.Count>1&&st.CanRemove;Add(tools,up,down,del);details.Children.Add(tools);
                if(existing!=null){var state=Text($"{(st.State=="done"?"完了":st.State=="deferred"?"保留":"未完了")} · 実績 {FocusSession.Clock(st.ElapsedSeconds)}",11,false,Muted);details.Children.Add(state);
                    if(st.State=="done")details.Children.Add(Btn("完了を取り消す",()=>{SyncInputs();st.State="pending";RenderStages();Preview();}));
                    else details.Children.Add(Btn("この工程から実行",()=>{SyncInputs();st.State="pending";stages.Remove(st);int first=stages.FindIndex(x=>x.State!="done");stages.Insert(first<0?stages.Count:first,st);RenderStages();Preview();}));}
                row.Children.Add(details);
                var topMarker=new Border{Height=3,Background=Ink,CornerRadius=new CornerRadius(2),VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
                var bottomMarker=new Border{Height=3,Background=Ink,CornerRadius=new CornerRadius(2),VerticalAlignment=VerticalAlignment.Bottom,IsHitTestVisible=false,Visibility=Visibility.Collapsed};dropMarkers.Add(topMarker);dropMarkers.Add(bottomMarker);
                var block=new Grid{Background=Brushes.Transparent,AllowDrop=true,Margin=new Thickness(0,2,0,2)};block.Children.Add(new Border{Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Child=row});block.Children.Add(topMarker);block.Children.Add(bottomMarker);
                Point? origin=null;
                grip.PreviewMouseLeftButtonDown+=(_,e)=>{origin=e.GetPosition(grip);grip.Focus();grip.CaptureMouse();e.Handled=true;};
                grip.PreviewMouseLeftButtonUp+=(_,e)=>{origin=null;if(grip.IsMouseCaptured)grip.ReleaseMouseCapture();e.Handled=true;};
                grip.LostMouseCapture+=(_,_)=>origin=null;
                grip.PreviewMouseMove+=(_,e)=>{
                    if(origin is not Point start||e.LeftButton!=MouseButtonState.Pressed)return;var current=e.GetPosition(grip);
                    if(Math.Abs(current.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(current.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                    origin=null;grip.ReleaseMouseCapture();draggedStage=st;pendingDrop=null;ClearDropMarkers();
                    try{var result=DragDrop.DoDragDrop(grip,new DataObject(dragFormat,dragToken),DragDropEffects.Move);if(result==DragDropEffects.Move&&pendingDrop is { } drop)MoveBlock(st,drop.Target,drop.After);}
                    finally{draggedStage=null;pendingDrop=null;ClearDropMarkers();}
                    e.Handled=true;
                };
                void KeyboardMove(KeyEventArgs e){if((Keyboard.Modifiers&ModifierKeys.Alt)==0)return;var key=e.Key==Key.System?e.SystemKey:e.Key;int k=stages.IndexOf(st);if(key==Key.Up&&k>0){MoveBlock(st,stages[k-1],false,true);e.Handled=true;}else if(key==Key.Down&&k<stages.Count-1){MoveBlock(st,stages[k+1],true,true);e.Handled=true;}}
                grip.PreviewKeyDown+=(_,e)=>KeyboardMove(e);toggle.PreviewKeyDown+=(_,e)=>KeyboardMove(e);
                block.PreviewDragOver+=(_,e)=>{ClearDropMarkers();e.Effects=DragDropEffects.None;if(OwnDrag(e)){ScrollForDrag(e);if(!ReferenceEquals(draggedStage,st)){e.Effects=DragDropEffects.Move;var marker=e.GetPosition(block).Y<block.ActualHeight/2?topMarker:bottomMarker;marker.Visibility=Visibility.Visible;}}e.Handled=true;};
                block.PreviewDragLeave+=(_,_)=>{topMarker.Visibility=bottomMarker.Visibility=Visibility.Collapsed;};
                block.PreviewDrop+=(_,e)=>{e.Effects=DragDropEffects.None;if(OwnDrag(e)&&!ReferenceEquals(draggedStage,st)){pendingDrop=(st,e.GetPosition(block).Y>=block.ActualHeight/2);e.Effects=DragDropEffects.Move;}ClearDropMarkers();e.Handled=true;};
                stagePanel.Children.Add(block);
                titleBox.TextChanged+=(_,_)=>{label.Text=titleBox.Text.Trim()==""?"（作業名未入力）":titleBox.Text.Trim();Preview();};duration.TextChanged+=(_,_)=>Preview();fastTime.TextChanged+=(_,_)=>Preview();
            }
        }
        void DisplayMode(){foreach(var item in modeButtons){item.Button.Background=item.Kind==kind?Soft:White;item.Button.BorderBrush=item.Kind==kind?Ink:Line;}dateFields.Visibility=kind is "deadline" or "reverse"?Visibility.Visible:Visibility.Collapsed;durationFields.Visibility=kind=="duration"?Visibility.Visible:Visibility.Collapsed;reverseFields.Visibility=kind=="reverse"?Visibility.Visible:Visibility.Collapsed;Preview();}
        foreach(var (id,label,icon) in new[]{("deadline","時刻まで","clock"),("duration","時間指定","clock"),("reverse","逆算","tasks"),("elapsed","計測","switch-time")}){var b=Tool(icon,label,()=>{kind=id;DisplayMode();});b.IsEnabled=existing==null||existing.Mode==id;modeButtons.Add((id,b));modes.Children.Add(b);}
        Add(p,Text(existing==null?"何を計りますか？":"作業の計画を修正",22,true),modes);Field(p,"作業名",name);
        Field(dateFields,"終了日",date);Field(dateFields,"終了時刻",time);
        var quickTimes=new WrapPanel();foreach(int n in new[]{5,15,30,60})quickTimes.Children.Add(Btn("今から"+n+"分",()=>{var d=DateTime.Now.AddMinutes(n);date.SelectedDate=d.Date;time.Text=d.ToString("HH:mm");Preview();}));dateFields.Children.Add(quickTimes);
        durationFields.Children.Add(Text("作業時間",14,true));NumberRow(durationFields,minutes,5,10,15,20,25,30,45,60);
        if(existing==null){var templates=new ComboBox{DisplayMemberPath="Name",ItemsSource=focusBook.Templates.ToArray()};Field(reverseFields,"テンプレート",templates);templates.SelectionChanged+=(_,_)=>{if(templates.SelectedItem is FocusTemplate t){name.Text=t.Name;reserve.Text=t.ReserveMinutes.ToString();stages=t.Stages.Select(x=>x.Fresh()).ToList();expandedStage=null;rawStageInputs.Clear();RenderStages();Preview();}};reverseFields.Children.Add(Tool("trash","選択テンプレートを削除",()=>{if(templates.SelectedItem is FocusTemplate t&&MessageBox.Show(w,"選択したテンプレートを削除しますか？","確認",MessageBoxButton.YesNo)==MessageBoxResult.Yes){focusBook.Templates.Remove(t);SaveFocus();templates.ItemsSource=focusBook.Templates.ToArray();}}));}
        reverseFields.Children.Add(Text("予備時間",13,true));NumberRow(reverseFields,reserve,0,5,10,15);
        Add(reverseFields,Text("作業の順序",15,true),Text("左のつまみをドラッグ · 名前をクリックして詳細を編集",11,false,Muted),stagePanel,Tool("add","工程を追加",()=>{SyncInputs();if(stages.Count>=30)return;var added=new FocusStage{Title="作業"+(stages.Count+1),TargetMinutes=15,OriginalMinutes=15};stages.Add(added);expandedStage=added;RenderStages();Preview();}));
        reverseFields.Children.Add(Tool("save","テンプレート保存",()=>{try{var result=Build();if(result.Mode!="reverse")return;var old=focusBook.Templates.FindIndex(t=>t.Name==result.Title);if(old<0&&focusBook.Templates.Count>=50)throw new InvalidDataException("テンプレートは50件までです。");if(old>=0&&MessageBox.Show(w,"同名のテンプレートを置き換えますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;var t=new FocusTemplate{Name=result.Title,ReserveMinutes=result.ReserveMinutes,Stages=result.Stages.Select(x=>x.Fresh()).ToList()};if(old>=0)focusBook.Templates[old]=t;else focusBook.Templates.Add(t);SaveFocus();error.Text=focusError==""?"保存しました。":focusError;}catch(Exception ex){error.Text=ex.Message;}}));
        Add(p,dateFields,durationFields,reverseFields,CardBox(summary),preview,error);
        name.TextChanged+=(_,_)=>Preview();minutes.TextChanged+=(_,_)=>Preview();reserve.TextChanged+=(_,_)=>Preview();date.SelectedDateChanged+=(_,_)=>Preview();time.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>Preview()));time.SelectionChanged+=(_,_)=>Preview();
        var actions=new WrapPanel();Add(actions,Primary("play",existing==null?"開始":"変更を適用",()=>{
            try{var result=Build();if(existing==null&&result.Deadline is DateTimeOffset d&&d<=DateTimeOffset.Now){error.Text="終了時刻は現在より後にしてください。";return;}
                if(existing==null&&result.Mode=="reverse"&&result.SpareSeconds(DateTimeOffset.Now)<result.ReserveMinutes*60&&MessageBox.Show(w,"予備時間を含む計画が終了目標に収まりません。このまま開始しますか？","計画の確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                if(existing==null&&focusBook.Active!=null&&MessageBox.Show(w,"現在の作業を記録し、新しいタイマーを開始しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                SyncFocus();focusRunning=false;if(existing==null)focusBook.Archive(DateTimeOffset.UtcNow);focusBook.Active=result;focusUndo=null;focusResumeAfterEdit=existing==null||focusResumeAfterEdit;SaveFocus();if(!focusEditing)SetFocusRunning(true);w.Close();
            }catch(Exception ex){error.Text=ex.Message;}
        }),Tool("close","キャンセル",w.Close));p.Children.Add(actions);var begin=(Button)actions.Children[0];foreach(var box in new Control[]{name,minutes,time})SubmitOnEnter(box,()=>{if(kind!="reverse")begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});RenderStages();DisplayMode();w.Content=PageScroll(p);return w;
    }
    private void ShowFocusHistory()
    {
        if(focusHistoryWindow!=null){focusHistoryWindow.Activate();return;}
        var w=FocusDialog("作業記録",520,520);CloseOnEscape(w);focusHistoryWindow=w;w.Closed+=(_,_)=>focusHistoryWindow=null;var p=new StackPanel{Margin=new Thickness(14)};
        if(focusBook.History.Count==0)p.Children.Add(Text("まだ記録はありません。",13,false,Muted));
        foreach(var s in focusBook.History){var card=new StackPanel();Add(card,Text(s.Title,15,true),Text($"{s.Archived?.ToLocalTime():M/d HH:mm} · 実作業 {FocusSession.Clock(s.TotalSeconds)} · {(s.AllDone?"完了":"未完了あり")}",12,false,Muted));foreach(var st in s.Stages)card.Children.Add(Text($"{(st.State=="done"?"✓":st.State=="deferred"?"未完了":"途中")}  {st.Title}  ·  {(st.OriginalMinutes>0?$"目標 {st.OriginalMinutes}分 / ":"")}{FocusSession.Clock(st.ElapsedSeconds)}",12));p.Children.Add(CardBox(card));}
        p.Children.Add(Tool("trash","記録をすべて削除",()=>{if(MessageBox.Show(w,"保存した作業記録をすべて削除しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;focusBook.History.Clear();SaveFocus();w.Close();}));w.Content=PageScroll(p);w.Show();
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
        focusBook.DisplayMode=1;BuildFocusFloating();focusWindow.UpdateLayout();if(focusOverall!.Parent!=null)throw new InvalidOperationException("focus compact");
        SetFocusRunning(true);focusWindow.Close();if(focusWindow.IsVisible||!focusRunning||!focusTicker.IsEnabled)throw new InvalidOperationException("focus hide continues");
        OpenFocus();if(!focusWindow.IsVisible)throw new InvalidOperationException("focus reopen");
        SetFocusRunning(false);AdvanceFocus(false);ArchiveFocus(false);if(focusBook.History.Count!=1||!focusBook.History[0].AllDone)throw new InvalidOperationException("focus archive");
        var setup=CreateFocusSetup("elapsed","架空計測");setup.Show();setup.UpdateLayout();
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        var start=Walk(setup).OfType<Button>().First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="開始");start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(focusBook.Active?.Mode!="elapsed"||!focusRunning||setup.IsVisible||!IsEnabled)throw new InvalidOperationException("focus setup start");SetFocusRunning(false);AdvanceFocus(false);ArchiveFocus(false);
        focusBook.Active=new FocusSession{Title="架空採点",Mode="reverse",Deadline=DateTimeOffset.Now.AddMinutes(35),ReserveMinutes=5,Stages=new(){new(){Title="採点",TargetMinutes=20,OriginalMinutes=20,ElapsedSeconds=360},new(){Title="確認",TargetMinutes=10,OriginalMinutes=10}}};focusBook.DisplayMode=0;BuildFocusFloating();focusWindow.UpdateLayout();
        if(screenshot!=null){var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(focusWindow.ActualWidth),(int)Math.Ceiling(focusWindow.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(focusWindow);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(Path.GetDirectoryName(screenshot)??"", "m13-floating.png"));encoder.Save(stream);}
        ShowFocusSetup(edit:true);if(focusEditor==null||!IsEnabled||!focusWindow.IsEnabled||focusRunning)throw new InvalidOperationException("nonmodal edit");
        focusEditor.UpdateLayout();
        Button ExpandFirst(Window editor)=>Walk(editor).OfType<Button>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="工程を展開 1");
        TextBox FirstStageName(Window editor)=>Walk(editor).OfType<TextBox>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="工程名 1");
        if(Walk(focusEditor).OfType<TextBox>().Any(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="工程名 1"&&x.IsVisible))throw new InvalidOperationException("stage list initially collapsed");
        ExpandFirst(focusEditor).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));focusEditor.UpdateLayout();var input=FirstStageName(focusEditor);if(!input.IsVisible)throw new InvalidOperationException("stage expand");input.Text="修正後";Walk(focusEditor).OfType<TextBox>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="最短時間 1").Text="12";
        var secondToggle=Walk(focusEditor).OfType<Button>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="工程を展開 2");secondToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));focusEditor.UpdateLayout();if(input.IsVisible||!Walk(focusEditor).OfType<TextBox>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="工程名 2").IsVisible)throw new InvalidOperationException("stage accordion");
        ExpandFirst(focusEditor).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));focusEditor.UpdateLayout();if(FirstStageName(focusEditor).Text!="修正後")throw new InvalidOperationException("stage collapse preserves draft");var apply=Walk(focusEditor).OfType<Button>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="変更を適用");apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(focusBook.Active!.Stages[0].Title!="修正後"||focusBook.Active.Stages[0].ElapsedSeconds!=360||focusBook.Active.Stages[0].FastMinutes!=12||focusEditor!=null)throw new InvalidOperationException("edit preserves elapsed");
        ShowFocusSetup(edit:true);focusEditor!.UpdateLayout();ExpandFirst(focusEditor).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));focusEditor.UpdateLayout();var down=Walk(focusEditor).OfType<Button>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="下へ"&&x.IsEnabled&&x.IsVisible);down.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var applyOrder=Walk(focusEditor).OfType<Button>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="変更を適用");applyOrder.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(focusBook.Active!.Stages[0].Title!="確認"||focusBook.Active.Stages[1].ElapsedSeconds!=360||focusBook.Active.Stages[1].FastMinutes!=12)throw new InvalidOperationException("reorder preserves actual");
        ShowFocusSetup(edit:true);focusEditor!.UpdateLayout();
        if(screenshot!=null){var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(focusEditor.ActualWidth),(int)Math.Ceiling(focusEditor.ActualHeight),96,96,PixelFormats.Pbgra32);bmp.Render(focusEditor);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));using var output=File.Create(Path.Combine(Path.GetDirectoryName(screenshot)??"","m15-stage-blocks.png"));png.Save(output);}
        ExpandFirst(focusEditor).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));focusEditor.UpdateLayout();FirstStageName(focusEditor).Text="取消対象";focusEditor.Close();if(focusBook.Active.Stages[0].Title!="確認")throw new InvalidOperationException("cancel draft isolation");
        focusBook.DisplayMode=2;BuildFocusFloating();focusWindow.UpdateLayout();if(focusWindow.Width>150||focusWindow.WindowStyle!=WindowStyle.None||!IsEnabled||microPopup==null||microPopup.IsOpen||focusPause!.Parent==null)throw new InvalidOperationException("micro window");
        double microHeight=focusWindow.ActualHeight;RevealMicroControls();focusWindow.UpdateLayout();if(!microPopup.IsOpen||Math.Abs(focusWindow.ActualHeight-microHeight)>1)throw new InvalidOperationException("micro hover stable layout");if(microRows.Count!=2||!microRows[0].Label.Text.Contains("確認")||!microRows[1].Time.Text.Contains("目標 20分")||microPlanFinish!.Text.Contains("未定"))throw new InvalidOperationException("hover timeline rows");
        focusBook.Active.Stages[0].FastMinutes=5;RefreshFocus();if(microFastFinish!.Text.Contains("設定")||microFastFinish.Text.Contains("再見積り"))throw new InvalidOperationException("hover fastest");
        focusBook.Active.Accrue(601);RefreshFocus();if(!microPlanFinish.Text.Contains("未定")||!microFastFinish.Text.Contains("再見積り")||!focusForecast!.Text.Contains("暫定")||focusOverrunActions!.Visibility!=Visibility.Visible)throw new InvalidOperationException("hover exhausted estimate");
        var beforeExtend=focusBook.Active.Forecast(DateTimeOffset.Now);focusExtend!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));RefreshFocus();var afterExtend=focusBook.Active.Forecast(DateTimeOffset.Now);
        if(focusBook.Active.StageRemaining<300||afterExtend.NeedsEstimate||afterExtend.Finish<=beforeExtend.Finish||focusOverrunActions.Visibility!=Visibility.Collapsed||!focusDelay!.Text.Contains("%"))throw new InvalidOperationException("extend forecast immediate");
        CloseMicroControls();if(microPopup.IsOpen)throw new InvalidOperationException("micro hide controls");
        if(screenshot!=null){var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(focusWindow.ActualWidth),(int)Math.Ceiling(focusWindow.ActualHeight),96,96,PixelFormats.Pbgra32);bmp.Render(focusWindow);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));using var output=File.Create(Path.Combine(Path.GetDirectoryName(screenshot)??"","m14-micro.png"));png.Save(output);}
        Content=BuildManagementContent("timer");UpdateLayout();
        focusWindow.Close();
    }
}
