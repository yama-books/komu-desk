using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    internal string? PendingUpdate {get;private set;}
    private UpdateOffer? availableUpdate;
    private bool updateBusy;
    private Button? updateBadge;
    private UpdateCheckState updateState=UpdateCheckState.Empty;
    private bool HasUpdateNotice=>!demo&&(availableUpdate!=null||updateState.HasNewer(UpdateInstall.Current));
    private static string HistoryPath=>Path.Combine(Path.GetDirectoryName(UpdateOptIn)!,"update-check.txt");
    private void RefreshUpdateNotice(){if(updateBadge!=null){updateBadge.Visibility=HasUpdateNotice?Visibility.Visible:Visibility.Collapsed;footerStatus.Visibility=HasUpdateNotice||!demo?Visibility.Collapsed:Visibility.Visible;UpdateGoogleBadge();}}
    private void SaveHistory(){try{Directory.CreateDirectory(Path.GetDirectoryName(HistoryPath)!);var tmp=HistoryPath+".tmp";File.WriteAllText(tmp,updateState.ToStorage());File.Move(tmp,HistoryPath,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
    private string HistoryLabel()=>"最終確認成功："+(updateState.Success?.ToLocalTime().ToString("yyyy/MM/dd HH:mm")??"未確認")+"\n最終確認試行："+(updateState.Attempt?.ToLocalTime().ToString("yyyy/MM/dd HH:mm")??"未確認");
    private static string UpdateOptIn=>Path.Combine(ValidationProfile.AppRoot,"update-enabled");
    private bool AutoUpdate=>!demo&&!ValidationProfile.Isolated&&!ValidationProfile.TestProfile&&File.Exists(UpdateOptIn);
    private void InitUpdates()
    {
        if(demo||ValidationProfile.Isolated||ValidationProfile.TestProfile)return;
        try{if(File.Exists(HistoryPath)&&new FileInfo(HistoryPath).Length<=512)updateState=UpdateCheckState.Read(File.ReadAllText(HistoryPath));}catch(IOException){}catch(UnauthorizedAccessException){}
        RefreshUpdateNotice();
        if(AutoUpdate&&updateState.IsDue(DateTimeOffset.UtcNow))Loaded+=async (_,_)=>await CheckUpdates();
    }
    private async Task CheckUpdates()
    {
        if(demo||ValidationProfile.Isolated||ValidationProfile.TestProfile||updateBusy||localGoogleBusy||!AutoUpdate||privateRosterOpen)return;
        updateBusy=true;updateStatus="更新を確認しています…";NotifyUpdatePage();
        availableUpdate=null;
        var now=DateTimeOffset.UtcNow;
        try
        {
            using var client=new UpdateClient();using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            availableUpdate=await client.Check(UpdateInstall.Current,ct.Token);
            updateState=updateState.Succeeded(now,availableUpdate?.Tag??"");updateStatus=availableUpdate==null?"現在の評価版が最新です。":"新しい版があります";
        }
        catch{updateState=updateState.Failed(now);updateStatus="更新確認に失敗しました。再確認できます。";}
        finally{SaveHistory();updateBusy=false;RefreshUpdateNotice();NotifyUpdatePage();}
    }
    private CancellationTokenSource? updateOperation;
    private string? stagedUpdate;
    private string updateStatus="",updatePhase="";
    private double updatePercent;
    private bool updateIndeterminate,updateShowProgress;
    private UpdateStep updateStep;
    private long updateBytes;
    private bool updateCancelRequested;
    private int updateGeneration;
    private void CancelInlineUpdate(){if(updateOperation==null||updateCancelRequested)return;updateCancelRequested=true;updateStatus="中止しています…";updatePhase="処理を安全に終了しています。現在の版はそのままです。";NotifyUpdatePage();updateOperation.Cancel();}
    private void BeginStageFeedback(){updateStep=0;updateBytes=0;updateStatus="更新の準備中";updatePhase="配布情報を確認しています…";updatePercent=0;updateShowProgress=true;updateIndeterminate=true;NotifyUpdatePage();}
    private void StageFeedback(UpdateStageProgress value,long size,int generation)
    {
        if(generation!=updateGeneration||!updateBusy||stagedUpdate!=null||updateCancelRequested||value.Step<updateStep)return;
        if(value.Step==UpdateStep.Download&&value.Bytes<updateBytes)return;
        updateStep=value.Step;updateBytes=Math.Max(updateBytes,value.Bytes);
        updateShowProgress=true;updateIndeterminate=value.Step!=UpdateStep.Download;
        updatePercent=value.Step<UpdateStep.Download?0:value.Step==UpdateStep.Download?Math.Clamp(updateBytes*100.0/size,0,100):100;
        updateStatus=value.Step switch{UpdateStep.Checksum=>"更新の準備中",UpdateStep.Download=>"ダウンロード中",_=>"ダウンロード完了 · 更新の準備中"};
        updatePhase=value.Step switch{
            UpdateStep.Checksum=>"配布ファイルの確認情報を取得しています…",
            UpdateStep.Download=>$"{updateBytes/1_000_000.0:0.0} / {size/1_000_000.0:0.0} MB  （{updatePercent:0}%）",
            UpdateStep.Received=>"受信完了。ファイルを保存しています…",
            UpdateStep.Verify=>"1/4  ファイルの整合性を確認しています…",
            UpdateStep.Extract=>"2/4  新しい版を展開しています…",
            UpdateStep.Probe=>"3/4  新しい版が起動できるか確認しています…（最大30秒）",
            UpdateStep.Place=>"4/4  新しい版を配置しています…",
            _=>"最後の整理をしています…"};
        NotifyUpdatePage();
    }
    private Action? updatePageChanged;
    private void NotifyUpdatePage()=>updatePageChanged?.Invoke();
    private void Updates()=>OpenManagement("updates");
    private async Task RunInlineUpdate(Func<CancellationToken,Task> operation)
    {
        if(demo||ValidationProfile.Isolated||ValidationProfile.TestProfile||updateBusy||localGoogleBusy||privateRosterOpen)return;
        using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        updateOperation=ct;updateBusy=true;updateCancelRequested=false;updateGeneration++;updateStatus="";NotifyUpdatePage();
        try{await operation(ct.Token);}
        catch(OperationCanceledException){updateStatus=updateCancelRequested?"更新を中止しました。現在の版は維持されています。":"時間がかかりすぎたため、更新を中止しました。現在の版は維持されています。";updatePhase="";}
        catch(Exception e){updateStatus="更新できませんでした。現在の版はそのままです。";updatePhase=e switch{TimeoutException=>"試験起動が時間内に完了しませんでした。",System.Net.Http.HttpRequestException=>"配布元につながりませんでした。インターネットの接続を確認して、もう一度お試しください。",IOException or UnauthorizedAccessException=>"ファイルを保存できませんでした。空き容量を確認して、もう一度お試しください。",_=>"もう一度お試しください。"};}
        finally{updateOperation=null;updateBusy=false;updateCancelRequested=false;updateIndeterminate=false;updateShowProgress=stagedUpdate!=null;NotifyUpdatePage();RefreshUpdateNotice();}
    }
    private void ApplyStagedUpdate()
    {
        if(demo||ValidationProfile.Isolated||ValidationProfile.TestProfile||updateBusy||localGoogleBusy||privateRosterOpen||stagedUpdate==null||!UpdateInstall.IsManaged(stagedUpdate,out var version)||version<=UpdateInstall.Current)return;
        PendingUpdate=stagedUpdate;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            // Keep management visible if saving fails. Owner closing closes owned windows only on success.
            Close();
            if(!closing){PendingUpdate=null;updateStatus="保存できなかったため再起動しませんでした。再試行できます。";NotifyUpdatePage();}
        }));
    }
    private FrameworkElement BuildUpdateContent(bool heading=true)
    {
        var panel=new StackPanel();
        if(heading)Add(panel,Text("アップデート",24,true));
        var card=new StackPanel();
        var versionLabel=Text("v"+UpdateInstall.Current.ToString(3),23,true);var progressSteps=new ContentControl();int lastStep=-1;
        var status=Text("",14,true);status.TextWrapping=TextWrapping.Wrap;
        var detail=Text("",12,false,Muted);detail.TextWrapping=TextWrapping.Wrap;
        var phase=Text("",12,false,Muted);phase.TextWrapping=TextWrapping.Wrap;
        var progress=new ProgressBar{Height=8,Minimum=0,Maximum=100,Foreground=Ink,Margin=new Thickness(0,8,0,5)};
        var history=Text("",11,false,Muted);
        var actions=new WrapPanel();
        var check=Tool("sync","今すぐ確認",()=>{});
        var download=Primary("update","ダウンロード",()=>{});
        var restart=Primary("update","再起動して適用",ApplyStagedUpdate);
        var cancel=Tool("close","中止",CancelInlineUpdate);
        var opt=new CheckBox{Content="起動時に新しい版を自動確認",IsChecked=AutoUpdate,Margin=new Thickness(0,8,0,8)};
        var retention=new ComboBox{Margin=new Thickness(0,4,0,4),MinHeight=32,MaxWidth=320,HorizontalAlignment=HorizontalAlignment.Left};
        foreach(var label in new[]{"旧版を残さない","1つ前を保持（推奨）","2つ前まで保持","すべて保持・自動整理OFF"})retention.Items.Add(label);
        retention.SelectedIndex=data.Display.UpdateKeepPrevious is >=0 and <=2?data.Display.UpdateKeepPrevious:3;
        System.Windows.Automation.AutomationProperties.SetName(check,"更新確認");
        System.Windows.Automation.AutomationProperties.SetName(download,"更新ダウンロード");
        System.Windows.Automation.AutomationProperties.SetName(restart,"更新再起動");
        System.Windows.Automation.AutomationProperties.SetName(progress,"更新進捗");
        System.Windows.Automation.AutomationProperties.SetName(status,"更新状態");
        System.Windows.Automation.AutomationProperties.SetName(phase,"更新工程");
        void Display()
        {
            bool staged=stagedUpdate!=null;int currentStep=staged?2:availableUpdate!=null?1:0;
            if(lastStep!=currentStep){progressSteps.Content=StepProgress(currentStep,"新版を確認","取得・検証","再起動して適用");lastStep=currentStep;}
            status.Text=updateStatus!=""?updateStatus:staged?"更新の準備ができました":availableUpdate!=null?"新しい版があります":HasUpdateNotice?"新版あり・再確認してください":"更新を確認できます";
            detail.Text=availableUpdate!=null?$"v{availableUpdate.Version.ToString(3)}  ·  約 {availableUpdate.Size/1_000_000.0:0.0} MB":"更新はGitHubから取得します";
            phase.Text=updatePhase;history.Text=HistoryLabel();
            progress.Value=Math.Clamp(updatePercent,0,100);progress.IsIndeterminate=updateIndeterminate;progress.Visibility=updateShowProgress?Visibility.Visible:Visibility.Collapsed;
            check.IsEnabled=!demo&&!updateBusy&&!staged;
            download.IsEnabled=!demo&&!updateBusy&&!staged&&availableUpdate!=null;
            download.Visibility=availableUpdate!=null&&!staged?Visibility.Visible:Visibility.Collapsed;
            restart.Visibility=staged?Visibility.Visible:Visibility.Collapsed;restart.IsEnabled=!demo&&!updateBusy&&staged;
            cancel.Visibility=updateBusy&&updateOperation!=null?Visibility.Visible:Visibility.Collapsed;cancel.IsEnabled=!updateCancelRequested&&updateStep!=UpdateStep.Finish;
            opt.IsEnabled=!demo&&!updateBusy;retention.IsEnabled=!demo&&!updateBusy;
        }
        opt.Click+=(_,_)=>{try{if(opt.IsChecked==true){Directory.CreateDirectory(Path.GetDirectoryName(UpdateOptIn)!);File.WriteAllText(UpdateOptIn,"enabled");}else if(File.Exists(UpdateOptIn))File.Delete(UpdateOptIn);}catch{opt.IsChecked=AutoUpdate;updateStatus="自動確認の設定を保存できませんでした。";NotifyUpdatePage();}};
        retention.SelectionChanged+=(_,_)=>{if(demo)return;var d=data.Clone();d.Display.UpdateKeepPrevious=retention.SelectedIndex==3?-1:retention.SelectedIndex;if(!Commit(d)){updateStatus="旧版保持設定を保存できませんでした。";NotifyUpdatePage();}};
        check.Click+=async (_,_)=>await RunInlineUpdate(async ct=>{
            updateStep=0;updateStatus="更新を確認しています…";updatePhase="";availableUpdate=null;updateShowProgress=true;updateIndeterminate=true;NotifyUpdatePage();
            var now=DateTimeOffset.UtcNow;
            try{using var client=new UpdateClient();availableUpdate=await client.Check(UpdateInstall.Current,ct);updateState=updateState.Succeeded(now,availableUpdate?.Tag??"");updateStatus=availableUpdate==null?"現在の評価版が最新です。":"新しい版があります";}
            catch{updateState=updateState.Failed(now);throw;}
            finally{SaveHistory();}
        });
        download.Click+=async (_,_)=>{
            var offer=availableUpdate;if(offer==null||stagedUpdate!=null)return;
            await RunInlineUpdate(async ct=>{
                BeginStageFeedback();int generation=updateGeneration;
                // Capture the UI dispatcher for progress only; all network, filesystem and probe work stays off the UI thread.
                var progress=new Progress<UpdateStageProgress>(p=>StageFeedback(p,offer.Size,generation));
                stagedUpdate=await Task.Run(async ()=>{using var client=new UpdateClient();return await client.Stage(offer,ct,progress);},ct);
                updateIndeterminate=false;updatePercent=100;updateStatus="更新の準備ができました";updatePhase="ダウンロード・検証・準備完了。再起動すると新しい版に切り替わります。";
            });
        };
        Add(actions,check,download,restart,cancel);
        Add(card,Text("現在のバージョン",12,false,Muted),versionLabel,progressSteps,Hairline(),status,detail,progress,phase,actions,history);
        panel.Children.Add(CardBox(card));
        var prefs=new StackPanel();Add(prefs,Text("更新設定",16,true),opt,Text("自動確認は起動時のみ。成功後12時間、失敗後1時間は再確認しません。",12,false,Muted),Hairline(),Text("旧版の保持",13,true),retention,Text("正常終了後に更新管理下の旧版だけを整理します。授業・名列・出欠データは対象外です。",12,false,Muted));panel.Children.Add(CardBox(prefs));
        var safety=new StackPanel();Add(safety,Text("適用前にご確認ください",13,true),Text("未署名の評価版です。学校の許可がある環境で使用してください。ダウンロードだけでは切り替わりません。検証後に「再起動して適用」を押すと、現在のデータを保存して終了します。校務データやGoogle認証情報は送信しません。",12,false,Muted));panel.Children.Add(CardBox(safety));
        panel.Loaded+=(_,_)=>{updatePageChanged=Display;Display();};
        panel.Unloaded+=(_,_)=>{if(updatePageChanged==Display)updatePageChanged=null;};
        updatePageChanged=Display;Display();return panel;
    }
    internal void CheckInlineUpdatePage()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(System.Windows.Media.VisualTreeHelper.GetChild(node,i)))yield return child;}
        T Find<T>(string name) where T:FrameworkElement=>Walk(this).OfType<T>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)==name);
        if(Find<Button>("更新確認").IsEnabled||Find<Button>("更新ダウンロード").Visibility!=Visibility.Collapsed)throw new InvalidOperationException("demo update network guard");
        availableUpdate=new UpdateOffer("v0.1.22-preview",new Version(0,1,22),76000000,"");
        updateBusy=true;updateShowProgress=true;updatePercent=42;updatePhase="架空ダウンロード";NotifyUpdatePage();UpdateLayout();
        if(Find<ProgressBar>("更新進捗").Value!=42||Find<Button>("更新ダウンロード").Visibility!=Visibility.Visible)throw new InvalidOperationException("inline progress");
        managementPage="home";refreshManagement?.Invoke();UpdateLayout();
        managementPage="updates";refreshManagement?.Invoke();UpdateLayout();
        if(Find<ProgressBar>("更新進捗").Value!=42)throw new InvalidOperationException("inline navigation preserves operation");
        BeginStageFeedback();int generation=++updateGeneration;long size=availableUpdate.Size;
        StageFeedback(new(UpdateStep.Download,size/2),size,generation);UpdateLayout();
        if(Find<ProgressBar>("更新進捗").Value!=50||Find<ProgressBar>("更新進捗").IsIndeterminate)throw new InvalidOperationException("download progress");
        StageFeedback(new(UpdateStep.Received,size),size,generation);UpdateLayout();
        if(!Find<TextBlock>("更新状態").Text.Contains("ダウンロード完了")||!Find<ProgressBar>("更新進捗").IsIndeterminate)throw new InvalidOperationException("download completion feedback");
        foreach(var step in new[]{UpdateStep.Verify,UpdateStep.Extract,UpdateStep.Probe,UpdateStep.Place,UpdateStep.Finish}){StageFeedback(new(step),size,generation);UpdateLayout();if(!Find<ProgressBar>("更新進捗").IsIndeterminate||!Find<TextBlock>("更新状態").Text.Contains("ダウンロード完了"))throw new InvalidOperationException("post download stage "+step);}
        string last=Find<TextBlock>("更新工程").Text;StageFeedback(new(UpdateStep.Download,size/3),size,generation);StageFeedback(new(UpdateStep.Checksum),size,generation-1);UpdateLayout();if(Find<TextBlock>("更新工程").Text!=last)throw new InvalidOperationException("stale progress regressed phase");
        managementPage="home";refreshManagement?.Invoke();UpdateLayout();managementPage="updates";refreshManagement?.Invoke();UpdateLayout();if(Find<TextBlock>("更新工程").Text!=last)throw new InvalidOperationException("phase navigation");
        updateBusy=false;stagedUpdate="fictional";updatePercent=100;updateIndeterminate=false;updatePhase="架空検証完了";NotifyUpdatePage();UpdateLayout();
        if(Find<Button>("更新再起動").Visibility!=Visibility.Visible||Find<Button>("更新再起動").IsEnabled)throw new InvalidOperationException("inline restart state");
        if(Application.Current.Windows.Cast<Window>().Count()!=1)throw new InvalidOperationException("unexpected update window");
    }
}
