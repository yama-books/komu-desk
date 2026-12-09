using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KomuDesk.Calendar;

// Separate probe: no Core/Desktop/Vault references, no real application data or stored user tokens.
// Only a fixed synthetic event on a newly created, explicitly selected owned test calendar.
internal static class Program
{
    const string CalendarName="KOMU DESK 検収用";
    const string Title="KOMU DESK 架空同期検査";
    const string Changed="KOMU DESK 架空同期検査（更新）";
    static void Need(bool ok){if(!ok)throw new InvalidOperationException("検査条件に一致しません。");}
    static string Date(DateTime d)=>d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    static DesktopCredential Credential(string path)
    {
        if(!path.EndsWith(".bin",StringComparison.OrdinalIgnoreCase))return DesktopCredential.Read(path);
        if(new FileInfo(path).Length>65536)throw new InvalidDataException();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{using var stream=new MemoryStream(bytes,false);return DesktopCredential.Read(stream);}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding=Encoding.UTF8;
        if(args.SequenceEqual(new[]{"--self-test"}))
        {
            using var guard=new Guard();
            Need(guard.ValidBody("{\"id\":\"0123456789abcdef0123456789abcdef\",\"summary\":\""+Title+"\",\"start\":{\"date\":\"2030-01-01\"},\"end\":{\"date\":\"2030-01-02\"}}",true));
            Need(!guard.ValidBody("{\"summary\":\"PRIVATE_NAME_CANARY\",\"start\":{\"date\":\"2030-01-01\"}}",false));
            Need(!guard.ValidBody("{\"summary\":\""+Title+"\",\"description\":\"PRIVATE_EXTRA_CANARY\"}",false));
            Console.WriteLine("Offline guard PASS; no network.");return 0;
        }
        if(args.Length!=0||Console.IsInputRedirected)return 2;
        var checks=new List<string>();var started=DateTimeOffset.UtcNow;
        int exit=1;
        try
        {
            Console.WriteLine("KOMU DESK Google同期 実機検収用（通常版とは別の検査ツール）");
            Console.WriteLine("校務端末での利用が許可されている場合のみ実行してください。Googleに専用の空の所有カレンダー「"+CalendarName+"」を作成してください。");
            Console.WriteLine("普段の予定、名列、成績、出欠は読み込みません。検査用予定1件だけを作成・更新します。削除は行いません。");
            Console.Write("続行する場合は TEST と入力：");if(Console.ReadLine()!="TEST")return 2;
            string defaultFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOMU DESK","oauth-client.bin");
            Console.WriteLine("既存のOAuthクライアント設定だけを読み込む場合は Enter。別のデスクトップOAuth JSONの場合はファイルのパスを入力してください。");
            Console.Write("OAuth設定：");string path=(Console.ReadLine()??"").Trim().Trim('"');
            if(path=="")path=defaultFile;
            var credential=Credential(path);
            using var authGuard=new Guard();using var auth=new GoogleCalendarClient(authGuard);
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(8));var ct=timeout.Token;
            var session=await auth.LoginAsync(credential,url=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true}),ct,true);
            checks.Add("oauth_owned_scope_pass");
            var matches=session.Calendars.Where(c=>c.Name==CalendarName&&c.AccessRole=="owner").ToArray();
            Need(matches.Length==1);var calendar=matches[0].Id;
            var selected=new[]{calendar};var access=await auth.EditAccessAsync(session,ct);
            checks.Add("owned_test_calendar_pass");
            Console.WriteLine("専用検査カレンダーの所有権を確認しました。明日の架空終日予定を1件作成し、続いて同じ予定名を変更します。");
            Console.Write("Googleへの送信に同意する場合は SEND と入力：");if(Console.ReadLine()!="SEND")return 2;
            using var editGuard=new Guard();using var client=new OwnedCalendarEditClient(editGuard);
            var id=Guid.NewGuid().ToString("N");var day=DateTime.Today.AddDays(1);
            var draft=new GoogleEditDraft(Title,Date(day),Date(day.AddDays(1)),true);
            var created=await client.SyncLocalAsync(calendar,id,null,draft,access.Token,selected,access.Scopes,true,true,ct);
            Need(created.State=="applied"&&created.Observed!=null&&editGuard.Writes==1);checks.Add("create_readback_pass");
            var repeat=await client.SyncLocalAsync(calendar,id,null,draft,access.Token,selected,access.Scopes,true,true,ct);
            Need(repeat.State=="unchanged"&&repeat.Observed!=null&&editGuard.Writes==1);checks.Add("same_id_retry_no_duplicate_pass");
            var changed=draft with{Title=Changed};
            var updated=await client.SyncLocalAsync(calendar,id,created.Observed,changed,access.Token,selected,access.Scopes,true,true,ct);
            Need(updated.State=="applied"&&updated.Observed!=null&&editGuard.Writes==2);checks.Add("conditional_update_readback_pass");
            var conflict=await client.SyncLocalAsync(calendar,id,created.Observed,draft,access.Token,selected,access.Scopes,true,true,ct);
            Need(conflict.State=="conflict"&&editGuard.Writes==2);checks.Add("stale_version_refused_pass");
            Need(editGuard.Blocked==0&&authGuard.Blocked==0);checks.Add("allowlisted_transport_pass");
            Console.WriteLine("検査用予定をGoogleカレンダーで確認してください。「"+Changed+"」1件のみであれば VISUAL と入力してください。");
            if(Console.ReadLine()!="VISUAL")return 2;
            checks.Add("owner_visual_confirmation_pass");exit=0;
        }
        catch{Console.WriteLine("検査を完了できませんでした。設定・権限・通信状況を確認してください。作成済みの架空予定は専用カレンダーで確認してください。詳細な認証情報は表示しません。");}
        finally
        {
            if(checks.Count>0)
            {
                try
                {
                    var receipt=Path.Combine(AppContext.BaseDirectory,"M20-AUDIT-RESULT.json");
                    File.WriteAllText(receipt,JsonSerializer.Serialize(new{kind="m20_isolated_live_probe",version="0.1.34",startedUtc=started,finishedUtc=DateTimeOffset.UtcNow,pass=exit==0,checks,limitations="separate Calendar transport probe, not full desktop or school network audit"},new JsonSerializerOptions{WriteIndented=true}));
                    Console.WriteLine("検査結果 M20-AUDIT-RESULT.json を保存しました。アカウント・カレンダーID・認証情報は含みません。");
                }
                catch{Console.WriteLine("結果ファイルを保存できませんでした。");exit=1;}
            }
            Console.WriteLine(exit==0?"検査成功。架空予定は必要に応じてGoogle側で手動削除してください。":"検査未完了。");
            Console.WriteLine("Enterで閉じます。");Console.ReadLine();
        }
        return exit;
    }
    sealed class Guard:DelegatingHandler
    {
        public int Writes,Blocked;
        public Guard():base(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){}
        internal bool ValidBody(string body,bool create)
        {
            try
            {
                using var doc=JsonDocument.Parse(body);var x=doc.RootElement;
                if(x.ValueKind!=JsonValueKind.Object)return false;
                var keys=x.EnumerateObject().Select(p=>p.Name).ToArray();
                var allowed=create?new[]{"id","summary","start","end"}:new[]{"summary","start","end"};
                if(keys.Length==0||keys.Distinct().Count()!=keys.Length||keys.Any(k=>!allowed.Contains(k)))return false;
                if(!x.TryGetProperty("summary",out var title)||title.GetString() is not (Title or Changed))return false;
                if(create&&(!x.TryGetProperty("id",out var id)||!System.Text.RegularExpressions.Regex.IsMatch(id.GetString()??"",@"\A[0-9a-f]{32}\z")))return false;
                foreach(var key in new[]{"start","end"})
                    if(x.TryGetProperty(key,out var value)&&(!value.EnumerateObject().Select(p=>p.Name).SequenceEqual(new[]{"date"})||!DateOnly.TryParseExact(value.GetProperty("date").GetString(),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)))return false;
                return !create||keys.Length==4;
            }
            catch{return false;}
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var uri=request.RequestUri!;bool ok=uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo=="";
            if(ok&&uri.Host=="oauth2.googleapis.com")ok=request.Method==HttpMethod.Post&&uri.AbsolutePath=="/token";
            else if(ok&&uri.Host=="www.googleapis.com")
            {
                ok=uri.AbsolutePath.StartsWith("/calendar/v3/",StringComparison.Ordinal);
                if(request.Method==HttpMethod.Post||request.Method==HttpMethod.Patch)
                {
                    ok=ok&&uri.AbsolutePath.Contains("/events")&&uri.Query=="?sendUpdates=none"&&request.Content!=null&&ValidBody(await request.Content.ReadAsStringAsync(ct),request.Method==HttpMethod.Post);
                    if(ok)Writes++;
                }
                else ok=ok&&request.Method==HttpMethod.Get;
            }
            else ok=false;
            if(!ok){Blocked++;throw new InvalidOperationException("許可されていない通信です。");}
            return await base.SendAsync(request,ct);
        }
    }
}
