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
        return WeeklyImport.Prepare(source,versionId,grade,cells);
    }
}
