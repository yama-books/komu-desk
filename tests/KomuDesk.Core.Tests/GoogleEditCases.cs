using System.Net;
using System.Text;
using System.Text.Json;
using KomuDesk.Calendar;
using KomuDesk.Core;

internal static class GoogleEditCases
{
    private const string Cal="fictional@example.invalid",EventId="fictional-event";
    private static string Scopes=>GoogleCalendarClient.CalendarListScope+" "+GoogleCalendarClient.EventsScope+" "+OwnedCalendarEditClient.OwnedScope;
    public static async Task<int> Run()
    {
        int passed=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        async Task Reject(Func<Task> run,string label){try{await run();}catch(InvalidOperationException){Check(true,label);return;}throw new Exception(label);}
        var f=new Fake();using var client=new OwnedCalendarEditClient(f);var selected=new[]{Cal};var ct=CancellationToken.None;
        var school=SchoolData.Empty(new DateTime(2026,4,1));SchoolSetup.Register(school,"架空","架空科目",new[]{"A"});
        var canary=new RosterStudent(Guid.NewGuid().ToString("N"),school.YearFrom,school.Classes[0].Id,1,"PRIVATE_NAME_CANARY","","","PRIVATE_CODE_CANARY",Extra:new(){{"PRIVATE_KEY_CANARY","PRIVATE_EXTRA_CANARY"}});
        RosterImport.Validate(new[]{canary});
        var first=await client.ReadAsync(Cal,EventId,"fictional-access",selected,Scopes,true,ct);
        var draft=new GoogleEditDraft("架空変更","2026-04-07","2026-04-08",true);
        var result=await client.ApplyAsync(first,draft,"fictional-access",selected,Scopes,true,true,ct);
        Check(result.State=="applied"&&result.Observed!.Event.Title=="架空変更","edit patch readback");
        Check(f.Patches==1&&f.IfMatch=="\"v1\"","edit exactly one conditional patch");
        using(var doc=JsonDocument.Parse(f.Body))Check(doc.RootElement.EnumerateObject().Select(x=>x.Name).Order().SequenceEqual(new[]{"end","start","summary"}),"edit exact allowlisted payload");
        Check(f.Calls.All(x=>x.Host=="www.googleapis.com")&&!string.Join("|",f.Calls).Contains("PRIVATE_")&&!f.Body.Contains("PRIVATE_"),"edit synthetic private canary absent from HTTP");
        int calls=f.Calls.Count;
        await Reject(()=>client.ReadAsync(Cal,EventId,"fictional-access",selected,Scopes,false,ct),"edit mode disabled");
        await Reject(()=>client.ReadAsync(Cal,EventId,"fictional-access",selected,GoogleCalendarClient.EventsScope,true,ct),"edit insufficient scopes");
        await Reject(()=>client.ReadAsync(Cal,EventId,"fictional-access",Array.Empty<string>(),Scopes,true,ct),"edit unselected refused");
        await Reject(()=>client.ApplyAsync(first,draft,"fictional-access",selected,Scopes,true,false,ct),"edit unconfirmed refused");
        Check(f.Calls.Count==calls,"edit invalid authorization no HTTP");
        var stale=await client.ApplyAsync(first,draft,"fictional-access",selected,Scopes,true,true,ct);
        Check(stale.State=="conflict"&&f.Patches==1,"edit stale preview no patch");
        f.Role="writer";await Reject(()=>client.ReadAsync(Cal,EventId,"fictional-access",selected,Scopes,true,ct),"edit shared calendar refused");f.Role="owner";
        f.Attendees=true;await Reject(()=>client.ReadAsync(Cal,EventId,"fictional-access",selected,Scopes,true,ct),"edit guests refused");f.Attendees=false;
        f.Recurring=true;await Reject(()=>client.ReadAsync(Cal,EventId,"fictional-access",selected,Scopes,true,ct),"edit recurrence refused");f.Recurring=false;
        var next=await client.ReadAsync(Cal,EventId,"fictional-access",selected,Scopes,true,ct);
        f.Conflict=true;var conflict=await client.ApplyAsync(next,draft with{Title="別の架空変更"},"fictional-access",selected,Scopes,true,true,ct);
        Check(conflict.State=="conflict"&&f.Patches==2,"edit 412 no retry");f.Conflict=false;
        f.Fail=true;var unknown=await client.ApplyAsync(next,draft with{Title="別の架空変更"},"fictional-access",selected,Scopes,true,true,ct);
        Check(unknown.State=="unknown"&&f.Patches==3,"edit ambiguous failure no retry");
        await Reject(()=>client.ApplyAsync(next,draft with{End="2026-04-06"},"fictional-access",selected,Scopes,true,true,ct),"edit reversed dates refused");
        using var authClient=new GoogleCalendarClient(new AuthFake());
        var session=new CalendarSession(new("fictional.apps.googleusercontent.com","fictional"),"fictional",new(),new(),true,Scopes);
        Check((await authClient.EditAccessAsync(session,ct)).Scopes==Scopes,"edit refresh explicit granted scopes");
        await Reject(()=>authClient.EditAccessAsync(session with{EditMode=false},ct),"edit refresh read-only session refused");
        return passed;
    }
    private sealed class AuthFake:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{access_token="fictional",scope=Scopes}),Encoding.UTF8,"application/json")});
    }
    private sealed class Fake:HttpMessageHandler
    {
        public string Role="owner",Title="架空予定",Start="2026-04-06",End="2026-04-07",IfMatch="",Body="";
        public bool Attendees,Recurring,Conflict,Fail;public int Patches,Version=1;
        public List<(string Method,string Host,string Path,string Headers)> Calls=new();
        private string Json()=>JsonSerializer.Serialize(new{id=EventId,etag="\"v"+Version+"\"",summary=Title,start=new{date=Start},end=new{date=End},status="confirmed",eventType="default",organizer=new{self=true},attendees=Attendees?new[]{new{email="fictional@example.invalid"}}:Array.Empty<object>(),recurrence=Recurring?new[]{"RRULE:FREQ=WEEKLY"}:Array.Empty<string>()});
        private static HttpResponseMessage Response(string content,HttpStatusCode code=HttpStatusCode.OK)=>new(code){Content=new StringContent(content,Encoding.UTF8,"application/json")};
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)
        {
            var u=r.RequestUri!;Calls.Add((r.Method.Method,u.Host,u.PathAndQuery,r.Headers.ToString()));
            if(r.Method==HttpMethod.Get&&u.AbsolutePath.Contains("/calendarList/"))return Response(JsonSerializer.Serialize(new{id=Cal,accessRole=Role}));
            if(r.Method==HttpMethod.Get)return Response(Json());
            if(r.Method!=HttpMethod.Patch)throw new Exception("unexpected method");
            Patches++;IfMatch=r.Headers.IfMatch.Single().Tag;Body=await r.Content!.ReadAsStringAsync(ct);
            if(Conflict)return Response("{}",HttpStatusCode.PreconditionFailed);
            if(Fail)throw new HttpRequestException("synthetic ambiguous failure");
            using var doc=JsonDocument.Parse(Body);var x=doc.RootElement;
            if(x.TryGetProperty("summary",out var title))Title=title.GetString()!;
            if(x.TryGetProperty("start",out var start))Start=start.GetProperty("date").GetString()!;
            if(x.TryGetProperty("end",out var end))End=end.GetProperty("date").GetString()!;
            Version++;return Response(Json());
        }
    }
}
