using System.Net;
using System.Text;
using System.Text.Json;
using KomuDesk.Calendar;
internal static class LocalGoogleSyncCases
{
    const string Cal="fictional-owned@example.invalid",Id="1234567890abcdef1234567890abcdef";
    static string Scopes=>GoogleCalendarClient.CalendarListScope+" "+GoogleCalendarClient.EventsScope+" "+OwnedCalendarEditClient.OwnedScope;
    public static async Task<int> Run()
    {
        int passed=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        async Task Reject(Func<Task> f,string label){try{await f();}catch(InvalidOperationException){Check(true,label);return;}throw new Exception(label);}
        var fake=new Fake();using var c=new OwnedCalendarEditClient(fake);var ct=CancellationToken.None;
        var draft=new GoogleEditDraft("架空予定","2028-04-03","2028-04-04",true);
        Task<GoogleEditResult> Sync(EditableGoogleEvent? prior,GoogleEditDraft d,bool enabled=true,bool confirmed=true,string[]? selected=null)=>c.SyncLocalAsync(Cal,Id,prior,d,"fictional-access",selected??new[]{Cal},Scopes,enabled,confirmed,ct);
        await Reject(()=>Sync(null,draft,false),"local sync disabled");await Reject(()=>Sync(null,draft,true,false),"local sync no consent");await Reject(()=>Sync(null,draft,true,true,Array.Empty<string>()),"local sync unselected");
        Check(fake.Calls==0,"local sync unauthorized no HTTP");
        fake.Role="writer";await Reject(()=>Sync(null,draft),"local sync ownership required");fake.Role="owner";Check(fake.Posts==0,"local sync shared no POST");
        var first=await Sync(null,draft);Check(first.State=="applied"&&first.Observed!.Event.Id==Id&&fake.Posts==1,"local sync create and readback");
        using(var doc=JsonDocument.Parse(fake.Body))Check(doc.RootElement.EnumerateObject().Select(x=>x.Name).Order().SequenceEqual(new[]{"end","id","start","summary"}),"local sync minimal payload");
        Check(!fake.Body.Contains("PRIVATE_")&&fake.OnlyGoogle,"local sync private canary not in request");
        Check((await Sync(null,draft)).State=="unchanged"&&fake.Posts==1,"local sync stable id no duplicate");
        var changed=draft with{Title="架空変更"};
        var update=await Sync(first.Observed,changed);Check(update.State=="applied"&&fake.Patches==1&&fake.Posts==1&&fake.IfMatch=="\"v1\"","local sync conditional update");
        fake.Version++;
        Check((await Sync(update.Observed,draft)).State=="conflict"&&fake.Patches==1,"local sync external version conflict");
        fake.Exists=false;Check((await Sync(update.Observed,draft)).State=="conflict"&&fake.Posts==1,"local sync deleted remote not recreated");
        fake.LoseResponse=true;
        var lost=await Sync(null,draft);Check(lost.State=="unknown"&&fake.Exists&&fake.Posts==2,"local sync ambiguous create retained id");
        fake.LoseResponse=false;
        Check((await Sync(null,draft)).State=="unchanged"&&fake.Posts==2,"local sync retry observes previous create");
        Check((await Sync(null,changed)).State=="conflict"&&fake.Patches==1,"local sync ambiguous prior mismatch never overwrites");
        fake.Exists=false;fake.ReadForbidden=true;await Reject(()=>Sync(null,draft),"local sync permission error not treated as 404");Check(fake.Posts==2,"local sync no write on forbidden read");
        fake.ReadForbidden=false;
        var withMemo=draft with{Description="架空共有メモ"};
        var memoCreated=await Sync(null,withMemo);Check(memoCreated.State=="applied"&&memoCreated.Observed!.Event.Description=="架空共有メモ"&&fake.Body.Contains("description"),"explicit memo create and readback");
        var noMemo=changed with{Description=null};var noMemoUpdated=await Sync(memoCreated.Observed,noMemo);
        Check(noMemoUpdated.State=="applied"&&fake.Description=="架空共有メモ"&&!fake.Body.Contains("description"),"nonshared update preserves remote memo");
        var clear=await Sync(noMemoUpdated.Observed,noMemo with{Description=""});Check(clear.State=="applied"&&fake.Description=="","explicit shared empty memo clears description");
        var legacy=draft with{Title="【完了タスク】架空移行（期限なし）",Description="架空の既存メモ"};
        var legacySaved=await Sync(clear.Observed,legacy);
        var migrated=legacy with{Title="✓ 架空移行",Description=null};
        int posts=fake.Posts,patches=fake.Patches;
        var titleUpdate=await Sync(legacySaved.Observed,migrated);
        using(var doc=JsonDocument.Parse(fake.Body))Check(titleUpdate.State=="applied"&&doc.RootElement.EnumerateObject().Select(x=>x.Name).SequenceEqual(new[]{"summary"})&&fake.Description=="架空の既存メモ"&&fake.Posts==posts&&fake.Patches==patches+1&&fake.Start==legacy.Start&&fake.End==legacy.End,"legacy title migration summary-only patch");
        Check((await Sync(legacySaved.Observed,migrated)).State=="unchanged"&&fake.Patches==patches+1,"legacy title migration idempotent");
        fake.Version++;fake.Title="架空外部変更";
        Check((await Sync(titleUpdate.Observed,migrated)).State=="conflict"&&fake.Patches==patches+1,"legacy migration conflict not overwritten");
        fake.Exists=false;
        Check((await Sync(legacySaved.Observed,migrated)).State=="conflict"&&fake.Posts==posts,"legacy migration missing remote never recreated");
        return passed;
    }
    sealed class Fake:HttpMessageHandler
    {
        public int Posts,Patches,Calls,Version;public bool Exists,LoseResponse,ReadForbidden,OnlyGoogle=true;
        public string Role="owner",Title="",Start="",End="",Body="",IfMatch="",Description="";
        string Json()=>JsonSerializer.Serialize(new{id=Id,etag="\"v"+Version+"\"",summary=Title,description=Description,start=new{date=Start},end=new{date=End},status="confirmed",eventType="default",organizer=new{self=true}});
        static HttpResponseMessage R(string json,HttpStatusCode code=HttpStatusCode.OK)=>new(code){Content=new StringContent(json,Encoding.UTF8,"application/json")};
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)
        {
            Calls++;OnlyGoogle&=r.RequestUri!.Host=="www.googleapis.com";
            if(r.Method==HttpMethod.Get&&r.RequestUri.AbsolutePath.Contains("/calendarList/"))return R(JsonSerializer.Serialize(new{id=Cal,accessRole=Role}));
            if(r.Method==HttpMethod.Get)return ReadForbidden?R("{}",HttpStatusCode.Forbidden):Exists?R(Json()):R("{}",HttpStatusCode.NotFound);
            Body=await r.Content!.ReadAsStringAsync(ct);using var doc=JsonDocument.Parse(Body);var x=doc.RootElement;
            if(r.Method==HttpMethod.Post){Posts++;if(x.GetProperty("id").GetString()!=Id)throw new Exception("unstable id");Exists=true;Version=1;}
            else if(r.Method==HttpMethod.Patch){Patches++;IfMatch=r.Headers.IfMatch.Single().Tag;Version++;}
            else throw new Exception("unexpected method");
            if(x.TryGetProperty("summary",out var t))Title=t.GetString()!;
            if(x.TryGetProperty("description",out var memo))Description=memo.GetString()!;
            if(x.TryGetProperty("start",out var a))Start=a.GetProperty("date").GetString()!;
            if(x.TryGetProperty("end",out var b))End=b.GetProperty("date").GetString()!;
            if(LoseResponse)throw new HttpRequestException("synthetic response lost");
            return R(Json());
        }
    }
}
