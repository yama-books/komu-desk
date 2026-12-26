namespace KomuDesk.Core;

// A repeated entry is a set of ordinary local events, so one of them can be moved or removed without touching the rest.
public static class EventSeries
{
    public const int Limit=60;
    public static readonly IReadOnlyList<(string Id,string Label)> Rules=new[]{("","くり返さない"),("day","毎日"),("weekday","平日（月〜金）"),("week","毎週"),("two-weeks","隔週")};
    public static IReadOnlyList<DateTime> Dates(DateTime first,DateTime last,string rule)
    {
        if(rule=="")return new[]{first.Date};
        int step=rule switch{"day" or "weekday"=>1,"week"=>7,"two-weeks"=>14,_=>throw new ArgumentException("くり返し方を確認してください。")};
        if(last.Date<first.Date)throw new ArgumentException("終わりの日は、最初の日より後にしてください。");
        var dates=new List<DateTime>();
        for(var d=first.Date;d<=last.Date;d=d.AddDays(step))
        {
            if(rule=="weekday"&&d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)continue;
            if(dates.Count==Limit)throw new ArgumentException($"一度に登録できるのは{Limit}件までです。終わりの日を早めてください。");
            dates.Add(d);
        }
        if(dates.Count==0)throw new ArgumentException("この期間に当てはまる日がありません。");
        return dates;
    }
    // Entries made in one save share their creation time. A renamed entry has left the set.
    public static IReadOnlyList<LocalEvent> Members(SchoolData data,LocalEvent e)=>e.CreatedAtUtc==null?new[]{e}:
        data.Events.Where(x=>x.CreatedAtUtc==e.CreatedAtUtc&&x.Title==e.Title).OrderBy(x=>x.Date,StringComparer.Ordinal).ToArray();
}
