using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KomuDesk.Calendar;

public sealed record EditableGoogleEvent(GoogleEvent Event,string Etag);
public sealed record GoogleEditDraft(string Title,string Start,string End,bool AllDay)
{
    // Null leaves the existing Google description untouched.
    public string? Description {get;init;}
}
public sealed record GoogleEditResult(string State,EditableGoogleEvent? Observed);

// Transport-injected; live desktop writes remain behind the explicit validation-build gate.
// No reference to KomuDesk.Core, file paths, roster or arbitrary JSON DTOs.
public sealed class OwnedCalendarEditClient : IDisposable
{
    private const string Api="https://www.googleapis.com/calendar/v3/";
    public const string OwnedScope="https://www.googleapis.com/auth/calendar.events.owned";
    private readonly HttpClient http;
    public OwnedCalendarEditClient(HttpMessageHandler transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        http=new HttpClient(transport){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=2_000_000};
    }
    private static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    public static void VerifyScopes(string granted)
    {
        var scopes=granted.Split(' ',StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        Need(scopes.SetEquals(new[]{GoogleCalendarClient.CalendarListScope,GoogleCalendarClient.EventsScope,OwnedScope}),"必要な所有カレンダー編集権限が確認できません。");
    }
    private static string Id(string s)
    {
        Need(s.Length is >0 and <=1024&&s!="."&&s!=".."&&!s.Any(char.IsControl)&&!s.Contains('/')&&!s.Contains('\\'),"予定IDが不正です。");
        return Uri.EscapeDataString(s);
    }
    private static string Value(JsonElement x,string key)=>x.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()??"":"";
    private static bool True(JsonElement x,string key)=>x.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.True;
    private static bool NonEmpty(JsonElement x,string key)=>x.TryGetProperty(key,out var p)&&p.ValueKind!=JsonValueKind.Null&&(p.ValueKind!=JsonValueKind.Array||p.GetArrayLength()>0);
    private static string Etag(JsonElement x)
    {
        var tag=Value(x,"etag");Need(EntityTagHeaderValue.TryParse(tag,out var parsed)&&parsed!=null&&!parsed.IsWeak&&parsed.Tag!="*","予定の版を確認できません。");
        return tag;
    }
    private static void Allowed(string calendar,IReadOnlyCollection<string> selected,string scopes,bool enabled)
    {
        Need(enabled,"編集モードは無効です。");VerifyScopes(scopes);Need(selected.Contains(calendar),"選択済みカレンダーだけ編集できます。");
    }
    private HttpRequestMessage Request(HttpMethod method,string relative,string access)
    {
        var r=new HttpRequestMessage(method,Api+relative);r.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);return r;
    }
    private async Task<JsonDocument> Get(string relative,string access,CancellationToken ct)
    {
        using var request=Request(HttpMethod.Get,relative,access);using var response=await http.SendAsync(request,ct);
        Need(response.IsSuccessStatusCode,"予定の取得または所有権の確認に失敗しました。");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }
    private async Task<EditableGoogleEvent> ReadCore(string calendar,string eventId,string access,CancellationToken ct)
        =>await ReadOptional(calendar,eventId,access,ct)??throw new InvalidOperationException("予定が見つかりません。");
    private async Task<EditableGoogleEvent?> ReadOptional(string calendar,string eventId,string access,CancellationToken ct)
    {
        string cal=Id(calendar),id=Id(eventId);
        using var role=await Get("users/me/calendarList/"+cal+"?fields=id,accessRole",access,ct);
        Need(Value(role.RootElement,"id")==calendar&&Value(role.RootElement,"accessRole")=="owner","所有カレンダーだけ編集できます。");
        using var request=Request(HttpMethod.Get,"calendars/"+cal+"/events/"+id+"?fields=id,etag,summary,description,start,end,status,eventType,locked,recurrence,recurringEventId,attendees,attendeesOmitted,organizer(self)",access);
        using var response=await http.SendAsync(request,ct);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        Need(response.IsSuccessStatusCode,"予定を取得できません。");
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var x=doc.RootElement;
        Need(Value(x,"id")==eventId&&Value(x,"status")=="confirmed"&&Value(x,"eventType")=="default"&&!True(x,"locked")&&
            !NonEmpty(x,"recurrence")&&!NonEmpty(x,"recurringEventId")&&!NonEmpty(x,"attendees")&&!True(x,"attendeesOmitted")&&
            x.TryGetProperty("organizer",out var organizer)&&True(organizer,"self"),"単発・参加者なし・本人主催の通常予定だけ編集できます。");
        var e=GoogleCalendarClient.ParseEvent(calendar,x)??throw new InvalidOperationException("予定が見つかりません。");
        return new(e,Etag(x));
    }
    public Task<EditableGoogleEvent> ReadAsync(string calendar,string eventId,string access,IReadOnlyCollection<string> selected,string scopes,bool enabled,CancellationToken ct)
    {
        Allowed(calendar,selected,scopes,enabled);return ReadCore(calendar,eventId,access,ct);
    }
    public static void ValidateDraft(GoogleEditDraft draft)
    {
        Need(!string.IsNullOrWhiteSpace(draft.Title)&&draft.Title.Length<=1024&&!draft.Title.Any(char.IsControl),"予定名を確認してください。");
        Need(draft.Description==null||draft.Description.Length<=4000&&draft.Description.All(c=>!char.IsControl(c)||c is '\r' or '\n' or '\t'),"共有メモを確認してください。");
        if(draft.AllDay)
        {
            Need(DateOnly.TryParseExact(draft.Start,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var a)&&DateOnly.TryParseExact(draft.End,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var b)&&a<b,"終日予定は終了日の翌日を指定してください。");
        }
        else
        {
            Need(Offset(draft.Start,out var a)&&Offset(draft.End,out var b)&&a<b,"予定の開始終了時刻・タイムゾーンを確認してください。");
        }
    }
    private static bool Offset(string s,out DateTimeOffset time)
    {
        time=default;return s.Length<=64&&Regex.IsMatch(s,@"(?:Z|[+-][0-9]{2}:[0-9]{2})$")&&DateTimeOffset.TryParse(s,CultureInfo.InvariantCulture,DateTimeStyles.None,out time);
    }
    private static bool SameTime(string a,string b,bool allDay)=>allDay?a==b:Offset(a,out var x)&&Offset(b,out var y)&&x==y;
    private static bool Same(GoogleEvent current,GoogleEditDraft draft)=>current.Title==draft.Title&&(draft.Description==null||current.Description==draft.Description)&&current.AllDay==draft.AllDay&&SameTime(current.Start,draft.Start,draft.AllDay)&&SameTime(current.End,draft.End,draft.AllDay);
    private static Dictionary<string,object?> Time(string value,bool allDay,bool clearOther)
    {
        var result=new Dictionary<string,object?>{{allDay?"date":"dateTime",value}};
        if(clearOther){result[allDay?"dateTime":"date"]=null;result["timeZone"]=null;}
        return result;
    }
    private static Dictionary<string,object> Patch(GoogleEvent old,GoogleEditDraft draft)
    {
        var result=new Dictionary<string,object>();
        if(old.Title!=draft.Title)result["summary"]=draft.Title;
        if(draft.Description!=null&&old.Description!=draft.Description)result["description"]=draft.Description;
        bool changed=old.AllDay!=draft.AllDay;
        if(changed||!SameTime(old.Start,draft.Start,draft.AllDay)||!SameTime(old.End,draft.End,draft.AllDay))
        {
            result["start"]=Time(draft.Start,draft.AllDay,changed);result["end"]=Time(draft.End,draft.AllDay,changed);
        }
        return result;
    }
    private async Task<EditableGoogleEvent?> Observe(string calendar,string id,string access,CancellationToken ct)
    {
        try{return await ReadCore(calendar,id,access,ct);}catch{return null;}
    }
    public async Task<GoogleEditResult> ApplyAsync(EditableGoogleEvent reviewed,GoogleEditDraft draft,string access,IReadOnlyCollection<string> selected,string scopes,bool enabled,bool confirmed,CancellationToken ct)
    {
        var old=reviewed.Event;Allowed(old.CalendarId,selected,scopes,enabled);Need(confirmed,"変更内容の確認が必要です。");ValidateDraft(draft);
        var fresh=await ReadCore(old.CalendarId,old.Id,access,ct);
        if(fresh.Etag!=reviewed.Etag||fresh.Event!=old)return new("conflict",fresh);
        var patch=Patch(old,draft);
        if(patch.Count==0)return new("unchanged",fresh);
        ct.ThrowIfCancellationRequested();
        try
        {
            using var req=Request(HttpMethod.Patch,"calendars/"+Id(old.CalendarId)+"/events/"+Id(old.Id)+"?sendUpdates=none",access);
            req.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(fresh.Etag));
            req.Content=new StringContent(JsonSerializer.Serialize(patch),Encoding.UTF8,"application/json");
            using var response=await http.SendAsync(req,ct);
            if(response.StatusCode==HttpStatusCode.PreconditionFailed)return new("conflict",await Observe(old.CalendarId,old.Id,access,ct));
            if(!response.IsSuccessStatusCode)
            {
                if((int)response.StatusCode>=500||response.StatusCode==HttpStatusCode.RequestTimeout||response.StatusCode==HttpStatusCode.TooManyRequests)return new("unknown",null);
                return new("rejected",null);
            }
            var observed=await Observe(old.CalendarId,old.Id,access,ct);
            return new(observed!=null&&Same(observed.Event,draft)?"applied":"unknown",observed);
        }
        catch(HttpRequestException){return new("unknown",null);}
        catch(OperationCanceledException){return new("unknown",null);}
    }
    // A caller persists the random event id and prior observed version before any transmission.
    // Read first on every attempt; only a verified 404 permits a new POST.
    public async Task<GoogleEditResult> SyncLocalAsync(string calendar,string eventId,EditableGoogleEvent? prior,GoogleEditDraft draft,
        string access,IReadOnlyCollection<string> selected,string scopes,bool enabled,bool confirmed,CancellationToken ct)
    {
        Allowed(calendar,selected,scopes,enabled);Need(confirmed,"個別予定の同期確認が必要です。");ValidateDraft(draft);
        Need(Regex.IsMatch(eventId,@"\A[0-9a-f]{32}\z"),"同期IDを確認してください。");
        Need(prior==null||prior.Event.CalendarId==calendar&&prior.Event.Id==eventId,"同期先の変更はできません。");
        var observed=await ReadOptional(calendar,eventId,access,ct);
        if(observed!=null)
        {
            if(Same(observed.Event,draft))return new("unchanged",observed);
            if(prior==null||prior.Etag!=observed.Etag||prior.Event!=observed.Event)return new("conflict",observed);
            return await ApplyAsync(prior,draft,access,selected,scopes,enabled,confirmed,ct);
        }
        if(prior!=null)return new("conflict",null); // remote deletion is not recreated automatically
        ct.ThrowIfCancellationRequested();
        try
        {
            using var req=Request(HttpMethod.Post,"calendars/"+Id(calendar)+"/events?sendUpdates=none",access);
            var payload=new Dictionary<string,object>{
                ["id"]=eventId,["summary"]=draft.Title,["start"]=Time(draft.Start,draft.AllDay,false),["end"]=Time(draft.End,draft.AllDay,false)
            };
            if(draft.Description!=null)payload["description"]=draft.Description;
            req.Content=new StringContent(JsonSerializer.Serialize(payload),Encoding.UTF8,"application/json");
            using var response=await http.SendAsync(req,ct);
            if(response.StatusCode==HttpStatusCode.Conflict)
            {
                var current=await Observe(calendar,eventId,access,ct);
                return new(current!=null&&Same(current.Event,draft)?"unchanged":"conflict",current);
            }
            if(!response.IsSuccessStatusCode)
                return new((int)response.StatusCode>=500||response.StatusCode==HttpStatusCode.RequestTimeout||response.StatusCode==HttpStatusCode.TooManyRequests?"unknown":"rejected",null);
            var readback=await Observe(calendar,eventId,access,ct);
            return new(readback!=null&&Same(readback.Event,draft)?"applied":"unknown",readback);
        }
        catch(HttpRequestException){return new("unknown",null);}
        catch(OperationCanceledException){return new("unknown",null);}
    }
    public static bool Matches(GoogleEvent e,GoogleEditDraft d)=>Same(e,d);
    public void Dispose()=>http.Dispose();
}
