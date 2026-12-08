using System.Globalization;
using System.Text;
namespace KomuDesk.Core;
public sealed record SearchEntry(string Kind,string Title,DateTime? Date,AgendaRow? Row=null,string Extra="",DateTime? Until=null);
public sealed record SearchResults(IReadOnlyList<SearchEntry> Items,int Total);
public static class DeskSearch
{
    private static readonly CompareInfo Compare=CultureInfo.GetCultureInfo("ja-JP").CompareInfo;
    private const CompareOptions Options=CompareOptions.IgnoreCase|CompareOptions.IgnoreKanaType|CompareOptions.IgnoreWidth;
    private static string Normal(string s)=>s.Normalize(NormalizationForm.FormKC).Trim();
    private static string[] Terms(string query)=>Normal(query).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
    private static bool Contains(string text,string term)=>Compare.IndexOf(Normal(text),term,Options)>=0;
    public static bool Matches(string text,string query)=>Terms(query).All(t=>Contains(text,t));
    public static DateTime? ReadDate(string query,DateTime today,DateTime yearFrom,DateTime yearTo)
    {
        string q=Normal(query);
        if(q=="今日")return today.Date;
        if(q=="明日")return today.Date.AddDays(1);
        if(q=="昨日")return today.Date.AddDays(-1);
        if(DateTime.TryParseExact(q,new[]{"yyyy/M/d","yyyy-M-d","yyyy年M月d日"},CultureInfo.InvariantCulture,DateTimeStyles.None,out var exact)&&exact.Year is >=1900 and <=9998)return exact.Date;
        if(!DateTime.TryParseExact("2000/"+q,new[]{"yyyy/M/d","yyyy/M月d日","yyyy/M-d"},CultureInfo.InvariantCulture,DateTimeStyles.None,out var shortDate))return null;
        var candidates=new List<DateTime>();
        foreach(var y in new[]{yearFrom.Year,yearTo.Year,today.Year}.Distinct())
            if(y>=1900&&y<=9998&&shortDate.Day<=DateTime.DaysInMonth(y,shortDate.Month))candidates.Add(new(y,shortDate.Month,shortDate.Day));
        return candidates.Where(d=>d>=yearFrom&&d<=yearTo).OrderBy(d=>Math.Abs((d-today.Date).Days)).Select(d=>(DateTime?)d).FirstOrDefault()
            ??candidates.OrderBy(d=>Math.Abs((d-today.Date).Days)).Select(d=>(DateTime?)d).FirstOrDefault();
    }
    public static IReadOnlyList<SearchEntry> Local(SchoolData data,DateTime now)
    {
        var rows=new List<SearchEntry>();
        foreach(var e in data.Events)
        {
            var d=SchoolData.ParseDate(e.Date);
            rows.Add(new("local",e.Title,d,new(d,"local",e.Id,e.Title,e.Time==""?"終日":e.Time,e.Time==""?0:2,StartMinute:Agenda.Minute(e.Time)),e.Time+" ローカル予定"));
        }
        foreach(var t in data.Tasks)
        {
            DateTime? due=t.Due==""?null:SchoolData.ParseDate(t.Due);
            rows.Add(new("task",t.Title,due,new(due??now.Date,"task",t.Id,t.Title,"期限",4,t.Done?"done":"open"),
                "タスク "+(t.Done?"完了済み":due.HasValue&&due.Value<now.Date?"期限超過 未完了":"未完了")+" "+(due.HasValue?"期限あり":"期限なし")));
        }
        var from=SchoolData.ParseDate(data.YearFrom);var to=SchoolData.ParseDate(data.YearTo);
        for(var d=from;d<=to;d=d.AddDays(1))
        {
            foreach(var l in LessonEngine.Day(data,d,now).Lessons)
            {
                string title=data.GroupName(l.GroupId);
                string state=l.State switch{"confirmed"=>"確定","estimated"=>"推定","cancelled"=>"休講","unresolved"=>"要確認",_=>"予定"};
                rows.Add(new("lesson",title,d,new(d,"lesson",l.Date+":"+l.Period+":"+l.GroupId,title,l.Start==""?"時刻未設定":l.Start,2,l.State,l,Agenda.Minute(l.Start),Agenda.Minute(l.End)),
                    "授業 "+l.Period+"限 "+l.Start+" "+state+(l.Kind=="exam"?" 考査":"")));
            }
        }
        foreach(var c in data.Days)
        {
            var d=SchoolData.ParseDate(c.Date);
            var summary=string.Join(" ",new[]{c.Closed?"全休":"",c.Weekday.HasValue?new[]{"日","月","火","水","木","金","土"}[c.Weekday.Value]+"曜時間割":"",
                data.BellProfiles.Find(p=>p.Id==c.ProfileId)?.Name??"",c.MaxPeriod.HasValue?c.MaxPeriod+"限まで":"",c.Reason}.Where(x=>x!=""));
            rows.Add(new("day",summary==""?"日別変更":summary,d,Extra:"日別変更 時程 時間割"));
        }
        return rows;
    }
    public static SearchResults Find(IEnumerable<SearchEntry> entries,string query,string scope,DateTime today,DateTime yearFrom,DateTime yearTo,int limit=30)
    {
        if(string.IsNullOrWhiteSpace(query))return new(Array.Empty<SearchEntry>(),0);
        query=Normal(query);var tokens=Terms(query);var exact=ReadDate(query,today,yearFrom,yearTo);
        bool InScope(SearchEntry e)=>scope=="all"||(scope=="events"&&(e.Kind is "local" or "google"))||(scope=="calendar"&&e.Kind!="task")||scope==e.Kind;
        bool Match(SearchEntry e)
        {
            if(exact.HasValue)return e.Date.HasValue&&e.Date.Value<=exact.Value&&(e.Until??e.Date.Value)>=exact.Value;
            var date=e.Date;
            var search=e.Title+" "+e.Extra+(date.HasValue?" "+SchoolData.Iso(date.Value)+" "+date.Value.ToString("M/d",CultureInfo.InvariantCulture)+" "+date.Value.ToString("M月d日(ddd)",CultureInfo.GetCultureInfo("ja-JP")):"");
            return tokens.All(t=>Contains(search,t));
        }
        var found=entries.Where(InScope).Where(Match).Select(e=>exact.HasValue&&e.Kind=="google"&&e.Date!=exact?e with{Date=exact,Row=e.Row is null?null:e.Row with{Day=exact.Value,Time=e.Row.Time=="終日"?"終日":"継続"}}:e)
            .OrderBy(e=>Compare.Compare(Normal(e.Title),query,Options)==0?0:Contains(e.Title,query)?1:2)
            .ThenBy(e=>e.Row?.State=="done"?1:0)
            .ThenBy(e=>e.Date.HasValue?Math.Abs((e.Date.Value-today.Date).Days):int.MaxValue)
            .ThenBy(e=>e.Date<today.Date?1:0).ThenBy(e=>e.Date).ThenBy(e=>e.Row?.Order??0).ThenBy(e=>e.Title,StringComparer.Ordinal).ToList();
        if(exact.HasValue&&(scope=="all"||scope=="calendar"))found.Insert(0,new("date",exact.Value.ToString("yyyy年M月d日（ddd）",CultureInfo.GetCultureInfo("ja-JP")),exact,Extra:"カレンダーを開く"));
        return new(found.Take(Math.Clamp(limit,1,100)).ToArray(),found.Count);
    }
}
