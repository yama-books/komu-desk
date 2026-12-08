using System.Globalization;
using System.Text;
namespace KomuDesk.Core;
public enum ExamStatus { Unknown, Present, Absent, Exempt, Vacant }
public sealed record ExamSeat(int Number,string? StudentId,string Name,string SurnameKana,string GivenKana,string Reading,ExamStatus Status,string Reason);
public sealed record ExamSession(string Id,string Year,string Date,int Period,string GroupId,string Title,string Grade,string ClassName,string Subject,ExamSeat[] Seats,bool Confirmed);
public static class ExamAttendance
{
    static void Need(bool valid){if(!valid)throw new InvalidDataException("考査の対象・番号・記録を確認してください。");}
    static bool Str(string? s,int max,bool required=false)=>s!=null&&s.Length<=max&&(!required||!string.IsNullOrWhiteSpace(s))&&!s.Any(char.IsControl);
    static bool Date(string s)=>DateTime.TryParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _);
    public static void Validate(IReadOnlyList<ExamSession> sessions)
    {
        Need(sessions.Count<=20000&&sessions.Select(s=>s.Id).Distinct().Count()==sessions.Count&&sessions.Select(s=>(s.Year,s.Date,s.Period,s.GroupId)).Distinct().Count()==sessions.Count);
        foreach(var s in sessions)
        {
            Need(Guid.TryParseExact(s.Id,"N",out _)&&Date(s.Year)&&Date(s.Date)&&string.CompareOrdinal(s.Date,s.Year)>=0&&s.Period is >=1 and <=20&&Str(s.GroupId,100,true)&&Str(s.Title,100,true)&&Str(s.Grade,100,true)&&Str(s.ClassName,100,true)&&Str(s.Subject,100,true));
            Need((SchoolData.ParseDate(s.Date)-SchoolData.ParseDate(s.Year)).TotalDays<=730&&s.Seats.Length is >0 and <=9999&&s.Seats.Select(x=>x.Number).Distinct().Count()==s.Seats.Length);
            Need(s.Seats.Where(x=>x.StudentId!=null).Select(x=>x.StudentId).Distinct().Count()==s.Seats.Count(x=>x.StudentId!=null));
            foreach(var x in s.Seats)
            {
                Need(x.Number is >=1 and <=9999&&Enum.IsDefined(x.Status)&&Str(x.Reason,80)&&Str(x.Name,100)&&Str(x.SurnameKana,100)&&Str(x.GivenKana,100)&&Str(x.Reading,200));
                Need(x.Status==ExamStatus.Vacant?x.StudentId==null&&x.Name==""&&x.SurnameKana==""&&x.GivenKana==""&&x.Reading==""&&x.Reason=="欠番":Guid.TryParseExact(x.StudentId,"N",out _)&&!string.IsNullOrWhiteSpace(x.Name));
                Need(x.Status==ExamStatus.Exempt?!string.IsNullOrWhiteSpace(x.Reason):x.Status==ExamStatus.Vacant||x.Reason=="");
            }
            Need(!s.Confirmed||s.Seats.All(x=>x.Status!=ExamStatus.Unknown));
        }
    }
    public static ExamSession Create(SchoolData data,IEnumerable<RosterStudent> roster,string title,DateTime date,int period,string groupId)
    {
        Need(date.Date>=SchoolData.ParseDate(data.YearFrom)&&date.Date<=SchoolData.ParseDate(data.YearTo));
        var g=data.Groups.Single(x=>x.Id==groupId);var c=data.Classes.Single(x=>x.Id==g.ClassId);
        var grade=data.Grades.Single(x=>x.Id==c.GradeId);var subject=data.Subjects.Single(x=>x.Id==g.SubjectId);
        var day=SchoolData.Iso(date);
        var seats=roster.Where(x=>x.Year==data.YearFrom&&x.ClassId==c.Id&&x.ActiveOn(day)).OrderBy(x=>x.Number).Select(x=>new ExamSeat(x.Number,x.Id,x.Name,x.SurnameKana,x.GivenKana,x.FullReading??"",ExamStatus.Unknown,"")).ToArray();
        var s=new ExamSession(Guid.NewGuid().ToString("N"),data.YearFrom,day,period,g.Id,title.Trim(),grade.Name,c.Name,subject.Name,seats,false);
        Validate(new[]{s});return s;
    }
    public static ExamSession Set(ExamSession s,int number,ExamStatus status,string reason="")
    {
        var old=s.Seats.Single(x=>x.Number==number);Need(old.StudentId!=null&&status!=ExamStatus.Vacant);
        reason=status==ExamStatus.Exempt?reason.Trim():"";
        if(old.Status==status&&old.Reason==reason)return s;
        var next=s with{Seats=s.Seats.Select(x=>x.Number==number?x with{Status=status,Reason=reason}:x).ToArray(),Confirmed=false};
        Validate(new[]{next});return next;
    }
    public static ExamSession MarkAbsent(ExamSession s,int number){var x=s.Seats.Single(x=>x.Number==number);Need(x.Status!=ExamStatus.Exempt&&x.Status!=ExamStatus.Vacant);return Set(s,number,ExamStatus.Absent);}
    public static ExamSession AddVacant(ExamSession s,int number)
    {
        Need(!s.Seats.Any(x=>x.Number==number));
        var next=s with{Seats=s.Seats.Append(new ExamSeat(number,null,"","","","",ExamStatus.Vacant,"欠番")).OrderBy(x=>x.Number).ToArray(),Confirmed=false};Validate(new[]{next});return next;
    }
    public static ExamSession RemoveVacant(ExamSession s,int number)
    {
        Need(s.Seats.Any(x=>x.Number==number&&x.Status==ExamStatus.Vacant));
        var next=s with{Seats=s.Seats.Where(x=>x.Number!=number).ToArray(),Confirmed=false};Validate(new[]{next});return next;
    }
    public static ExamSession Confirm(ExamSession s)
    {
        var next=s with{Seats=s.Seats.Select(x=>x.Status==ExamStatus.Unknown?x with{Status=ExamStatus.Present}:x).ToArray(),Confirmed=true};Validate(new[]{next});return next;
    }
    static string Fold(string s)=>string.Concat(s.Normalize(NormalizationForm.FormKC).Where(c=>!char.IsWhiteSpace(c)).Select(c=>c is >= '\u30a1' and <= '\u30f6'?(char)(c-96):char.ToLowerInvariant(c)));
    static bool Subsequence(string s,string q){int i=0;foreach(char c in s)if(i<q.Length&&c==q[i])i++;return i==q.Length;}
    public static ExamSeat[] Search(ExamSession s,string query)
    {
        var q=Fold(query);if(q.Length==0)return Array.Empty<ExamSeat>();
        var live=s.Seats.Where(x=>x.StudentId!=null);
        if(q.All(c=>c is >= '0' and <= '9'))
        {
            if(int.TryParse(q,out int n)&&live.Any(x=>x.Number==n))return live.Where(x=>x.Number==n).ToArray();
            return live.Where(x=>x.Number.ToString(CultureInfo.InvariantCulture).StartsWith(q,StringComparison.Ordinal)).ToArray();
        }
        bool Match(ExamSeat x)
        {
            var words=x.Name.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            var forms=new List<string>{x.Name,x.SurnameKana+x.GivenKana,x.Reading};
            if(words.Length>=2){forms.Add(words[0]+x.GivenKana);forms.Add(x.SurnameKana+string.Concat(words.Skip(1)));}
            return forms.Select(Fold).Any(v=>v.Contains(q,StringComparison.Ordinal)||q.Length>=2&&Subsequence(v,q));
        }
        return live.Where(Match).OrderBy(x=>x.Number).ToArray();
    }
    // Reuse only confirmed exceptional seats; never infer absence or overwrite an entered state.
    public static ExamSession ReuseExceptions(ExamSession target,ExamSession source)
    {
        Need(target.Id!=source.Id&&target.Year==source.Year&&target.Grade==source.Grade&&target.ClassName==source.ClassName&&source.Confirmed&&!target.Confirmed);
        var next=target;
        foreach(var seat in source.Seats.Where(x=>x.Status==ExamStatus.Exempt))
        {
            var match=next.Seats.SingleOrDefault(x=>x.StudentId==seat.StudentId);
            Need(match!=null&&match.Number==seat.Number&&(match.Status==ExamStatus.Unknown||match.Status==ExamStatus.Exempt&&match.Reason==seat.Reason));
            next=Set(next,match!.Number,ExamStatus.Exempt,seat.Reason);
        }
        foreach(var seat in source.Seats.Where(x=>x.Status==ExamStatus.Vacant))
        {
            var match=next.Seats.SingleOrDefault(x=>x.Number==seat.Number);
            Need(match==null||match.Status==ExamStatus.Vacant);
            if(match==null)next=AddVacant(next,seat.Number);
        }
        return next;
    }
    public static ExamSession Rename(ExamSession s,string title)
    {
        var next=s with{Title=title.Trim()};Validate(new[]{next});return next;
    }
    public static bool CanDiscard(ExamSession s)=>!s.Confirmed&&s.Seats.All(x=>x.Status==ExamStatus.Unknown);
    public static ReportTable BatchExport(IReadOnlyList<(ExamSession Session,string Grade,string Class)> items)
    {
        Need(items.Count is >0 and <=100&&items.Select(x=>x.Session.Id).Distinct().Count()==items.Count);
        var first=items[0].Session;
        Need(items.All(x=>x.Session.Year==first.Year&&x.Session.Date==first.Date&&x.Session.Period==first.Period&&x.Session.Title==first.Title&&x.Session.Subject==first.Subject&&x.Session.Grade==first.Grade));
        Need(items.Select(x=>(x.Grade.Trim(),x.Class.Trim())).Distinct().Count()==items.Count&&items.Select(x=>x.Session.ClassName).Distinct().Count()==items.Count);
        var rows=new List<object?[]>();foreach(var item in items.OrderBy(x=>x.Grade,StringComparer.Ordinal).ThenBy(x=>x.Class,StringComparer.Ordinal))rows.AddRange(Export(item.Session,item.Grade,item.Class).Rows);
        return new("考査名列",new[]{"年","組","番号","氏名","欠席"},rows);
    }
    public static string ToTsv(ReportTable table)
    {
        // Clipboard spreadsheet paste must not activate a formula from any text cell.
        string Cell(object? o){var v=o?.ToString()??"";Need(!v.Any(char.IsControl));if(o is string){var normalized=v.Normalize(NormalizationForm.FormKC).TrimStart();Need(!normalized.StartsWith("=")&&!normalized.StartsWith("+")&&!normalized.StartsWith("-")&&!normalized.StartsWith("@"));}return v;}
        return string.Join("\r\n",new[]{string.Join("\t",table.Headers.Select(Cell))}.Concat(table.Rows.Select(r=>string.Join("\t",r.Select(Cell)))));
    }
    public static ReportTable Export(ExamSession s,string grade,string cls)
    {
        Validate(new[]{s});Need(s.Confirmed&&Str(grade,40,true)&&Str(cls,40,true));
        return new("考査名列",new[]{"年","組","番号","氏名","欠席"},s.Seats.OrderBy(x=>x.Number).Select(x=>new object?[]{grade.Trim(),cls.Trim(),x.Number,x.Name,x.Status==ExamStatus.Present?null:1}).ToList());
    }
}
