namespace KomuDesk.Core;

public enum DayPhase { NoLessons, Before, InLesson, Free, Between, After }
public sealed record NextLessonDay(DateTime Date,IReadOnlyList<Lesson> Lessons);
public sealed record DayMoment(DayPhase Phase,Lesson? Current,Lesson? Next,int Unconfirmed,NextLessonDay? Following)
{
    public Lesson? Focus=>Current??Next??Following?.Lessons.FirstOrDefault();
}
public sealed record TaskFocus(IReadOnlyList<Todo> Urgent,IReadOnlyList<Todo> Later);

// What a teacher needs at this minute. Display only; it never changes lessons or confirms them.
public static class DayFocus
{
    public const int SearchDays=60,SoonDays=3,MinimumTasks=3;
    private static bool Held(Lesson l)=>l.State is "confirmed" or "estimated" or "remaining";
    private static DateTime At(DateTime day,string time)=>day.Date.Add(SchoolData.ParseTime(time));
    public static DayMoment At(SchoolData data,DateTime now)
    {
        var preview=AcademicSchedule.Derive(data);
        var lessons=LessonEngine.Day(data,now.Date,now,preview).Lessons.Where(Held).OrderBy(l=>SchoolData.ParseTime(l.Start)).ToArray();
        var current=lessons.FirstOrDefault(l=>now>=At(now,l.Start)&&now<At(now,l.End));
        var next=lessons.FirstOrDefault(l=>now<At(now,l.Start));
        int unconfirmed=lessons.Count(l=>l.State=="estimated");
        if(current!=null)return new(DayPhase.InLesson,current,next,unconfirmed,null);
        if(next!=null)
        {
            var change=data.Days.Find(d=>d.Date==SchoolData.Iso(now));
            bool free=SchoolSetup.BellsFor(data,change,now.Date).Any(b=>now>=At(now,b.Start)&&now<At(now,b.End));
            var phase=free?DayPhase.Free:lessons.Any(l=>At(now,l.End)<=now)?DayPhase.Between:DayPhase.Before;
            return new(phase,null,next,unconfirmed,null);
        }
        return new(lessons.Length==0?DayPhase.NoLessons:DayPhase.After,null,null,unconfirmed,Following(data,now,preview));
    }
    private static NextLessonDay? Following(SchoolData data,DateTime now,AcademicPreview? preview)
    {
        for(int i=1;i<=SearchDays;i++)
        {
            var date=now.Date.AddDays(i);
            var list=LessonEngine.Day(data,date,now,preview).Lessons.Where(l=>l.State=="remaining").OrderBy(l=>l.Period).ToArray();
            if(list.Length>0)return new(date,list);
        }
        return null;
    }
    // Overdue and near deadlines stay visible. The rest is one click away and always counted.
    public static TaskFocus Tasks(IEnumerable<Todo> tasks,DateTime today)
    {
        var open=tasks.Where(t=>!t.Done).OrderBy(t=>t.Due==""?"9999":t.Due,StringComparer.Ordinal).ToArray();
        var limit=SchoolData.Iso(today.Date.AddDays(SoonDays));
        int urgent=open.TakeWhile(t=>t.Due!=""&&string.CompareOrdinal(t.Due,limit)<=0).Count();
        int shown=Math.Min(open.Length,Math.Max(urgent,MinimumTasks));
        return new(open[..shown],open[shown..]);
    }
    public static string DueLabel(string due,DateTime today)
    {
        if(due=="")return "期限なし";
        var date=SchoolData.ParseDate(due);int days=(date-today.Date).Days;
        var text=date.Year==today.Year?date.ToString("M/d"):date.ToString("yyyy/M/d");
        return days switch{<0=>$"期限超過 · {text}（{-days}日前）",0=>"今日まで",1=>"明日まで",_=>$"期限 · {text}"};
    }
}
