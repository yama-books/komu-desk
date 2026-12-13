using System.Globalization;

namespace KomuDesk.Core;

// Candidate local-only contract. Does not change legacy Excel or save any data.
public static class ExternalWeeklyDraft
{
    public const string Header="weekday\tperiod\tstate\tclass\tsubject";
    public static IReadOnlyList<WeeklyCell> Read(string text)
    {
        if(text.Length>32768)throw new InvalidDataException("時間割案が大きすぎます。");
        // Accept LF/CRLF and one optional final newline. No quoting, multiline or implicit blank rows.
        var lines=text.Replace("\r\n","\n").Split('\n');
        int count=lines.Length-(lines[^1]==""?1:0);
        if(count!=43||lines[0].TrimStart('\uFEFF')!=Header)
            throw new InvalidDataException("見出しと42枠すべての明示が必要です。");
        var seen=new HashSet<(int Day,int Period)>();
        var cells=new List<WeeklyCell>();
        for(int i=1;i<count;i++)
        {
            var fields=lines[i].Split('\t');
            if(fields.Length!=5||!int.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out int day)||day<1||day>7||
               !int.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out int period)||period<1||period>6||
               fields[0]!=day.ToString(CultureInfo.InvariantCulture)||fields[1]!=period.ToString(CultureInfo.InvariantCulture)||
               !seen.Add((day,period)))
                throw new InvalidDataException("曜日・時限・重複・列数を確認してください。行 "+(i+1));
            if(fields[2]=="unknown")throw new InvalidDataException("不明な授業枠があります。曜日 "+day+" / "+period+"限");
            if(fields[2]=="empty"&&fields[3]==""&&fields[4]=="")continue;
            if(fields[2]!="lesson"||!ValidLabel(fields[3])||!ValidLabel(fields[4]))
                throw new InvalidDataException("授業枠の状態または組・科目を確認してください。行 "+(i+1));
            cells.Add(new WeeklyCell(day%7,period,fields[3]+"・"+fields[4]));
        }
        if(seen.Count!=42||cells.Count==0)throw new InvalidDataException("完全な週間時間割と1件以上の授業が必要です。");
        return cells.OrderBy(c=>c.Period).ThenBy(c=>(c.Day+6)%7).ToArray();
    }

    private static bool ValidLabel(string s)=>s.Length is >0 and <=100&&s==s.Trim()&&
        !s.Any(char.IsControl)&&!s.Contains('・')&&!"=+-@".Contains(s[0])&&
        s is not ("考査" or "【考査】" or "不明" or "未定" or "?" or "？" or "-" or "－" or "―");

    // No direct save, automatic sync, or target selection in this contract.
    public static WeeklyPlan Prepare(SchoolData source,string versionId,string grade,string text)
    {
        var cells=Read(text);
        var version=source.Timetables.SingleOrDefault(x=>x.Id==versionId)
            ??throw new InvalidDataException("取り込み先の時間割の版を選択してください。");
        if(string.IsNullOrWhiteSpace(grade))throw new InvalidDataException("学年を指定してください。");
        string selected=grade.Trim();
        // The input explicitly covers one grade and six periods. Do not clear
        // unrelated placements when the existing target is broader than that scope.
        foreach(var slot in version.Slots)
        {
            if(slot.Day<0||slot.Day>6||slot.Period<1||slot.Period>6)
                throw new InvalidDataException("対象版に6時限外または範囲外の授業があります。通常の時間割編集を使用してください。");
            var group=source.Groups.SingleOrDefault(g=>g.Id==slot.GroupId);
            var cls=group==null?null:source.Classes.SingleOrDefault(c=>c.Id==group.ClassId);
            var existingGrade=cls==null?null:source.Grades.SingleOrDefault(g=>g.Id==cls.GradeId);
            if(existingGrade==null||existingGrade.Name!=selected)
                throw new InvalidDataException("対象版に別学年または学年不明の授業があります。通常の時間割編集を使用してください。");
        }
        return WeeklyImport.Prepare(source,versionId,selected,cells);
    }
}
