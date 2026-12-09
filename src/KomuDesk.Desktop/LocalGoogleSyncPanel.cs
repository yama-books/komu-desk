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
    private void InitLocalGoogleSync()
    {
        if(demo||!GoogleEditBuildEnabled)return;
        try{localGoogleSync=LocalGoogleSyncVault.Load();}
        catch{googleStatus="予定同期情報を読み込めません。書き込みは無効です。";}
    }
    private bool LocalGoogleReady=>GoogleEditBuildEnabled&&!demo&&localGoogleSync!=null&&googleVault!=null&&googleState?.Session.EditMode==true;
    private sealed record LocalSyncFields(CheckBox Enabled,ComboBox Calendar,ComboBox Duration,CheckBox Remember,LocalGoogleLink? Original);
    private LocalSyncFields? AddLocalSyncFields(StackPanel fields,string? id,bool allDay)
    {
        if(!GoogleEditBuildEnabled||demo)return null;
        if(!LocalGoogleReady){fields.Children.Add(Text("Googleにも保存するには、Google連携で所有予定の編集権限を追加してください。",12,false,Muted));return null;}
        var settings=localGoogleSync!;var old=id==null?null:settings.Links.GetValueOrDefault(id);
        var choices=googleState!.Session.Calendars.Where(c=>googleState.Session.SelectedIds.Contains(c.Id)).ToArray();
        var enabled=new CheckBox{Content="Googleカレンダーにも同期",IsChecked=old?.Enabled??(id==null&&settings.DefaultEnabled),IsEnabled=choices.Length>0};
        var calendar=new ComboBox{ItemsSource=choices,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=old?.CalendarId??settings.DefaultCalendar,MinHeight=34};
        if(calendar.SelectedIndex<0&&old==null&&choices.Length==1)calendar.SelectedIndex=0;
        var duration=new ComboBox{ItemsSource=new[]{15,30,60,90,120},SelectedItem=old?.Minutes??settings.DefaultMinutes,MinHeight=34};
        if(duration.SelectedIndex<0)duration.SelectedItem=60;
        var remember=new CheckBox{Content="次回もこの設定を使用",IsChecked=true};
        var options=new StackPanel();Add(options,Text("同期先（所有カレンダーのみ）",12,false,Muted),calendar,Text("時刻付き予定の長さ（分）",12,false,Muted),duration,remember);
        var note=Text("保存・同期は表示した予定名・日付・時刻のみの送信確認です。個人情報は入力しないでください。同期先変更・Google削除は行いません。",12,false,Muted);note.TextWrapping=TextWrapping.Wrap;
        void Toggle(){options.Visibility=enabled.IsChecked==true?Visibility.Visible:Visibility.Collapsed;calendar.IsEnabled=old==null;remember.Visibility=Visibility.Visible;}
        enabled.Click+=(_,_)=>Toggle();Toggle();
        fields.Children.Add(enabled);fields.Children.Add(options);fields.Children.Add(note);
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
        if(localGoogleBusy){error="別の予定を同期中です。終了後に保存してください。";return false;}
        if(fields.Enabled.IsChecked!=true)return true;
        if(!LocalGoogleReady||privateRosterOpen||updateBusy||fields.Calendar.SelectedValue is not string cal||!googleState!.Session.SelectedIds.Contains(cal)||fields.Original!=null&&fields.Original.CalendarId!=cal){error="同期先・権限を確認するか、チェックを外してローカルに保存してください。";return false;}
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
                LocalGoogleSyncVault.Save(state);localGoogleSync=state;return;
            }
            string cal=(string)fields.Calendar.SelectedValue;
            var link=old==null?new LocalGoogleLink(cal,Guid.NewGuid().ToString("N"),minutes,true,"pending",null):old with{Minutes=minutes,Enabled=true,Status="pending"};
            state.Links[item.Id]=link;
            LocalGoogleSyncVault.Save(state);localGoogleSync=state; // durable intent before any network
            var draft=LocalDraft(item,minutes);
            _=SendLocalGoogleAsync(item.Id,link,draft);
        }
        catch{googleStatus="ローカル保存済み・同期情報を保存できません。Googleには送信していません。";}
    }
    private async Task SendLocalGoogleAsync(string localId,LocalGoogleLink link,GoogleEditDraft draft)
    {
        if(!LocalGoogleReady||localGoogleBusy||privateRosterOpen||updateBusy)return;
        localGoogleBusy=true;
        var initial=googleState!;
        try
        {
            googleStatus="ローカル予定を同期中";using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            using var auth=new GoogleCalendarClient();using var client=new OwnedCalendarEditClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
            var access=await auth.EditAccessAsync(initial.Session,ct.Token);
            var result=await client.SyncLocalAsync(link.CalendarId,link.EventId,link.Last,draft,access.Token,initial.Session.SelectedIds,access.Scopes,true,true,ct.Token);
            bool ok=result.State is "applied" or "unchanged"&&result.Observed!=null;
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
        finally{localGoogleBusy=false;try{Render();refreshManagement?.Invoke();}catch{}}
    }
    private string LocalRowSyncState(string id)
    {
        var link=localGoogleSync?.Links.GetValueOrDefault(id);
        if(link==null||!link.Enabled)return "";
        var local=data.Events.Find(e=>e.Id==id);
        if(local==null)return "";
        try{if(link.Status=="synced"&&link.Last!=null&&!OwnedCalendarEditClient.Matches(link.Last.Event,LocalDraft(local,link.Minutes)))return "pending";}
        catch{return "pending";}
        return link.Status;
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
