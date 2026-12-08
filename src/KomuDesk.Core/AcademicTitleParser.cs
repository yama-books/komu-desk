using System.Text.RegularExpressions;
namespace KomuDesk.Core;

public sealed record AcademicTitleMatch(string Kind,string Scope,string Until);
public static class AcademicTitleParser
{
    private const string GradeToken=@"(?:中(?:学)?[123一二三]年?|高(?:校)?[123一二三]年?)";
    private const string ScopePattern=@"(?:全校|"+GradeToken+@"(?:[・、,と]"+GradeToken+@")*|"+GradeToken+@"(?:以上|以下)|"+GradeToken+@"[~\-]"+GradeToken+@")";
    private const string Term=@"(?:第?[123一二三]学期)?";
    private static readonly Regex Title=new(@"^(?<scope>"+ScopePattern+@")?"+Term+@"(?<name>期末考査(?:開始|第?[1一]日(?:目)?|終了|最終日)?|中間考査(?:開始|第?[1一]日(?:目)?|終了|最終日)?|始業式|授業開始)(?:\((?<until>~(?:[0-9]{1,2}/)?[0-9]{1,2}日?)\))?$",RegexOptions.CultureInvariant);
    private static string Norm(string s)=>AcademicRules.NormalizeTitle(s).Replace('〜','~').Replace('～','~');
    public static AcademicTitleMatch? Parse(string title,IEnumerable<AcademicTitleRule> rules)
    {
        var normalized=Norm(title);
        var exact=rules.FirstOrDefault(r=>Norm(r.Title)==normalized);
        // A scoped built-in title keeps its scope even if also listed as an alias.
        var m=Title.Match(normalized);
        if(!m.Success)return exact==null?null:new(exact.Kind,"","");
        var name=m.Groups["name"].Value;
        string kind=name switch{"始業式"=>"term-start","授業開始"=>"first-start",_ =>(name.StartsWith("期末",StringComparison.Ordinal)?"final":"mid")+(name.EndsWith("終了",StringComparison.Ordinal)||name.EndsWith("最終日",StringComparison.Ordinal)?"-end":"-start")};
        return new(exact?.Kind??kind,m.Groups["scope"].Value,m.Groups["until"].Value);
    }
    public static bool IsGlobal(AcademicTitleMatch match)=>match.Scope is "" or "全校";
    private static int? Ordinal(string text)
    {
        var m=Regex.Match(Norm(text),@"^(?<level>中(?:学)?|高(?:校)?|J|H)(?<n>[123一二三])年?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!m.Success)return null;
        int n=m.Groups["n"].Value switch{"1" or "一"=>1,"2" or "二"=>2,_=>3};
        return n+(m.Groups["level"].Value.StartsWith("高")||m.Groups["level"].Value.Equals("H",StringComparison.OrdinalIgnoreCase)?3:0);
    }
    public static int? GradeOrdinal(Grade grade)
    {
        var names=new[]{grade.Name}.Concat(grade.Aliases).Select(Ordinal).OfType<int>().Distinct().ToArray();
        if(names.Length>1)return null;
        if(names.Length==1)return names[0]; // management numbers are metadata, not a replacement for an explicit grade name
        return grade.Number is >=1 and <=6?grade.Number:null;
    }
    public static string[]? ResolveScope(SchoolData school,AcademicTitleMatch match)
    {
        if(IsGlobal(match))return null;
        var scope=match.Scope;var selected=new HashSet<int>();
        if(scope.EndsWith("以上")||scope.EndsWith("以下"))
        {
            var n=Ordinal(scope[..^2]);if(n==null)return Array.Empty<string>();
            foreach(var i in Enumerable.Range(1,6).Where(i=>scope.EndsWith("以上")?i>=n:i<=n))selected.Add(i);
        }
        else if(scope.Contains('~')||scope.Contains('-'))
        {
            var ends=scope.Split(new[]{'~','-'});
            if(ends.Length!=2)return Array.Empty<string>();
            var a=Ordinal(ends[0]);var z=Ordinal(ends[1]);
            if(a==null||z==null||a>z)return Array.Empty<string>();
            for(int i=a.Value;i<=z.Value;i++)selected.Add(i);
        }
        else foreach(var token in scope.Split(new[]{'・','、',',','と'}))
        {
            var n=Ordinal(token);if(n==null)return Array.Empty<string>();selected.Add(n.Value);
        }
        var grades=school.Grades.Select(g=>(g.Id,Number:GradeOrdinal(g))).ToArray();
        // Ambiguous ordinal is never used to expand a scoped closure.
        return grades.Where(g=>g.Number.HasValue&&selected.Contains(g.Number.Value)&&grades.Count(other=>other.Number==g.Number)==1).Select(g=>g.Id).ToArray();
    }
    public static string? EndDate(AcademicTitleMatch match,AcademicEvent e)
    {
        if(!match.Kind.EndsWith("-start",StringComparison.Ordinal)||match.Kind is "first-start" or "term-start")return null;
        var start=SchoolData.ParseDate(e.Date);
        if(match.Until!="")
        {
            var parts=match.Until.TrimStart('~').TrimEnd('日').Split('/');
            if(parts.Length is <1 or >2||!int.TryParse(parts[^1],out var day))return null;
            int month=start.Month,year=start.Year;
            if(parts.Length==2){if(!int.TryParse(parts[0],out month)||month<1||month>12)return null;if(month<start.Month)year++;}
            // A day-only suffix is same-month; a preceding day is ambiguous, never roll forward silently.
            if(day<1||day>DateTime.DaysInMonth(year,month))return null;
            var end=new DateTime(year,month,day);
            return end>=start&&(end-start).TotalDays<=62?SchoolData.Iso(end):null;
        }
        if(e.CalendarEndDate is string s)
        {
            var end=SchoolData.ParseDate(s);
            if(end>start&&(end-start).TotalDays<=62)return s;
        }
        return null;
    }
}
