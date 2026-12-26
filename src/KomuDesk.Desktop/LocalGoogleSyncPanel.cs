using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using KomuDesk.Calendar;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private LocalGoogleSyncState? localGoogleSync;
    private bool localGoogleBusy;
    private string? activeLocalSyncId;
    private sealed record LocalSyncRequest(string LocalId,LocalGoogleLink Link,GoogleEditDraft Draft,bool AutomaticTask=false,bool LegacyTitleOnly=false);
    private readonly Queue<LocalSyncRequest> localSyncQueue=new();
    private bool AutomaticTaskRequestAllowed(LocalSyncRequest request)=>!request.AutomaticTask||localGoogleSync?.AutoTasksEnabled==true&&localGoogleSync.TaskCalendar==request.Link.CalendarId;
    private bool localSyncUiTest;
    private bool localBulkRunning,localSyncCancel;
    private Action? localSyncProgress;
    private CalendarChoice[] OwnedSyncChoices()=>googleState?.Session.Calendars.Where(c=>c.AccessRole=="owner"&&ValidationProfile.AllowsCalendar(c)).ToArray()??Array.Empty<CalendarChoice>();
    private bool EnsureLocalCalendarSelected(string id)
    {
        if(!LocalGoogleReady||!OwnedSyncChoices().Any(c=>c.Id==id))return false;
        var initial=googleState!;if(initial.Session.SelectedIds.Contains(id))return true;
        if(initial.Session.SelectedIds.Count>=20)return false;
        var session=initial.Session with{SelectedIds=initial.Session.SelectedIds.Append(id).ToList()};
        var next=initial with{Session=session};if(!demo)googleVault!.Save(next);googleState=next;
        return true;
    }
    private void InitLocalGoogleSync()
    {
        if(demo||!GoogleEditBuildEnabled)return;
        try{localGoogleSync=LocalGoogleSyncVault.Load();}
        catch{googleStatus="予定同期情報を読み込めません。書き込みは無効です。";}
    }
    private bool LocalGoogleReady=>GoogleEditBuildEnabled&&(!demo&&googleVault!=null||demo&&localSyncUiTest)&&localGoogleSync!=null&&googleState?.Session.EditMode==true;
    private sealed record LocalSyncFields(CheckBox Enabled,ComboBox Calendar,ComboBox Duration,CheckBox Remember,LocalGoogleLink? Original);
    private LocalSyncFields? AddLocalSyncFields(StackPanel fields,string? id,bool allDay)
    {
        if(!GoogleEditBuildEnabled||demo&&!localSyncUiTest)return null;
        var settings=localGoogleSync??new LocalGoogleSyncState();var old=id==null?null:settings.Links.GetValueOrDefault(id);
        var enabled=new CheckBox{Content="Googleカレンダーにも同期"};
        var calendar=new ComboBox{DisplayMemberPath="Name",SelectedValuePath="Id",MinHeight=34};
        var duration=new ComboBox{ItemsSource=new[]{15,30,60,90,120},SelectedItem=old?.Minutes??settings.DefaultMinutes,MinHeight=34};
        if(duration.SelectedIndex<0)duration.SelectedItem=60;
        var remember=new CheckBox{Content="次回もこの設定を使用",IsChecked=id==null};
        var options=new StackPanel();Add(options,Text("同期先（所有カレンダーのみ）",12,false,Muted),calendar,Text("時刻付き予定の長さ（分）",12,false,Muted),duration);
        var note=Text("保存・同期は表示した予定名・日付・時刻と、共有を選んだメモの送信確認です。個人情報は入力しないでください。同期先変更・Google削除は行いません。",12,false,Muted);
        var reason=Text("",12,false,Muted);
        var open=Btn("Google連携設定を開く",()=>{});
        open.Click+=(_,_)=>{GoogleSettings(Window.GetWindow(fields));Refresh(false);};
        void Toggle(){options.Visibility=enabled.IsChecked==true?Visibility.Visible:Visibility.Collapsed;calendar.IsEnabled=old==null;remember.Visibility=LocalGoogleReady?Visibility.Visible:Visibility.Collapsed;}
        void Refresh(bool initial)
        {
            if(id!=null)old=localGoogleSync?.Links.GetValueOrDefault(id);
            var desired=old?.CalendarId??calendar.SelectedValue as string??localGoogleSync?.DefaultCalendar??"";
            var choices=OwnedSyncChoices();calendar.ItemsSource=choices;calendar.SelectedValue=desired;
            if(calendar.SelectedIndex<0&&old==null&&choices.Length==1)calendar.SelectedIndex=0;
            bool available=LocalGoogleReady&&choices.Length>0;
            enabled.IsEnabled=available||LocalGoogleReady&&old!=null;
            if(initial)enabled.IsChecked=old?.Enabled??(id==null&&settings.DefaultEnabled&&choices.Any(c=>c.Id==settings.DefaultCalendar)&&available);
            if(!available&&old==null)enabled.IsChecked=false;
            reason.Text=!LocalGoogleReady?"Google連携で書き込み権限を有効にしてください。":choices.Length==0?"所有するカレンダーが取得できていません。Google連携でアカウント・カレンダー一覧を確認してください。":old!=null&&calendar.SelectedIndex<0?"以前の同期先にアクセスできません。チェックを外せばこのPCだけに保存できます。":old==null&&calendar.SelectedValue is string id2&&!googleState!.Session.SelectedIds.Contains(id2)?"同期先を選択して保存すると、そのカレンダーも同期対象になります。":"";
            open.Visibility=reason.Text==""?Visibility.Collapsed:Visibility.Visible;
            Toggle();
        }
        enabled.Checked+=(_,_)=>Toggle();enabled.Unchecked+=(_,_)=>Toggle();
        fields.Children.Add(enabled);fields.Children.Add(options);fields.Children.Add(reason);fields.Children.Add(open);fields.Children.Add(remember);fields.Children.Add(note);
        if(old!=null)fields.Children.Add(Text("前回： "+LocalSyncStatus(old.Status),12,false,Muted));
        Refresh(true);
        return new(enabled,calendar,duration,remember,old);
    }
    private static string LocalSyncStatus(string state)=>state switch{"synced"=>"同期済み","pending"=>"同期待ち","conflict"=>"同期要確認","disabled"=>"このPCのみ",_=>"同期要確認"};
    private GoogleEditDraft LocalDraft(LocalEvent e,int minutes)
    {
        var day=SchoolData.ParseDate(e.Date);
        if(e.Time=="")return new GoogleEditDraft(e.Title,e.Date,SchoolData.Iso(day.AddDays(1)),true){Description=e.ShareMemo?e.Memo:null};
        var start=day+SchoolData.ParseTime(e.Time);var end=e.EndTime==""?start.AddMinutes(minutes):day+SchoolData.ParseTime(e.EndTime);
        var zone=TimeZoneInfo.Local;
        if(zone.IsInvalidTime(start)||zone.IsInvalidTime(end)||zone.IsAmbiguousTime(start)||zone.IsAmbiguousTime(end))throw new InvalidOperationException("時刻帯の切り替わりを避けてください。");
        string F(DateTime x)=>new DateTimeOffset(x,zone.GetUtcOffset(x)).ToString("yyyy-MM-dd'T'HH:mm:sszzz",CultureInfo.InvariantCulture);
        return new GoogleEditDraft(e.Title,F(start),F(end),false){Description=e.ShareMemo?e.Memo:null};
    }
    private bool ValidateLocalSync(LocalSyncFields? fields,LocalEvent item,out string error)
    {
        error="";if(fields==null)return true;
        if(activeLocalSyncId==item.Id){error="この予定の同期中です。終了後に編集してください。";return false;}
        if(fields.Enabled.IsChecked!=true)return true;
        if(!ValidationProfile.AllowsTitle(item.Title)){error="検収版では「KOMU DESK 架空同期検査」「KOMU DESK 架空同期検査（更新）」「KOMU DESK 架空同期検査（時刻）」だけ送信できます。";return false;}
        if(!LocalGoogleReady||privateRosterOpen||updateBusy||fields.Calendar.SelectedValue is not string cal||(!googleState!.Session.SelectedIds.Contains(cal)&&googleState.Session.SelectedIds.Count>=20)||!OwnedSyncChoices().Any(c=>c.Id==cal)||localGoogleSync!.Links.TryGetValue(item.Id,out var currentLink)&&currentLink.CalendarId!=cal){error="同期先・権限を確認するか、チェックを外してこのPCだけに保存してください。";return false;}
        try{OwnedCalendarEditClient.ValidateDraft(LocalDraft(item,fields.Duration.SelectedItem is int n?n:60));return true;}
        catch{error="Googleへ同期する予定名・時刻を確認してください。";return false;}
    }
    private void AfterLocalSave(LocalSyncFields? fields,LocalEvent item)
    {
        if(fields==null||localGoogleSync==null)return;
        try
        {
            var state=localGoogleSync.Copy();var old=state.Links.GetValueOrDefault(item.Id);
            bool enabled=fields.Enabled.IsChecked==true;int minutes=fields.Duration.SelectedItem is int n?n:60;
            if(LocalGoogleReady&&fields.Remember.IsChecked==true){state.DefaultEnabled=enabled;state.DefaultCalendar=fields.Calendar.SelectedValue as string??state.DefaultCalendar;state.DefaultMinutes=minutes;}
            if(!enabled)
            {
                if(old!=null)state.Links[item.Id]=old with{Enabled=false,Status="disabled"};
                if(!demo)LocalGoogleSyncVault.Save(state);localGoogleSync=state;return;
            }
            string cal=(string)fields.Calendar.SelectedValue;
            if(!EnsureLocalCalendarSelected(cal)){googleStatus="このPCに保存済み・同期先を保存できません。";return;}
            if(old!=null&&old.CalendarId!=cal){googleStatus="このPCに保存済み・以前の同期先と異なるため送信しません。";return;}
            var link=old==null?new LocalGoogleLink(cal,Guid.NewGuid().ToString("N"),minutes,true,"pending",null):old with{Minutes=minutes,Enabled=true,Status="pending"};
            state.Links[item.Id]=link;
            if(!demo)LocalGoogleSyncVault.Save(state);localGoogleSync=state; // durable intent before any network
            var draft=LocalDraft(item,minutes);
            if(!demo){localSyncQueue.Enqueue(new(item.Id,link,draft));_=DrainLocalGoogleQueueAsync();}
        }
        catch{googleStatus="このPCに保存済み・同期情報を保存できません。Googleには送信していません。";}
    }
    private async Task DrainLocalGoogleQueueAsync()
    {
        if(demo||localGoogleBusy)return;
        localGoogleBusy=true;
        try
        {
            while(!localSyncCancel&&localSyncQueue.TryDequeue(out var queued))
            {
                if(!LocalGoogleReady||privateRosterOpen||updateBusy||!AutomaticTaskRequestAllowed(queued))continue; // durable pending state, explicit retry
                var current=localGoogleSync!.Links.GetValueOrDefault(queued.LocalId);
                if(current==null||!current.Enabled||current.Status!="pending"||current.EventId!=queued.Link.EventId||current.CalendarId!=queued.Link.CalendarId)continue;
                if(queued.LegacyTitleOnly&&(!LegacyTaskMigrationAvailable||current!=queued.Link||LegacyTaskTitleDraft(queued.LocalId,current)!=queued.Draft))continue;
                try
                {
                    if(!ValidationProfile.AllowsTitle(queued.Draft.Title)||!googleState!.Session.Calendars.Any(c=>c.Id==current.CalendarId&&c.AccessRole=="owner"&&ValidationProfile.AllowsCalendar(c))||DraftForSyncKey(queued.LocalId,current)!=queued.Draft)continue; // never send a subsequently edited unconfirmed payload
                    activeLocalSyncId=queued.LocalId;
                    await SendLocalGoogleAsync(queued with{Link=current});
                }
                catch{}
                finally{activeLocalSyncId=null;localSyncProgress?.Invoke();}
                if(localBulkRunning&&localGoogleSync!.Links.GetValueOrDefault(queued.LocalId)?.Status=="pending")break;
            }
        }
        finally{if(localBulkRunning||localSyncCancel)localSyncQueue.Clear();localSyncCancel=false;localGoogleBusy=false;try{Render();refreshManagement?.Invoke();}catch{}}
    }
    private async Task SendLocalGoogleAsync(LocalSyncRequest request)
    {
        var (localId,link,draft,_,_)=request;
        var initial=googleState!;
        try
        {
            googleStatus="予定を同期中";using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            using var auth=new GoogleCalendarClient();using var client=new OwnedCalendarEditClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
            var access=await auth.EditAccessAsync(initial.Session,ct.Token);
            // Recheck immediately before write, after asynchronous credential refresh.
            var current=localGoogleSync?.Links.GetValueOrDefault(localId);
            if(localSyncCancel||!LocalGoogleReady||!AutomaticTaskRequestAllowed(request)||privateRosterOpen||updateBusy||googleState!=initial||current==null||!current.Enabled||current.Status!="pending"||current.CalendarId!=link.CalendarId||current.EventId!=link.EventId||!OwnedSyncChoices().Any(c=>c.Id==link.CalendarId)||DraftForSyncKey(localId,current)!=draft){googleStatus="このPCに保存済み・送信条件が変わりました。同期待ちを確認してください。";return;}
            if(request.LegacyTitleOnly&&(!LegacyTaskMigrationAvailable||current!=link||LegacyTaskTitleDraft(localId,current)!=draft)){googleStatus="旧表記の確認内容が変わりました。再確認してください。";return;}
            // The migration has a verified prior and exactly matching dates, so the existing
            // conditional PATCH path can only alter summary. A missing remote is not recreated.
            var result=await client.SyncLocalAsync(link.CalendarId,link.EventId,link.Last,draft,access.Token,initial.Session.SelectedIds,access.Scopes,true,true,ct.Token);
            bool ok=(result.State is "applied" or "unchanged")&&result.Observed!=null;
            var state=localGoogleSync!.Copy();
            var latest=state.Links.GetValueOrDefault(localId)??link;
            bool changed=latest.Enabled&&DraftForSyncKey(localId,latest)!=draft;
            state.Links[localId]=latest with{Status=!latest.Enabled?"disabled":result.State=="conflict"?"conflict":ok&&!changed?"synced":"pending",Last=ok?result.Observed:link.Last};
            LocalGoogleSyncVault.Save(state);localGoogleSync=state;
            googleStatus=ok?"予定をGoogleに同期しました":result.State=="conflict"?"Google側の変更と競合しました。上書きしていません。":"このPCに保存済み・同期待ち。一括同期の「同期待ちだけ」で確認・再送できます。";
            if(ok&&result.Observed is {} observed&&googleState==initial&&initial.Snapshot is {} cache)
            {
                var events=cache.Events.Where(e=>e.CalendarId!=link.CalendarId||e.Id!=link.EventId).ToList();
                if(Enumerable.Range(0,(SchoolData.ParseDate(cache.To)-SchoolData.ParseDate(cache.From)).Days+1).Any(n=>observed.Event.OnDate(SchoolData.ParseDate(cache.From).AddDays(n))))events.Add(observed.Event);
                var next=initial with{Snapshot=cache with{Events=events}};googleVault!.Save(next);googleState=next;RefreshAutomaticAcademicGoogle();
            }
        }
        catch{googleStatus="このPCに保存済み・同期結果未確認。同期待ちを確認・再送できます。";}
        finally{try{Render();refreshManagement?.Invoke();}catch{}}
    }
    private IEnumerable<KeyValuePair<string,LocalGoogleLink>> ExistingWriteLinks()
    {
        if(localGoogleSync==null||!ValidationProfile.PreviewSync)return Array.Empty<KeyValuePair<string,LocalGoogleLink>>();
        var keys=data.Events.Select(e=>e.Id).Concat(data.Tasks.Select(t=>"task:"+t.Id)).ToHashSet(StringComparer.Ordinal);
        return localGoogleSync.Links.Where(p=>p.Value.Enabled&&keys.Contains(p.Key));
    }
    private (int Pending,int Conflicts) LocalWriteCounts()
    {
        var links=ExistingWriteLinks().ToArray();
        return (links.Count(p=>p.Value.Status=="pending"),links.Count(p=>p.Value.Status=="conflict"));
    }
    private int PendingOwnedSyncCount()
    {
        if(!LocalGoogleReady)return 0;
        var owners=OwnedSyncChoices().Select(c=>c.Id).ToHashSet(StringComparer.Ordinal);
        return ExistingWriteLinks().Count(p=>p.Value.Status=="pending"&&owners.Contains(p.Value.CalendarId));
    }
    private string LocalWriteSummary()
    {
        var (pending,conflicts)=LocalWriteCounts();
        return $"送信：同期待ち {pending}件 / 競合 {conflicts}件"+(!LocalGoogleReady&&pending>0?" · 書き込み権限を確認":pending>PendingOwnedSyncCount()?" · 利用できない同期先あり":"");
    }
    private string LocalRowSyncState(string id)
    {
        var link=localGoogleSync?.Links.GetValueOrDefault(id);
        if(link==null||!link.Enabled)return "";
        var local=data.Events.Find(e=>e.Id==id);
        if(local==null)return "";
        try
        {
            var draft=LocalDraft(local,link.Minutes);
            var cached=googleState?.Snapshot?.Events.FirstOrDefault(e=>e.CalendarId==link.CalendarId&&e.Id==link.EventId);
            if(cached!=null&&link.Status=="synced"&&!OwnedCalendarEditClient.Matches(cached,draft))return "conflict";
            if(link.Status=="synced"&&link.Last!=null&&!OwnedCalendarEditClient.Matches(link.Last.Event,draft))return "pending";
        }
        catch{return "pending";}
        return link.Status;
    }
    internal void CheckLocalGoogleSyncUi()
    {
        if(!demo||!GoogleEditBuildEnabled)throw new InvalidOperationException("validation demo only");
        var oldData=data;var oldState=googleState;var oldSync=localGoogleSync;
        try
        {
            localSyncUiTest=true;data=SchoolData.Empty(DateTime.Today);
            var session=new CalendarSession(new("fictional","fictional"),"fictional",new(){new("fictional-owned",ValidationProfile.Isolated?ValidationProfile.TestCalendar:"架空所有","owner"),new("fictional-read","架空読取","reader")},new(){"fictional-owned","fictional-read"},true,"");
            googleState=new GoogleState(session,null);localGoogleSync=new();
            var container=new StackPanel();var fields=AddLocalSyncFields(container,null,true)!;
            if(fields.Enabled.IsChecked==true||fields.Calendar.Items.Count!=1)throw new InvalidOperationException("default opt-in or ownership filtering");
            fields.Enabled.IsChecked=true;fields.Calendar.SelectedValue="fictional-owned";
            var e=new LocalEvent{Title=ValidationProfile.Isolated?"KOMU DESK 架空同期検査":"架空予定",Date=SchoolData.Iso(DateTime.Today),Time="09:30"};
            if(!ValidateLocalSync(fields,e,out _))throw new InvalidOperationException("local sync validation");
            var candidate=data.Clone();candidate.Events.Add(e);if(!Commit(candidate,false))throw new InvalidOperationException("local commit");
            AfterLocalSave(fields,e);
            var link=localGoogleSync!.Links[e.Id];if(link.Status!="pending"||!link.Enabled||!localGoogleSync.DefaultEnabled)throw new InvalidOperationException("pending intent");
            var next=AddLocalSyncFields(new StackPanel(),null,false)!;
            if(next.Enabled.IsChecked!=true||next.Calendar.SelectedValue as string!="fictional-owned")throw new InvalidOperationException("remember default");
            var existing=AddLocalSyncFields(new StackPanel(),e.Id,false)!;
            if(existing.Calendar.IsEnabled||existing.Enabled.IsChecked!=true)throw new InvalidOperationException("linked edit");
            AfterLocalSave(existing,e);if(localGoogleSync.Links[e.Id].EventId!=link.EventId)throw new InvalidOperationException("stable id");
            existing.Enabled.IsChecked=false;existing.Remember.IsChecked=true;AfterLocalSave(existing,e);
            if(localGoogleSync.Links[e.Id].Enabled||localGoogleSync.Links[e.Id].EventId!=link.EventId||localGoogleSync.DefaultEnabled)throw new InvalidOperationException("disable retains link");
            var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"komu-sync-"+Guid.NewGuid().ToString("N")+".bin");
            try
            {
                LocalGoogleSyncVault.Save(path,localGoogleSync);
                if(LocalGoogleSyncVault.Load(path).Links[e.Id].EventId!=link.EventId||System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(path)).Contains("fictional-owned"))throw new InvalidOperationException("sync vault encryption or readback");
            }
            finally{if(System.IO.File.Exists(path))System.IO.File.Delete(path);}
            CheckBulkLocalSyncUi();
            CheckAutoTaskSyncUi();
            Content=EventEditor(DateTime.Today,null,()=>{});
        }
        finally{localSyncUiTest=false;data=oldData;googleState=oldState;localGoogleSync=oldSync;}
    }
    private bool IsMirroredGoogle(GoogleEvent e,IEnumerable<AgendaRow> visible,bool filtered)
    {
        if(localGoogleSync==null)return false;
        foreach(var pair in localGoogleSync.Links)
        {
            var link=pair.Value;
            if(!link.Enabled||link.CalendarId!=e.CalendarId||link.EventId!=e.Id)continue;
            bool task=pair.Key.StartsWith("task:",StringComparison.Ordinal);var source=task?"task":"local";var key=task?pair.Key[5..]:pair.Key;
            if(!visible.Any(r=>r.Source==source&&r.Key==key)||filtered&&!agendaSources[Array.IndexOf(SourceIds,source)])continue;
            try{var draft=DraftForSyncKey(pair.Key,link);if(draft!=null&&OwnedCalendarEditClient.Matches(e,draft))return true;}catch{}
        }
        return false;
    }
}
