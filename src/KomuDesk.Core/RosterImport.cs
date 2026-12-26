using System.Globalization;
using System.Text;
namespace KomuDesk.Core;
public sealed record RosterStudent(string Id,string Year,string ClassId,int Number,string Name,string SurnameKana,string GivenKana,string SourceCode,string? EnrolledFrom=null,string? EnrolledTo=null,string? PersonId=null,RosterIdentityChange[]? IdentityHistory=null,string? FullReading=null,Dictionary<string,string>? Extra=null)
{
    public string StablePersonId=>PersonId??Id;
    public bool ActiveOn(string date)=>string.CompareOrdinal(date,EnrolledFrom??Year)>=0&&(EnrolledTo==null||string.CompareOrdinal(date,EnrolledTo)<=0);
}
public sealed record RosterIdentityChange(int Number,string Name,string SurnameKana,string GivenKana,DateTimeOffset ChangedUtc);
public sealed record RosterInput(int Row,string Code,string ClassCode,int Number,string Name,string SurnameKana,string GivenKana);
public sealed record RosterParse(IReadOnlyList<RosterInput> Rows,int BlankRows,IReadOnlyList<int> InvalidRows);
public sealed record RosterPreview(RosterInput Input,string ClassName,string ClassId,string Status);
public static class RosterImport
{
    public static string NormalizeCode(string s)=>s.Normalize(NormalizationForm.FormKC).Trim();
    public static RosterParse Parse(string text)
    {
        if(text.Length>2_000_000)throw new InvalidDataException("名列が大きすぎます。");
        var lines=PastedTable.Read(text);if(lines.Length>10001)throw new InvalidDataException("1万行まで取り込めます。");
        var rows=new List<RosterInput>();var invalid=new List<int>();int blank=0;
        for(int i=0;i<lines.Length;i++)
        {
            if(lines[i].All(string.IsNullOrWhiteSpace))continue;
            var c=lines[i].Select(PastedTable.OneLine).ToArray();int offset=c.Length==6?1:c.Length==5?0:-1;
            if(offset<0){invalid.Add(i+1);continue;}
            string code=offset==1?NormalizeCode(c[0]):"",cls=NormalizeCode(c[offset]),num=NormalizeCode(c[offset+1]),name=c[offset+2].Trim(),surname=c[offset+3].Trim(),given=c[offset+4].Trim();
            if(i==0&&(cls.Contains("組")||cls=="クラス")&&num.Contains("番")&&(name.Contains("氏名")||name.Contains("名前")))continue;
            if(name==""){blank++;continue;}
            if(cls.Length==0||cls.Length>40||code.Length>80||name.Length>100||surname.Length>100||given.Length>100||!int.TryParse(num,NumberStyles.None,CultureInfo.InvariantCulture,out int n)||n<1||n>9999){invalid.Add(i+1);continue;}
            rows.Add(new(i+1,code,cls,n,name,surname,given));
        }
        return new(rows,blank,invalid);
    }
    public static IReadOnlyList<RosterPreview> Preview(SchoolData school,string gradeId,RosterParse input,IReadOnlyDictionary<string,string> mapping,IReadOnlyList<RosterStudent> existing)
    {
        if(!school.Grades.Any(g=>g.Id==gradeId))throw new InvalidDataException("学年を指定してください。");
        var classes=school.Classes.Where(c=>c.GradeId==gradeId).ToDictionary(c=>c.Id);
        var codes=input.Rows.Select(x=>x.ClassCode).Distinct().ToArray();
        if(codes.Any(c=>!mapping.ContainsKey(c)||!classes.ContainsKey(mapping[c]))||codes.Select(c=>mapping[c]).Distinct().Count()!=codes.Length)throw new InvalidDataException("組コードと対象クラスを一対一で対応させてください。");
        var repeated=input.Rows.GroupBy(r=>(mapping[r.ClassCode],r.Number)).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        var old=existing.Where(s=>s.Year==school.YearFrom&&s.EnrolledTo==null).ToDictionary(s=>(s.ClassId,s.Number));
        return input.Rows.Select(r=>{
            string id=mapping[r.ClassCode];var key=(id,r.Number);
            string status=repeated.Contains(key)?"重複・要確認":!old.TryGetValue(key,out var s)?"追加":s.Name==r.Name&&s.SurnameKana==r.SurnameKana&&s.GivenKana==r.GivenKana?"既存":"差異・要確認";
            return new RosterPreview(r,classes[id].Name,id,status);
        }).ToArray();
    }
    public static List<RosterStudent> Add(string year,IReadOnlyList<RosterStudent> existing,IReadOnlyList<RosterPreview> preview,string? enrolledFrom=null)
    {
        var result=existing.ToList();var keys=existing.Where(s=>s.EnrolledTo==null).Select(s=>(s.Year,s.ClassId,s.Number)).ToHashSet();
        foreach(var p in preview.Where(p=>p.Status=="追加"))
        {
            var r=p.Input;if(!keys.Add((year,p.ClassId,r.Number)))continue;
            result.Add(new(Guid.NewGuid().ToString("N"),year,p.ClassId,r.Number,r.Name,r.SurnameKana,r.GivenKana,r.Code,enrolledFrom==year?null:enrolledFrom));
        }
        Validate(result);return result;
    }
    public static RosterStudent ReviseIdentity(RosterStudent pupil,int number,string name,string surname,string given,DateTimeOffset now)
    {
        if(pupil.Number==number&&pupil.Name==name&&pupil.SurnameKana==surname&&pupil.GivenKana==given)return pupil;
        var history=(pupil.IdentityHistory??Array.Empty<RosterIdentityChange>()).Append(new(pupil.Number,pupil.Name,pupil.SurnameKana,pupil.GivenKana,now.ToUniversalTime())).ToArray();
        return pupil with{Number=number,Name=name,SurnameKana=surname,GivenKana=given,IdentityHistory=history};
    }
    public static List<RosterStudent> Transfer(IReadOnlyList<RosterStudent> existing,string id,string targetClass,int number,string start,IReadOnlyList<AttendanceSession> attendance)
    {
        var pupil=existing.Single(s=>s.Id==id);
        var date=SchoolData.ParseDate(start);var from=SchoolData.ParseDate(pupil.EnrolledFrom??pupil.Year);
        if(pupil.EnrolledTo!=null||targetClass==pupil.ClassId||date<=from||attendance.Any(s=>string.CompareOrdinal(s.Key.Date,start)>=0&&Attendance.ReferencesStudent(new[]{s},id)))throw new InvalidDataException("転籍日・既存出欠と競合しています。");
        var next=existing.Select(s=>s.Id==id?s with{EnrolledTo=SchoolData.Iso(date.AddDays(-1))}:s).ToList();
        next.Add(new RosterStudent(Guid.NewGuid().ToString("N"),pupil.Year,targetClass,number,pupil.Name,pupil.SurnameKana,pupil.GivenKana,"",start,null,pupil.StablePersonId,FullReading:pupil.FullReading,Extra:pupil.Extra));
        Validate(next);return next;
    }
    public static void Validate(IReadOnlyList<RosterStudent> students)
    {
        if(students.Count>20000||students.Select(s=>s.Id).Distinct().Count()!=students.Count||
           students.Any(s=>!Guid.TryParseExact(s.Id,"N",out _)||!Guid.TryParseExact(s.StablePersonId,"N",out _)||s.IdentityHistory is {} history&&(history.Length>1000||history.Any(h=>h.Number is <1 or >9999||string.IsNullOrWhiteSpace(h.Name)||h.Name.Length>100||h.SurnameKana.Length>100||h.GivenKana.Length>100))||string.IsNullOrWhiteSpace(s.ClassId)||s.Number is <1 or >9999||string.IsNullOrWhiteSpace(s.Name)||s.Name.Length>100||s.SurnameKana.Length>100||s.GivenKana.Length>100||s.SourceCode.Length>80||(s.FullReading?.Length??0)>200||s.Extra is {} extra&&(extra.Count>40||extra.Any(x=>string.IsNullOrWhiteSpace(x.Key)||x.Key.Length>100||x.Value==null||x.Value.Length>2000))||
              !DateTime.TryParseExact(s.Year,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)))throw new InvalidDataException("名列データの形式が不正です。");
        foreach(var s in students)
        {
            var year=SchoolData.ParseDate(s.Year);
            if(!DateTime.TryParseExact(s.EnrolledFrom??s.Year,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var from)||from<year||(from-year).TotalDays>730||
                s.EnrolledTo!=null&&(!DateTime.TryParseExact(s.EnrolledTo,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var end)||end<from||(end-year).TotalDays>730))
                throw new InvalidDataException("在籍期間が不正です。");
        }
        foreach(var group in students.GroupBy(s=>(s.Year,s.StablePersonId)))
        {
            string? previous=null;bool first=true;
            foreach(var s in group.OrderBy(s=>s.EnrolledFrom??s.Year,StringComparer.Ordinal))
            {
                if(!first&&(previous==null||string.CompareOrdinal(previous,s.EnrolledFrom??s.Year)>=0))throw new InvalidDataException("同一生徒の在籍期間が重複しています。");
                first=false;previous=s.EnrolledTo;
            }
        }
        foreach(var group in students.GroupBy(s=>(s.Year,s.ClassId,s.Number)))
        {
            string? previous=null;bool first=true;
            foreach(var s in group.OrderBy(s=>s.EnrolledFrom??s.Year,StringComparer.Ordinal))
            {
                if(!first&&(previous==null||string.CompareOrdinal(previous,s.EnrolledFrom??s.Year)>=0))throw new InvalidDataException("同じ出席番号の在籍期間が重複しています。");
                first=false;previous=s.EnrolledTo;
            }
        }
    }
}
