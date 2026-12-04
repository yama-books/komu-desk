using System.Globalization;
using System.Text;
namespace KomuDesk.Core;
public sealed record AttendancePasteCell(int Row,int Column,int Code);
public static class AttendanceReports
{
    public static ReportTable Table(IReadOnlyList<RosterStudent> pupils,IReadOnlyList<AttendanceColumn> columns,IReadOnlyList<AttendanceSession> records,bool totals=true)
    {
        var map=records.ToDictionary(s=>s.Key);
        var headers=new List<string>{"番号","氏名"};
        headers.AddRange(columns.Select(c=>c.Key.Date+" "+c.Key.Period+"限"+(c.Available?"":"（要確認）")));
        if(totals)headers.AddRange(new[]{"出席","欠席","特殊欠席","遅刻","早退","未入力"});
        var rows=new List<object?[]>();
        foreach(var p in pupils)
        {
            var row=new List<object?>{p.Number,p.Name};
            foreach(var c in columns)
            {
                var s=map.GetValueOrDefault(c.Key);
                var e=s?.Entries.SingleOrDefault(e=>e.StudentId==p.Id);
                if(e!=null)row.Add(e.Code);
                else if(s?.ConfirmedStudentIds is {} ids&&!ids.Contains(p.Id)||!p.ActiveOn(c.Key.Date))row.Add("対象外");
                else row.Add("未入力");
            }
            if(totals)
            {
                var t=Attendance.Totals(columns,records,p.Id,p);
                row.AddRange(new object?[]{t.Present,t.Absent,t.Special,t.Late,t.Early,t.Unentered});
            }
            rows.Add(row.ToArray());
        }
        return new("出欠簿",headers.ToArray(),rows);
    }
    // Blank cells are deliberately no-ops. No formula evaluation, inferred attendance or partial save.
    public static AttendancePasteCell[] ParsePaste(string value,int maxRows,int maxColumns)
    {
        if(value.Length>20000||maxRows<1||maxColumns<1)throw new InvalidDataException("貼付範囲が不正です。");
        var lines=value.Replace("\r\n","\n").TrimEnd('\r','\n').Split('\n');
        if(lines.Length>maxRows)throw new InvalidDataException("生徒行の範囲を超えています。");
        var result=new List<AttendancePasteCell>();
        int? width=null;
        for(int i=0;i<lines.Length;i++)
        {
            var cells=lines[i].Split('\t');
            if(cells.Length>maxColumns||width.HasValue&&width.Value!=cells.Length)throw new InvalidDataException("矩形の貼付範囲を確認してください。");
            width=cells.Length;
            for(int j=0;j<cells.Length;j++)
            {
                var c=cells[j].Normalize(NormalizationForm.FormKC).Trim();
                if(c=="")continue;
                if(c.Length!=1||c[0]<'0'||c[0]>'4')throw new InvalidDataException("出欠コードは0〜4のみです。");
                result.Add(new(i,j,c[0]-'0'));
                if(result.Count>500)throw new InvalidDataException("一度の貼付は500セルまでです。");
            }
        }
        return result.ToArray();
    }
}
