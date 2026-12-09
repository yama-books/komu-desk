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
    private readonly Queue<(string LocalId,LocalGoogleLink Link,GoogleEditDraft Draft)> localSyncQueue=new();
    private bool localSyncUiTest;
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
        if(!LocalGoogleReady){fields.Children.Add(Text("Googleにも保存するには、Google連携で所有予定の編集権限を追加してください。",12,false,Muted));return null;}
        var settings=localGoogleSync!;var old=id==null?null:settings.Links.GetValueOrDefault(id);
        var choices=googleState!.Session.Calendars.Where(c=>googleState.Session.SelectedIds.Contains(c.Id)&&c.AccessRole=="owner"&&ValidationProfile.AllowsCalendar(c)).ToArray();
        var enabled=new CheckBox{Content="Googleカレンダーにも同期",IsChecked=old?.Enabled??(id==null&&settings.DefaultEnabled),IsEnabled=choices.Length>0||old!=null};
        var calendar=new ComboBox{ItemsSource=choices,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=old?.CalendarId??settings.DefaultCalendar,MinHeight=34};
        if(calendar.SelectedIndex<0&&old==null&&choices.Length==1)calendar.SelectedIndex=0;
        var duration=new ComboBox{ItemsSource=new[]{15,30,60,90,120},SelectedItem=old?.Minutes??settings.DefaultMinutes,MinHeight=34};
        if(duration.SelectedIndex<0)duration.SelectedItem=60;
        var remember=new CheckBox{Content="次回もこの設定を使用",IsChecked=true};
        var options=new StackPanel();Add(options,Text("同期先（所有カレンダーのみ）",12,false,Muted),calendar,Text("時刻付き予定の長さ（分）",12,false,Muted),duration);
        var note=Text("保存・同期は表示した予定名・日付・時刻のみの送信確認です。個人情報は入力しないでください。同期先変更・Google削除は行いません。",12,false,Muted);note.TextWrapping=TextWrapping.Wrap;
        void Toggle(){options.Visibility=enabled.IsChecked==true?Visibility.Visible:Visibility.Collapsed;calendar.IsEnabled=old==null;remember.Visibility=Visibility.Visible;}
        enabled.Click+=(_,_)=>Toggle();Toggle();
        fields.Children.Add(enabled);fields.Children.Add(options);fields.Children.Add(remember);fields.Children.Add(note);
        if(old!=null)fields.Children.Add(Text("前回： "+LocalSyncStatus(old.Status),12,false,Muted));
        return new(enabled,calendar,duration,remember,old);
    }
    private static string LocalSyncStatus(string state)=>state switch{"synced"=>"同期済み","pending"=>"同期待ち","conflict"=>"同期要確認","disabled"=>"ローカルのみ",_=>"同期要確認"};
    private GoogleEditDraft LocalDraft(LocalEvent e,int minutes)
    {
        var day=SchoolData.ParseDate(e.Date);
        if(e.Time=="")return new(e.Title,e.Date,SchoolData.Iso(day.AddDays(1)),true);
        var start=day+SchoolData.ParseTime(e.Time);var end=start.AddMinutes(minutes);
        var zone=TimeZoneInfo.Local;
        if(zone.IsInvalidTime(start)||zone.IsInvalidTime(end)||zone.IsAmbiguousTime(start)||zone.IsAmbiguousTime(end))throw new InvalidOperationException("時刻帯の切り替わりを避けてください。");
        string F(DateTime x)=>new DateTimeOffset(x,zone.GetUtcOffset(x)).ToString("yyyy-MM-dd'T'HH:mm:sszzz",CultureInfo.InvariantCulture);
        return new(e.Title,F(start),F(end),false);
    }
    private bool ValidateLocalSync(LocalSyncFields? fields,LocalEvent item,out string error)
    {
        error="";if(fields==null)return true;
        if(activeLocalSyncId==item.Id){error="この予定の同期中です。終了後に編集してください。";return false;}
        if(fields.Enabled.IsChecked!=true)return true;
        if(!ValidationProfile.AllowsTitle(item.Title)){error="検収版では「KOMU DESK 架空同期検査」「KOMU DESK 架空同期検査（更新）」「KOMU DESK 架空同期検査（時刻）」だけ送信できます。";return false;}
        if(!LocalGoogleReady||privateRosterOpen||updateBusy||fields.Calendar.SelectedValue is not string cal||!googleState!.Session.SelectedIds.Contains(cal)||!googleState.Session.Calendars.Any(c=>c.Id==cal&&c.AccessRole=="owner"&&ValidationProfile.AllowsCalendar(c))||fields.Original!=null&&fields.Original.CalendarId!=cal){error="同期先・権限を確認するか、チェックを外してローカルに保存してください。";return false;}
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
            if(fields.Remember.IsChecked==true){state.DefaultEnabled=enabled;state.DefaultCalendar=fields.Calendar.SelectedValue as string??state.DefaultCalendar;state.DefaultMinutes=minutes;}
            if(!enabled)
            {
                if(old!=null)state.Links[item.Id]=old with{Enabled=false,Status="disabled"};
                if(!demo)LocalGoogleSyncVault.Save(state);localGoogleSync=state;return;
            }
            string cal=(string)fields.Calendar.SelectedValue;
            var link=old==null?new LocalGoogleLink(cal,Guid.NewGuid().ToString("N"),minutes,true,"pending",null):old with{Minutes=minutes,Enabled=true,Status="pending"};
            state.Links[item.Id]=link;
            if(!demo)LocalGoogleSyncVault.Save(state);localGoogleSync=state; // durable intent before any network
            var draft=LocalDraft(item,minutes);
            if(!demo){localSyncQueue.Enqueue((item.Id,link,draft));_=DrainLocalGoogleQueueAsync();}
        }
        catch{googleStatus="ローカル保存済み・同期情報を保存できません。Googleには送信していません。";}
    }
    private async Task DrainLocalGoogleQueueAsync()
    {
        if(demo||localGoogleBusy)return;
        localGoogleBusy=true;
        try
        {
            while(localSyncQueue.TryDequeue(out var queued))
            {
                if(!LocalGoogleReady||privateRosterOpen||updateBusy)continue; // durable pending state, explicit retry
                var local=data.Events.Find(e=>e.Id==queued.LocalId);
                var current=localGoogleSync!.Links.GetValueOrDefault(queued.LocalId);
                if(local==null||current==null||!current.Enabled||current.Status!="pending"||current.EventId!=queued.Link.EventId||current.CalendarId!=queued.Link.CalendarId)continue;
                try
                {
                    if(!ValidationProfile.AllowsTitle(queued.Draft.Title)||!googleState!.Session.Calendars.Any(c=>c.Id==current.CalendarId&&ValidationProfile.AllowsCalendar(c))||LocalDraft(local,current.Minutes)!=queued.Draft)continue; // never send a subsequently edited unconfirmed payload
                    activeLocalSyncId=queued.LocalId;
                    await SendLocalGoogleAsync(queued.LocalId,current,queued.Draft);
                }
                catch{}
                finally{activeLocalSyncId=null;}
            }
        }
        finally{localGoogleBusy=false;try{Render();refreshManagement?.Invoke();}catch{}}
    }
    private async Task SendLocalGoogleAsync(string localId,LocalGoogleLink link,GoogleEditDraft draft)
    {
        var initial=googleState!;
        try
        {
            googleStatus="ローカル予定を同期中";using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            using var auth=new GoogleCalendarClient();using var client=new OwnedCalendarEditClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
            var access=await auth.EditAccessAsync(initial.Session,ct.Token);
            var result=await client.SyncLocalAsync(link.CalendarId,link.EventId,link.Last,draft,access.Token,initial.Session.SelectedIds,access.Scopes,true,true,ct.Token);
            bool ok=(result.State is "applied" or "unchanged")&&result.Observed!=null;
            var state=localGoogleSync!.Copy();
            state.Links[localId]=link with{Status=ok?"synced":result.State=="conflict"?"conflict":"pending",Last=ok?result.Observed:link.Last};
            LocalGoogleSyncVault.Save(state);localGoogleSync=state;
            googleStatus=ok?"ローカル予定をGoogleに同期しました":result.State=="conflict"?"Google側の変更と競合しました。上書きしていません。":"ローカル保存済み・同期待ち。予定を再度開いて保存してください。";
            if(ok&&result.Observed is {} observed&&googleState==initial&&initial.Snapshot is {} cache)
            {
                var events=cache.Events.Where(e=>e.CalendarId!=link.CalendarId||e.Id!=link.EventId).ToList();
                if(Enumerable.Range(0,(SchoolData.ParseDate(cache.To)-SchoolData.ParseDate(cache.From)).Days+1).Any(n=>observed.Event.OnDate(SchoolData.ParseDate(cache.From).AddDays(n))))events.Add(observed.Event);
                var next=initial with{Snapshot=cache with{Events=events}};googleVault!.Save(next);googleState=next;RefreshAutomaticAcademicGoogle();
            }
        }
        catch{googleStatus="ローカル保存済み・同期結果未確認。予定を再度開いて保存してください。";}
        finally{try{Render();refreshManagement?.Invoke();}catch{}}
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
            existing.Enabled.IsChecked=false;AfterLocalSave(existing,e);
            if(localGoogleSync.Links[e.Id].Enabled||localGoogleSync.Links[e.Id].EventId!=link.EventId||localGoogleSync.DefaultEnabled)throw new InvalidOperationException("disable retains link");
            var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"komu-sync-"+Guid.NewGuid().ToString("N")+".bin");
            try
            {
                LocalGoogleSyncVault.Save(path,localGoogleSync);
                if(LocalGoogleSyncVault.Load(path).Links[e.Id].EventId!=link.EventId||System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(path)).Contains("fictional-owned"))throw new InvalidOperationException("sync vault encryption or readback");
            }
            finally{if(System.IO.File.Exists(path))System.IO.File.Delete(path);}
            Content=EventEditor(DateTime.Today,null,()=>{});
        }
        finally{localSyncUiTest=false;data=oldData;googleState=oldState;localGoogleSync=oldSync;}
    }
    private bool IsMirroredGoogle(GoogleEvent e,DateTime date)
    {
        if(localGoogleSync==null)return false;
        foreach(var pair in localGoogleSync.Links)
        {
            var link=pair.Value;
            if(!link.Enabled||link.CalendarId!=e.CalendarId||link.EventId!=e.Id)continue;
            var local=data.Events.Find(x=>x.Id==pair.Key&&x.Date==SchoolData.Iso(date));
            if(local==null)continue;
            try{if(OwnedCalendarEditClient.Matches(e,LocalDraft(local,link.Minutes)))return true;}catch{}
        }
        return false;
    }
}
