namespace KomuDesk.Core;

public sealed record RosterSelection(RosterRowCandidate Row,string Decision);
public sealed record RosterCommitPlan(List<RosterStudent> Students,int Added,int Existing,int Held,int Excluded,int LinkedClasses,int UnlinkedClasses);
public static class RosterCommit
{
    private static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    // No network, file IO, or master mutation. Only accepted rows enter the private vault.
    public static RosterCommitPlan Prepare(SchoolData school,IReadOnlyList<RosterStudent> existing,IReadOnlyList<RosterSelection> selections,string enrolledFrom)
    {
        var from=SchoolData.ParseDate(enrolledFrom);
        Need(from>=SchoolData.ParseDate(school.YearFrom)&&from<=SchoolData.ParseDate(school.YearTo),"在籍開始日は年度内に指定してください。");
        RosterImport.Validate(existing);
        Need(selections.Select(s=>(s.Row.Sheet,s.Row.Row,s.Row.FirstColumn,s.Row.LastColumn)).Distinct().Count()==selections.Count,"採否行が重複しています。");
        Need(selections.All(s=>s.Decision is "adopt" or "hold" or "exclude"),"未決定の行があります。採否を確認してください。");
        var accepted=selections.Where(s=>s.Decision=="adopt").Select(s=>s.Row).ToArray();
        Need(accepted.All(r=>r.Status=="candidate"&&r.Number.HasValue&&school.Classes.Any(c=>c.Id==r.ClassId&&c.GradeId==r.GradeId)),"採用行に未解決の所属・番号があります。");
        Need(accepted.Select(r=>(r.ClassId,r.Number)).Distinct().Count()==accepted.Length,"採用行の出席番号が重複しています。");
        var next=existing.ToList();int added=0,same=0;
        var active=existing.Where(s=>s.Year==school.YearFrom&&s.EnrolledTo==null).ToDictionary(s=>(s.ClassId,s.Number));
        bool ExtraEqual(Dictionary<string,string>? a,Dictionary<string,string>? b)=>(a?.Count??0)==(b?.Count??0)&&(a??new()).All(x=>b!=null&&b.TryGetValue(x.Key,out string? value)&&value==x.Value);
        foreach(var row in accepted)
        {
            var full=string.IsNullOrEmpty(row.Reading)||row.Reading==row.SurnameKana+row.GivenKana?null:row.Reading;
            var extra=row.Extra is {Count:>0}?new Dictionary<string,string>(row.Extra):null;
            var key=(row.ClassId,row.Number!.Value);
            if(active.TryGetValue(key,out var old))
            {
                Need(old.Name==row.Name&&old.SurnameKana==row.SurnameKana&&old.GivenKana==row.GivenKana&&old.FullReading==full&&old.SourceCode==row.StudentCode&&ExtraEqual(old.Extra,extra),"既存名列と差異があります。該当行を保留し、名列管理で確認してください。");
                same++;continue;
            }
            next.Add(new RosterStudent(Guid.NewGuid().ToString("N"),school.YearFrom,row.ClassId,row.Number.Value,row.Name,row.SurnameKana,row.GivenKana,row.StudentCode,enrolledFrom==school.YearFrom?null:enrolledFrom,FullReading:full,Extra:extra));added++;
        }
        RosterImport.Validate(next);
        var classes=accepted.Select(r=>r.ClassId).Distinct().ToArray();
        int linked=classes.Count(id=>school.Groups.Any(g=>g.ClassId==id));
        return new(next,added,same,selections.Count(s=>s.Decision=="hold"),selections.Count(s=>s.Decision=="exclude"),linked,classes.Length-linked);
    }
}
