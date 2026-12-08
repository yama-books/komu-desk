using System.Globalization;
using System.Text;
namespace KomuDesk.Core;

// Attendance is deliberately separate from confirmed lesson actuals and ordinary school data.
public sealed record AttendanceKey(string Year,string Date,int Period,string GroupId);
public sealed record AttendanceEntry(string StudentId,int Code,DateTimeOffset UpdatedUtc);
public sealed record AttendanceSession(AttendanceKey Key,AttendanceEntry[] Entries,string[]? ConfirmedStudentIds)
{
    public bool Complete=>ConfirmedStudentIds is {Length:>0} ids && ids.All(id=>Entries.Any(e=>e.StudentId==id));
}
public sealed record AttendanceColumn(AttendanceKey Key,bool Available);
public sealed record AttendanceTotals(int Present,int Absent,int Special,int Late,int Early,int Unentered);
public static class Attendance
{
    private static string Compact(string s)=>string.Concat(s.Normalize(NormalizationForm.FormKC).Where(c=>!char.IsWhiteSpace(c)));
    private static readonly CompareInfo Compare=CultureInfo.GetCultureInfo("ja-JP").CompareInfo;
    public static RosterStudent[] Search(IEnumerable<RosterStudent> roster,string year,string classId,string query)
    {
        var q=Compact(query);
        if(q.Length==0)return Array.Empty<RosterStudent>();
        bool number=q.All(c=>c is >= '0' and <= '9');
        bool Match(string s)=>Compare.IndexOf(Compact(s),q,CompareOptions.IgnoreKanaType|CompareOptions.IgnoreWidth|CompareOptions.IgnoreCase)>=0;
        return roster.Where(s=>s.Year==year&&s.ClassId==classId&&(number
            ?s.Number.ToString(CultureInfo.InvariantCulture).StartsWith(q,StringComparison.Ordinal)
            :Match(s.Name)||Match(s.SurnameKana+s.GivenKana)||Match(s.FullReading??"")))
            .OrderBy(s=>s.Number).ThenBy(s=>s.Id).ToArray();
    }
    public static AttendanceColumn[] Columns(SchoolData data,string groupId,DateTime from,DateTime to,DateTime now,IReadOnlyList<AttendanceSession> saved)
    {
        if(from.Date>to.Date||from.Date<SchoolData.ParseDate(data.YearFrom)||to.Date>SchoolData.ParseDate(data.YearTo))throw new ArgumentException("年度内の期間を選んでください。");
        var live=new HashSet<AttendanceKey>();var preview=AcademicSchedule.Derive(data);
        for(var day=from.Date;day<=to.Date;day=day.AddDays(1))
            foreach(var lesson in LessonEngine.Day(data,day,now,preview).Lessons)
                if(lesson.GroupId==groupId&&lesson.State is "confirmed" or "estimated" or "remaining")
                    live.Add(new(data.YearFrom,lesson.Date,lesson.Period,groupId));
        var historical=saved.Select(s=>s.Key).Where(k=>k.Year==data.YearFrom&&k.GroupId==groupId&&
            SchoolData.ParseDate(k.Date)>=from.Date&&SchoolData.ParseDate(k.Date)<=to.Date);
        return live.Concat(historical).Distinct().OrderBy(k=>k.Date,StringComparer.Ordinal).ThenBy(k=>k.Period)
            .Select(k=>new AttendanceColumn(k,live.Contains(k))).ToArray();
    }
    public static void Validate(IReadOnlyList<AttendanceSession> sessions)
    {
        static bool Id(string s)=>!string.IsNullOrWhiteSpace(s);
        static bool StudentId(string s)=>Guid.TryParseExact(s,"N",out _);
        if(sessions.Count>100000||sessions.Select(s=>s.Key).Distinct().Count()!=sessions.Count)throw new InvalidDataException("出欠記録の形式が不正です。");
        foreach(var s in sessions)
        {
            var k=s.Key;
            if(!DateTime.TryParseExact(k.Year,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var year)||
                !DateTime.TryParseExact(k.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)||
                date<year||(date-year).TotalDays>730||k.Period is <1 or >20||!Id(k.GroupId)||
                s.Entries.Length>20000||s.Entries.Select(e=>e.StudentId).Distinct().Count()!=s.Entries.Length||
                s.Entries.Any(e=>!StudentId(e.StudentId)||e.Code is <0 or >4)||
                s.ConfirmedStudentIds is {} ids&&(ids.Length==0||ids.Length>20000||ids.Distinct().Count()!=ids.Length||ids.Any(id=>!StudentId(id))))
                throw new InvalidDataException("出欠記録の形式が不正です。");
        }
    }
    private static AttendanceSession Find(IReadOnlyList<AttendanceSession> saved,AttendanceKey key)=>
        saved.SingleOrDefault(s=>s.Key==key)??new(key,Array.Empty<AttendanceEntry>(),null);
    private static List<AttendanceSession> Replace(IReadOnlyList<AttendanceSession> saved,AttendanceSession session)
    {
        var next=saved.Where(s=>s.Key!=session.Key).ToList();
        if(session.Entries.Length>0||session.ConfirmedStudentIds!=null)next.Add(session);
        Validate(next);return next;
    }
    private static HashSet<string> Eligible(SchoolData data,AttendanceKey key,IEnumerable<RosterStudent> roster)
    {
        var group=data.Groups.SingleOrDefault(g=>g.Id==key.GroupId)??throw new InvalidOperationException("担当授業がありません。");
        if(key.Year!=data.YearFrom)throw new InvalidOperationException("年度を確認してください。");
        return roster.Where(s=>s.Year==key.Year&&s.ClassId==group.ClassId&&s.ActiveOn(key.Date)).Select(s=>s.Id).ToHashSet();
    }
    private static bool Available(SchoolData data,AttendanceKey key,DateTime now)
    {
        var date=SchoolData.ParseDate(key.Date);
        return date>=SchoolData.ParseDate(data.YearFrom)&&date<=SchoolData.ParseDate(data.YearTo)&&
            LessonEngine.Day(data,date,now).Lessons.Any(l=>l.Period==key.Period&&l.GroupId==key.GroupId&&l.State is "confirmed" or "estimated" or "remaining");
    }
    public static List<AttendanceSession> Set(SchoolData data,IReadOnlyList<RosterStudent> roster,IReadOnlyList<AttendanceSession> saved,AttendanceKey key,string studentId,int? code,DateTimeOffset now)
    {
        if(code is <0 or >4)throw new ArgumentOutOfRangeException(nameof(code));
        var s=Find(saved,key);
        var existing=s.Entries.Any(e=>e.StudentId==studentId)||s.ConfirmedStudentIds?.Contains(studentId)==true;
        if(!Available(data,key,now.LocalDateTime)||!Eligible(data,key,roster).Contains(studentId)&&!existing)
            throw new InvalidOperationException("対象の授業・生徒を確認してください。");
        if(s.ConfirmedStudentIds!=null&&!s.ConfirmedStudentIds.Contains(studentId)&&!existing)
            throw new InvalidOperationException("確認済みの名列範囲外です。");
        var entries=s.Entries.Where(e=>e.StudentId!=studentId).ToList();
        if(code.HasValue)entries.Add(new(studentId,code.Value,now.ToUniversalTime()));
        return Replace(saved,s with{Entries=entries.ToArray()});
    }
    public static List<AttendanceSession> Confirm(SchoolData data,IReadOnlyList<RosterStudent> roster,IReadOnlyList<AttendanceSession> saved,AttendanceKey key,DateTimeOffset now)
    {
        if(!Available(data,key,now.LocalDateTime))throw new InvalidOperationException("対象の授業を確認してください。");
        var s=Find(saved,key);
        var ids=s.ConfirmedStudentIds??Eligible(data,key,roster).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        if(ids.Length==0)throw new InvalidOperationException("名列が空です。");
        var entries=s.Entries.ToList();var existing=entries.Select(e=>e.StudentId).ToHashSet();
        foreach(var id in ids)if(existing.Add(id))entries.Add(new(id,0,now.ToUniversalTime()));
        return Replace(saved,s with{Entries=entries.ToArray(),ConfirmedStudentIds=ids});
    }
    public static AttendanceTotals Totals(IEnumerable<AttendanceColumn> columns,IReadOnlyList<AttendanceSession> saved,string studentId,RosterStudent? pupil=null)
    {
        var map=saved.ToDictionary(s=>s.Key);int[] n=new int[5];int missing=0;
        foreach(var col in columns.Where(c=>c.Available).DistinctBy(c=>c.Key))
        {
            var s=map.GetValueOrDefault(col.Key);
            // A later roster addition is not part of an already confirmed historical snapshot.
            if(s?.ConfirmedStudentIds is {} ids&&!ids.Contains(studentId))continue;
            var e=s?.Entries.SingleOrDefault(e=>e.StudentId==studentId);
            if(e==null&&pupil!=null&&!pupil.ActiveOn(col.Key.Date))continue;
            if(e==null)missing++;else n[e.Code]++;
        }
        return new(n[0],n[1],n[2],n[3],n[4],missing);
    }
    public static bool ReferencesStudent(IEnumerable<AttendanceSession> saved,string id)=>saved.Any(s=>s.Entries.Any(e=>e.StudentId==id)||s.ConfirmedStudentIds?.Contains(id)==true);
}
