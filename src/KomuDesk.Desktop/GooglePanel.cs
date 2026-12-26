using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using KomuDesk.Calendar;
using KomuDesk.Core;
using Microsoft.Win32;

namespace KomuDesk.Desktop;

internal sealed partial class DeskWindow
{
    private GoogleVault? googleVault;
    private GoogleState? googleState;
    private string googleStatus="連携OFF";
    private void InitGoogle()
    {
        if(demo)return;
        googleVault=new GoogleVault();
        try
        {
            googleState=googleVault.Load();
            if(ValidationProfile.Isolated&&googleState!=null)googleState=googleState with{Session=ValidationProfile.Filter(googleState.Session)};
            googleStatus=googleState==null?"連携OFF":"手動同期";
        }
        catch{googleStatus="設定を読み込めません。再認証してください。";}
        InitLocalGoogleSync();
    }
    private void RenderGoogle()
    {
        if(demo){body.Children.Add(Text("Googleカレンダー：デモでは接続しません",11,false,Muted));return;}
        var heading=Horizontal();Add(heading,Text("Googleカレンダー",13,true),Btn("設定・同期",GoogleSettings));body.Children.Add(heading);
        body.Children.Add(Text(googleStatus,11,false,Muted));
        var snapshot=googleState?.Snapshot;
        if(snapshot==null)return;
        body.Children.Add(Text("最終取得 "+snapshot.LastSuccessUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"（保存済み）",11,false,Muted));
        if(string.CompareOrdinal(SchoolData.Iso(day),snapshot.From)<0||string.CompareOrdinal(SchoolData.Iso(day),snapshot.To)>0)
        {body.Children.Add(Text("この日は同期範囲外です。",12,false,Muted));return;}
        var selected=googleState!.Session.SelectedIds;
        var list=snapshot.Events.Where(e=>selected.Contains(e.CalendarId)&&e.OnDate(day)).OrderBy(e=>e.AllDay?0:1).ThenBy(e=>e.DisplayTime(day)).ToList();
        if(list.Count==0)body.Children.Add(Text("保存済み予定なし",12,false,Muted));
        foreach(var e in list)body.Children.Add(Text($"{e.DisplayTime(day)}   {e.Title}",13));
    }
    private FrameworkElement BuildGoogleOverview(Action<Action> modal)
    {
        var p=new StackPanel();Add(p,Text("Google連携",24,true),Text(GoogleEditBuildEnabled&&googleState?.Session.EditMode==true?"所有カレンダーへの予定同期 · 読み取りは手動同期":"予定の読み取り専用 · 手動同期",12,false,Muted));
        var state=new StackPanel();Add(state,Text(googleState==null?"未連携":"認証済み",20,true),Text(demo?"デモ · 通信なし":googleStatus,13,false,Muted),Text("同期対象期間  "+data.YearFrom+" ～ "+data.YearTo,12));
        var snapshot=googleState?.Snapshot;state.Children.Add(Text(snapshot==null?"保存済み予定：未取得":"保存済み予定："+snapshot.Events.Count+"件 / 最終取得 "+snapshot.LastSuccessUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm"),12,false,Muted));p.Children.Add(CardBox(state));
        var steps=new StackPanel();Add(steps,Primary("connection",googleState==null?"Googleカレンダーとつなぐ":"連携・同期設定を開く",()=>modal(GoogleSettings)));((FrameworkElement)steps.Children[0]).HorizontalAlignment=HorizontalAlignment.Left;state.Children.Add(steps);
        var privacy=new StackPanel();Add(privacy,Text("認証情報と取得済み予定はこのPCに保存します。"+(ValidationProfile.PreviewSync?"予定同期は試用機能です。個別チェックまたは一括確認した通常予定・タスクだけ送信します。実際の名列・出欠等を扱う端末での通信検収は未完了です。":GoogleEditBuildEnabled?"所有予定の限定編集は検証モードでのみ利用可能です。":"Googleへの書き込みは無効です。")+" Google Tasks連携は行いません。",13,false,Muted));p.Children.Add(new Expander{Header="データの取り扱い",Content=privacy,Margin=new Thickness(3,8,3,0)});return PageScroll(p);
    }
    private void GoogleSettings()=>GoogleSettings(null);
    private void GoogleSettings(Window? owner)
    {
        if(privateRosterOpen){MessageBox.Show(Front(),"名列の確認画面を閉じてから同期してください。");return;}
        if(localGoogleBusy){MessageBox.Show(Front(),"予定の同期処理中です。");return;}
        if(demo||googleVault==null){MessageBox.Show(Front(),"デモモードでは外部通信を行いません。");return;}
        var w=Dialog(GoogleEditBuildEnabled?"Googleカレンダー・同期設定":"Googleカレンダー・読み取り専用",660,720,false);
        if(owner!=null&&owner!=w)w.Owner=owner;
        var p=new StackPanel{Margin=new Thickness(14)};
        var choices=new StackPanel{Margin=new Thickness(0,6,0,6)};
        var status=Text(googleStatus,13,false,Muted);status.TextWrapping=TextWrapping.Wrap;
        var writeSummary=Text("",12,false,Muted);writeSummary.TextWrapping=TextWrapping.Wrap;
        Button? retryControl=null;
        var selection=new List<(string Id,CheckBox Box)>();
        var buttons=new List<Button>();
        CancellationTokenSource? operation=null;
        Button? reloadControl=null,syncControl=null,disconnectControl=null,stopControl=null;
        Action? refreshFlow=null;
        void ButtonStates(){refreshFlow?.Invoke();bool idle=operation==null;foreach(var b in buttons)b.IsEnabled=idle;if(retryControl!=null)retryControl.IsEnabled=idle&&LocalGoogleReady&&!localGoogleBusy&&!privateRosterOpen&&!updateBusy&&PendingOwnedSyncCount()>0;writeSummary.Text=LocalWriteSummary();if(reloadControl!=null)reloadControl.IsEnabled=idle&&googleState!=null;if(syncControl!=null)syncControl.IsEnabled=idle&&googleState!=null&&selection.Any(x=>x.Box.IsChecked==true);if(disconnectControl!=null)disconnectControl.IsEnabled=idle&&googleState!=null;if(stopControl!=null){stopControl.IsEnabled=!idle;stopControl.Visibility=idle?Visibility.Collapsed:Visibility.Visible;}}
        void Build()
        {
            choices.Children.Clear();selection.Clear();
            if(googleState==null){choices.Children.Add(Text("未連携です。",13));return;}
            foreach(var c in googleState.Session.Calendars)
            {
                var check=new CheckBox{Content=Text(c.Name+(c.AccessRole=="owner"?" · 所有 / 書込可":" · 読取用"),13),IsChecked=googleState.Session.SelectedIds.Contains(c.Id),Margin=new Thickness(0,4,0,4)};
                choices.Children.Add(check);selection.Add((c.Id,check));check.Click+=(_,_)=>ButtonStates();
            }
            if(selection.Count==0)choices.Children.Add(Text(ValidationProfile.Isolated?"所有する専用カレンダー「KOMU DESK 検収用」が1件必要です。":"読み取り可能なカレンダーがありません。",13,false,Muted));
        }
        async Task Run(Func<CancellationToken,Task> task)
        {
            if(operation!=null)return;
            using var cts=new CancellationTokenSource();operation=cts;
            ButtonStates();
            choices.IsEnabled=false;status.Text="処理中…";
            try{await task(cts.Token);status.Text=googleStatus;Build();}
            catch(OperationCanceledException) when(cts.IsCancellationRequested){googleStatus="処理を中止しました。保存済み予定を維持します。";status.Text=googleStatus;}
            catch(Exception ex) when(ex is OperationCanceledException or System.Net.Http.HttpRequestException){googleStatus="Googleにつながりませんでした。インターネットの接続を確認して、もう一度お試しください。保存済みの予定は維持しています。";status.Text=googleStatus;}
            catch(GoogleAuthException ex){googleStatus=ex.Message+" 保存済みの予定は維持しています。";status.Text=googleStatus;}
            catch(Exception){googleStatus="連携処理に失敗しました。保存済みの予定は維持しています。";status.Text=googleStatus;}
            finally{operation=null;ButtonStates();choices.IsEnabled=true;RefreshAutomaticAcademicGoogle();Render();refreshManagement?.Invoke();}
        }
        Button ActionButton(string title,Func<Task> work)
        {
            var icon=title.Contains("解除")?"trash":title.Contains("同期")?"sync":title.Contains("更新")?"sync":title.Contains("ファイル")?"settings":"connection";
            var b=Tool(icon,title,()=>{});b.Margin=new Thickness(2);b.Padding=new Thickness(10,6,10,6);b.MinHeight=34;
            b.Click+=async (_,_)=>await work();buttons.Add(b);return b;
        }
        var configStatus=Text("",12,false,Muted);
        var detailsPanel=new StackPanel{Margin=new Thickness(0,6,0,0)};
        var details=new Expander{Header="開発者・管理者用の認証設定",Content=detailsPanel,Margin=new Thickness(0,8,0,8)};
        void ConfigDisplay()
        {
            try{configStatus.Text=GoogleClientConfig.Resolve(googleState?.Session)==null?"共有用OAuth設定がまだありません。管理者が一度準備してください。":"ブラウザで認証できます。";}
            catch{configStatus.Text="認証設定を読み込めません。詳細設定から再登録してください。";}
        }
        var editAuth=new CheckBox{Content=ValidationProfile.PreviewSync?"このPCの予定をGoogleにも保存できるようにする（試用）":"所有カレンダーの限定編集権限を追加する（検証用）",IsChecked=false,Visibility=GoogleEditBuildEnabled?Visibility.Visible:Visibility.Collapsed};
        var login=ActionButton(googleState==null?"Googleカレンダーと連携する":"Googleで再認証する",async ()=>
        {
            DesktopCredential? credential;
            try{credential=GoogleClientConfig.Resolve(googleState?.Session);}
            catch{status.Text="認証設定を読み込めません。詳細設定から再登録してください。";details.IsExpanded=true;return;}
            if(credential==null){status.Text="この配布版には認証設定がありません。管理者に確認してください。";details.IsExpanded=true;return;}
            bool editing=GoogleEditBuildEnabled&&editAuth.IsChecked==true;
            if(editing&&ValidationProfile.PreviewSync&&MessageBox.Show(w,"この機能は実機通信検収前の試用機能です。機密情報のない環境・所有カレンダーでのみお試しください。学校端末の利用許可を確認してください。名列・出欠等の実データを扱う環境での有効化はまだ行わないでください。","予定同期（試用）",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(MessageBox.Show(w,"既定のブラウザでGoogle公式認証ページを開きます。"+(editing?"所有予定の編集権限を追加します。":"予定の読み取りのみ許可します。")+"既存の連携は成功後に置き換えます。学校の許可を確認して進めてください。","Googleカレンダー連携",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            await Run(async ct=>
            {
                GoogleClientConfig.Save(credential);
                status.Text="ブラウザでアカウントを選択し、アクセスを許可してください。";
                using var client=new GoogleCalendarClient();
                var session=ValidationProfile.Filter(await client.LoginAsync(credential,url=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true}),ct,editing));
                var nextState=new GoogleState(session,null);
                googleVault.Save(nextState);googleState=nextState;
                googleStatus="認証完了。カレンダーを選択して同期してください。";
            });
            ConfigDisplay();
        });
        var configure=ActionButton("管理者のOAuth設定ファイルを読み込む",async ()=>
        {
            var file=new OpenFileDialog{Filter="Google OAuth Desktop JSON (*.json)|*.json",CheckFileExists=true};
            if(file.ShowDialog(w)!=true)return;
            try
            {
                if(MessageBox.Show(w,"このPCにOAuthクライアント設定を登録します。既存の予定・認証セッションは成功した再認証まで維持します。","認証設定",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                GoogleClientConfig.Save(DesktopCredential.Read(file.FileName));
                status.Text="設定を登録しました。上のGoogle認証ボタンを押してください。";
                ConfigDisplay();details.IsExpanded=false;
            }
            catch{status.Text="デスクトップアプリ用OAuth設定を読み込めませんでした。";}
            await Task.CompletedTask;
        });
        Add(detailsPanel,Text("通常は操作不要です。開発者が用意したデスクトップ用JSONを一度登録する場合のみ使用します。ファイルを公開しないでください。",12,false,Muted),configure);
        var reload=ActionButton("カレンダー一覧を更新",async ()=>
        {
            if(googleState==null){status.Text="先に連携してください。";return;}
            await Run(async ct=>{using var client=new GoogleCalendarClient();var session=ValidationProfile.Filter(await client.RefreshListAsync(googleState.Session,ct));var nextState=new GoogleState(session,googleState.Snapshot);googleVault.Save(nextState);googleState=nextState;googleStatus="一覧を更新しました。";});
        });
        var saveSelection=ActionButton("選択を保存",async ()=>{
            if(googleState==null)return;
            var ids=selection.Where(x=>x.Box.IsChecked==true).Select(x=>x.Id).ToList();
            if(ids.Count>20){status.Text="選択できるカレンダーは20件までです。";return;}
            await Run(ct=>{var next=googleState with{Session=googleState.Session with{SelectedIds=ids}};googleVault.Save(next);googleState=next;googleStatus="選択を保存しました。";return Task.CompletedTask;});
        });
        var bulk=ActionButton("既存の予定・タスクを一括同期",()=>{
            if(!LocalGoogleReady){status.Text="先に書き込み権限を追加してください。";return Task.CompletedTask;}
            BulkGoogleSync(w);status.Text=googleStatus;Build();ButtonStates();return Task.CompletedTask;
        });bulk.Visibility=ValidationProfile.PreviewSync?Visibility.Visible:Visibility.Collapsed;
        var sync=ActionButton("選択したカレンダーを同期",async ()=>
        {
            if(googleState==null){status.Text="先に連携してください。";return;}
            var ids=selection.Where(x=>x.Box.IsChecked==true).Select(x=>x.Id).ToList();
            if(ids.Count==0){status.Text="カレンダーを1件以上選択してください。";return;}
            await Run(async ct=>
            {
                var session=googleState.Session with{SelectedIds=ids};
                var from=SchoolData.ParseDate(data.YearFrom);var to=SchoolData.ParseDate(data.YearTo);
                using var client=new GoogleCalendarClient();
                var snapshot=await client.SyncAsync(session,from,to,ct);
                var nextState=new GoogleState(session,snapshot);googleVault.Save(nextState);googleState=nextState;RefreshAutomaticAcademicGoogle();
                var draft=data.Clone();int applied=ApplyAutomatic(draft);if(applied>0)Commit(draft);
                googleStatus="同期成功 · "+snapshot.Events.Count+"件 · 手動同期";
            });
        });
        var disconnect=ActionButton("連携を解除して、このPCの控えも消す",async ()=>
        {
            if(MessageBox.Show(w,"このPCの認証情報と保存済みGoogle予定を削除します。Google側のアクセス許可の取消はGoogleアカウント設定で行ってください。","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            await Run(ct=>{googleVault.Clear();googleState=null;googleStatus="連携OFF";return Task.CompletedTask;});
        });
        var stop=Tool("close","処理を中止",()=>operation?.Cancel());reloadControl=reload;syncControl=sync;disconnectControl=disconnect;stopControl=stop;
        var connectCard=new StackPanel();Add(connectCard,configStatus,editAuth,login,details);var connectStep=new ImportStep(1,"アカウント認証","初回または再認証時に連携します。");connectStep.Body.Children.Add(connectCard);
        var selectCard=new StackPanel();Add(selectCard,choices,sync);var selectStep=new ImportStep(2,"表示するカレンダー","必要なカレンダーを選び、同期します。");selectStep.Body.Children.Add(selectCard);
        var readingOptions=new StackPanel();Add(readingOptions,reload,saveSelection,Text($"同期対象期間：{data.YearFrom} ～ {data.YearTo}",12,false,Muted));selectCard.Children.Add(new Expander{Header="読み取り設定・詳細",Content=readingOptions});
        var retry=ActionButton("同期待ちを確認・再送",()=>{if(LocalGoogleReady&&PendingOwnedSyncCount()>0)BulkGoogleSync(w,true);status.Text=googleStatus;Build();ButtonStates();return Task.CompletedTask;});
        retryControl=retry;retry.Visibility=ValidationProfile.PreviewSync?Visibility.Visible:Visibility.Collapsed;
        writeSummary.Visibility=ValidationProfile.PreviewSync?Visibility.Visible:Visibility.Collapsed;
        var statusCard=new StackPanel();Add(statusCard,status,writeSummary,retry,stop);var statusStep=new ImportStep(3,"同期状態を確認","取得結果と同期待ちを確認します。");statusStep.Body.Children.Add(statusCard);
        var automatic=Btn("今後のタスクを自動同期する設定",()=>{ConfigureTaskSync(w);status.Text=googleStatus;});automatic.Visibility=ValidationProfile.PreviewSync?Visibility.Visible:Visibility.Collapsed;var writeOptions=new StackPanel();Add(writeOptions,automatic,bulk);
        if(LegacyTaskMigrationAvailable)
        {
            var migrate=ActionButton("旧タスク表記を更新（今回限定）",()=>{
                if(!LocalGoogleReady){status.Text="先に書き込み権限を確認してください。";return Task.CompletedTask;}
                BulkGoogleSync(w,legacyTitleOnly:true);status.Text=googleStatus;Build();ButtonStates();return Task.CompletedTask;
            });
            writeOptions.Children.Add(migrate);
        }var writeCard=new Expander{Header="予定・タスクの送信設定",Content=writeOptions,Visibility=ValidationProfile.PreviewSync?Visibility.Visible:Visibility.Collapsed};selectCard.Children.Add(writeCard);buttons.Add(automatic);
        var maintenance=new Expander{Header="連携の解除",Content=disconnect,Margin=new Thickness(5)};
        Add(p,Text(ValidationProfile.Isolated?"Google Calendar · M20検収専用":"Google Calendar",22,true),Text(ValidationProfile.PreviewSync?"予定同期（試用） · 保存・一括確認時に送信":GoogleEditBuildEnabled?"限定編集の検証版 · 操作したときのみ外部通信します。":"読み取り専用 · 操作したときのみ外部通信します。",12,false,Muted),connectStep.Card,selectStep.Card,statusStep.Card,maintenance,Tool("close","閉じる",w.Close));
        w.Closing+=(_,e)=>{if(operation!=null){operation.Cancel();e.Cancel=true;status.Text="中止処理中…";}};
        refreshFlow=()=>{bool linked=googleState!=null;bool ready=linked&&googleState!.Snapshot!=null;connectStep.SetState(linked?"連携済み":"最初にここから",!linked,linked);selectStep.SetState(ready?"選択・再同期":linked?"次の操作":"認証後",linked&&!ready,ready);statusStep.SetState(ready?"結果確認":"同期後",ready,false);};
        Build();ConfigDisplay();ButtonStates();w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};w.ShowDialog();
    }
}
