using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KomuDesk.Core;

public class BellProfile
{
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="";
    public List<Bell> Bells {get;set;}=new();
    public bool ExamOnly {get;set;}
}
public class ScheduleRule
{
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Title {get;set;}="";
    public string Source {get;set;}="local";
    public int? Weekday {get;set;}
    public int? MaxPeriod {get;set;}
    public bool Closed {get;set;}
    public string ProfileId {get;set;}="";
    public bool Automatic {get;set;}
}
public sealed record ScheduleInput(DateTime Date,string Title,string Source);
public sealed record ScheduleSuggestion(DateTime Date,string Title,int? Weekday,int? MaxPeriod,bool Closed,string ProfileId,bool Automatic,string Block)
{
    public string Summary(SchoolData data)=>string.Join(" / ",new[]{Weekday.HasValue?new[]{"日","月","火","水","木","金","土"}[Weekday.Value]+"曜時間割":"",MaxPeriod.HasValue?MaxPeriod+"限まで":"",Closed?"全休":"",data.BellProfiles.Find(p=>p.Id==ProfileId)?.Name??""}.Where(s=>s!=""));
}
public static class SchoolSetup
{
    private static string Normalize(string value)=>value.Normalize(NormalizationForm.FormKC).Trim();
    private static readonly string[] Colors={"#DDE5EF","#EAD9D9","#D9E8D8","#E9DFCF","#E4DDED","#E5E5E5"};
    public static IReadOnlyList<string> RegisterClasses(SchoolData d,string grade,IEnumerable<string> classes)
    {
        grade=grade.Trim();var names=classes.Select(c=>c.Trim()).Where(c=>c!="").Distinct(StringComparer.Ordinal).ToArray();
        if(grade==""||names.Length==0||names.Length>100)throw new InvalidDataException("学年とクラス名を確認してください。");
        var g=d.Grades.SingleOrDefault(g=>g.Name==grade);
        if(g==null){g=new Grade{Name=grade};d.Grades.Add(g);}
        var ids=new List<string>();
        foreach(var name in names)
        {
            var c=d.Classes.SingleOrDefault(c=>c.GradeId==g.Id&&c.Name==name);
            if(c==null){if(g.UseCommonClasses)throw new InvalidDataException("共通組設定にないクラスです。基本設定で組を追加するか個別設定にしてください。");c=new SchoolClass{Name=name,GradeId=g.Id,Color=Colors[d.Classes.Count%Colors.Length]};d.Classes.Add(c);}
            ids.Add(c.Id);
        }
        return ids;
    }
    public static int Register(SchoolData d,string grade,string subject,IEnumerable<string> classes)
    {
        grade=grade.Trim();subject=subject.Trim();var names=classes.Select(c=>c.Trim()).Where(c=>c!="").Distinct(StringComparer.Ordinal).ToArray();
        if(grade==""||subject==""||names.Length==0||names.Length>100)throw new InvalidDataException("学年・科目・クラスを確認してください。");
        var g=d.Grades.SingleOrDefault(g=>g.Name==grade);
        if(g==null){g=new Grade{Name=grade};d.Grades.Add(g);}
        var s=d.Subjects.SingleOrDefault(s=>s.Name==subject);
        if(s==null){s=new Subject{Name=subject};d.Subjects.Add(s);}
        int added=0;
        foreach(var name in names)
        {
            var c=d.Classes.SingleOrDefault(c=>c.GradeId==g.Id&&c.Name==name);
            if(c==null){if(g.UseCommonClasses)throw new InvalidDataException("共通組設定にないクラスです。基本設定で組を追加するか個別設定にしてください。");c=new SchoolClass{Name=name,GradeId=g.Id,Color=Colors[d.Classes.Count%Colors.Length]};d.Classes.Add(c);}
            if(!d.Groups.Any(x=>x.ClassId==c.Id&&x.SubjectId==s.Id)){d.Groups.Add(new TeachingGroup{ClassId=c.Id,SubjectId=s.Id});added++;}
        }
        return added;
    }
    public static IReadOnlyList<Slot> PasteSlots(SchoolData d,string text,IReadOnlyList<int> periods)
    {
        var lines=text.Replace("\r\n","\n").TrimEnd('\r','\n').Split('\n');
        if(lines.Length!=periods.Count)throw new InvalidDataException("時限行数が一致しません。見出しを除いたマスだけをコピーしてください。");
        var result=new List<Slot>();
        for(int i=0;i<lines.Length;i++)
        {
            var cells=lines[i].TrimEnd('\r').Split('\t');
            if(cells.Length!=7&&cells.Length!=5&&cells.Length!=6)throw new InvalidDataException("月曜から5〜7列を貼り付けてください。");
            for(int j=0;j<cells.Length;j++)
            {
                var label=Normalize(cells[j]);if(label==""||label=="-"||label=="―")continue;
                var matches=d.Groups.Where(g=>Normalize(d.GroupName(g.Id))==label||Normalize(d.Classes.Single(c=>c.Id==g.ClassId).Name+"・"+d.Subjects.Single(s=>s.Id==g.SubjectId).Name)==label).ToArray();
                if(matches.Length!=1)throw new InvalidDataException($"{i+1}行 {j+1}列：担当授業を一意に特定できません。");
                result.Add(new Slot{Day=(j+1)%7,Period=periods[i],GroupId=matches[0].Id});
            }
        }
        return result;
    }
    public static IReadOnlyList<Slot> PasteSlotRows(SchoolData d,string text,IReadOnlyList<int> periods)
    {
        if(text.Length>100000)throw new InvalidDataException("時間割テキストが大きすぎます。");
        var result=new List<Slot>();var seen=new HashSet<(int,int)>();var weekdays=new[]{"日","月","火","水","木","金","土"};
        int lineNumber=0;
        foreach(var line in text.Replace("\r\n","\n").Split('\n')){
            lineNumber++;if(string.IsNullOrWhiteSpace(line))continue;
            var parts=line.TrimEnd('\r').Split('\t').Select(x=>x.Trim()).ToArray();
            if(parts.SequenceEqual(new[]{"曜日","時限","授業"})&&result.Count==0&&seen.Count==0)continue;
            if(parts.Length!=3)throw new InvalidDataException($"{lineNumber}行：曜日・時限・授業の3列（タブ区切り）が必要です。");
            int day=Array.IndexOf(weekdays,parts[0].Replace("曜日",""));string p=parts[1].Normalize(NormalizationForm.FormKC).Replace("限","");
            if(day<0||!int.TryParse(p,out int period)||!periods.Contains(period)||!seen.Add((day,period)))throw new InvalidDataException($"{lineNumber}行：曜日・時限または重複を確認してください。");
            var label=Normalize(parts[2]);if(label==""||label=="-"||label=="―")continue;
            var matches=d.Groups.Where(g=>Normalize(d.GroupName(g.Id))==label||Normalize(d.Classes.Single(c=>c.Id==g.ClassId).Name+"・"+d.Subjects.Single(s=>s.Id==g.SubjectId).Name)==label).ToArray();
            if(matches.Length!=1)throw new InvalidDataException($"{lineNumber}行：担当授業を一意に特定できません。");
            result.Add(new Slot{Day=day,Period=period,GroupId=matches[0].Id});
        }
        if(result.Count==0)throw new InvalidDataException("授業が1件もありません。誤った全消去を防ぐため取り込めません。");
        return result;
    }
    public static bool CanChangeClosed(SchoolData d,DateTime date)
    {
        string iso=SchoolData.Iso(date);
        return date.Date>=SchoolData.ParseDate(d.YearFrom)&&date.Date<=SchoolData.ParseDate(d.YearTo)&&!d.Actuals.Any(a=>a.Date==iso)&&!d.Changes.Any(c=>c.Date==iso&&c.Action=="replace");
    }
    public static bool SetClosedDay(SchoolData d,DateTime date,bool closed)
    {
        if(!CanChangeClosed(d,date))return false;
        string iso=SchoolData.Iso(date);var existing=d.Days.SingleOrDefault(x=>x.Date==iso);
        if(existing==null){if(closed)d.Days.Add(new DayChange{Date=iso,Closed=true});}
        else {existing.Closed=closed;if(closed)existing.ForceNormalLessons=false;if(!closed&&!existing.ForceNormalLessons&&existing.Weekday==null&&existing.MaxPeriod==null&&existing.ProfileId==""&&!existing.UseNormalBells&&existing.Reason=="")d.Days.Remove(existing);}
        return true;
    }
    public static BellProfile? ProfileFor(SchoolData d,DayChange? day,DateTime? date=null)
    {
        if(day?.ProfileId is string id&&id!="")return d.BellProfiles.Single(p=>p.Id==id);
        if(day?.UseNormalBells==true||date==null)return null;
        return d.WeekdayProfiles.TryGetValue((int)date.Value.DayOfWeek,out var weekly)
            ?d.BellProfiles.Single(p=>p.Id==weekly):null;
    }
    public static IReadOnlyList<Bell> BellsFor(SchoolData d,DayChange? day,DateTime? date=null)=>
        ProfileFor(d,day,date)?.Bells??d.Bells;
    public static IReadOnlyList<ScheduleSuggestion> Suggest(SchoolData d,IEnumerable<ScheduleInput> inputs,DateTime today)
    {
        var result=new List<ScheduleSuggestion>();
        foreach(var group in inputs.GroupBy(x=>x.Date.Date).OrderBy(x=>x.Key))
        {
            var date=group.Key;
            var matches=new List<(ScheduleRule Rule,string Title)>();
            foreach(var input in group)
            {
                var title=Normalize(input.Title);
                var rules=d.ScheduleRules.Where(r=>Normalize(r.Title)==title&&r.Source==input.Source).ToArray();
                if(rules.Length>0){matches.AddRange(rules.Select(r=>(r,input.Title)));continue;}
                var weekday=Regex.Match(title,@"^([日月火水木金土])曜(?:日)?(?:時間割|授業)$");
                var cutoff=Regex.Match(title,@"^([1-9][0-9]?)限まで$");
                var shortened=Regex.Match(title,@"^短縮(?:([1-9][0-9]?)限|授業)$");
                if(weekday.Success)matches.Add((new ScheduleRule{Weekday="日月火水木金土".IndexOf(weekday.Groups[1].Value)},input.Title));
                else if(cutoff.Success&&int.Parse(cutoff.Groups[1].Value)<=20)matches.Add((new ScheduleRule{MaxPeriod=int.Parse(cutoff.Groups[1].Value)},input.Title));
                else if(title is "休校" or "代休")matches.Add((new ScheduleRule{Closed=true},input.Title));
                else if(shortened.Success)
                {
                    var profiles=d.BellProfiles.Where(p=>Normalize(p.Name)==title).ToArray();
                    if(profiles.Length==1)matches.Add((new ScheduleRule{ProfileId=profiles[0].Id,MaxPeriod=shortened.Groups[1].Success?int.Parse(shortened.Groups[1].Value):null},input.Title));
                    else result.Add(new(date,input.Title,null,null,false,"",false,"対応する短縮時程を登録してください。"));
                }
                else if(title=="考査"&&d.BellProfiles.Count(p=>p.ExamOnly&&Normalize(p.Name)==title)==1)
                    matches.Add((new ScheduleRule{ProfileId=d.BellProfiles.Single(p=>p.ExamOnly&&Normalize(p.Name)==title).Id},input.Title));
                else if(title.Contains("考査")||title.Contains("体育祭")||title.Contains("文化祭"))
                    result.Add(new(date,input.Title,null,null,false,"",false,"授業への影響を手動で確認してください。"));
            }
            if(matches.Count==0)continue;
            var weekdays=matches.Select(x=>x.Rule.Weekday).OfType<int>().Distinct().ToArray();
            var limits=matches.Select(x=>x.Rule.MaxPeriod).OfType<int>().Distinct().ToArray();
            var profiles2=matches.Select(x=>x.Rule.ProfileId).Where(x=>x!="").Distinct().ToArray();
            bool closed=matches.Any(x=>x.Rule.Closed);
            string iso=SchoolData.Iso(date);
            string block=date<today.Date?"過去の日程は変更候補としてのみ表示":
                date<SchoolData.ParseDate(d.YearFrom)||date>SchoolData.ParseDate(d.YearTo)?"年度外":
                d.Actuals.Any(x=>x.Date==iso)?"実施済みの授業あり":
                d.Days.Any(x=>x.Date==iso)||d.Changes.Any(x=>x.Date==iso)?"既存の日別・個別変更あり":
                weekdays.Length>1||limits.Length>1||profiles2.Length>1||closed&&(weekdays.Length+limits.Length+profiles2.Length>0)?"変更候補が競合しています。":"";
            if(result.Any(r=>r.Date==date&&r.Block!="")&&block=="")block="同日に未解決の行事があります。";
            result.Add(new(date,string.Join(" / ",matches.Select(x=>x.Title).Distinct()),weekdays.FirstOrDefaultNullable(),limits.FirstOrDefaultNullable(),closed,profiles2.FirstOrDefault()??"",matches.All(x=>x.Rule.Automatic),block));
        }
        return result;
    }
    private static int? FirstOrDefaultNullable(this int[] a)=>a.Length==0?null:a[0];
    public static bool Apply(SchoolData d,ScheduleSuggestion suggestion,DateTime today)
    {
        var iso=SchoolData.Iso(suggestion.Date);
        if(suggestion.Block!=""||suggestion.Date<today.Date||d.Days.Any(x=>x.Date==iso)||d.Changes.Any(x=>x.Date==iso)||d.Actuals.Any(x=>x.Date==iso))return false;
        if(!suggestion.Closed&&suggestion.Weekday==null&&suggestion.MaxPeriod==null&&suggestion.ProfileId=="")return false;
        d.Days.Add(new DayChange{Date=iso,Weekday=suggestion.Weekday,MaxPeriod=suggestion.MaxPeriod,ProfileId=suggestion.ProfileId,Closed=suggestion.Closed,Reason="予定連動: "+suggestion.Title});
        return true;
    }
}
public sealed record EventImportRow(int Row,string Date,string Title,string Time,string Status);
public static class EventImport
{
    public sealed record SourceRow(int Row,string[] Values);
    public sealed record SourceSample(string[] Columns,string[] AvailableColumns,SourceRow[] Rows);
    public static SourceSample Sample(string path,string sheet)
    {
        using var book=new LegacyWorkbook(path);var visible=book.SheetVisibility(sheet);
        if(visible.Hidden||sheet.Equals("SelectOption",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("非表示または補助シートは対象外です。");
        var rows=book.Rows(sheet,ignoreFormattingOnly:true,visible:visible);
        var available=rows.Values.SelectMany(r=>r.Keys).Distinct().OrderBy(GenericRoster.ColumnNumber).ToArray();var columns=available.Take(12).ToArray();
        string Show(LegacyWorkbook.Cell c){if(c.Error||c.CacheMissing)return "［要確認］";if(c.DisplayUnsupported)return "［表示形式要確認］";var value=c.Display??c.Value;return value.Length>120?value[..120]+"…":value;}
        return new(columns,available,rows.OrderBy(r=>r.Key).Take(12).Select(r=>new SourceRow(r.Key,columns.Select(c=>r.Value.TryGetValue(c,out var cell)?Show(cell):"").ToArray())).ToArray());
    }
    public static string ReviewStamp(SchoolData d)=>System.Text.Json.JsonSerializer.Serialize(d)+"\n"+System.Text.Json.JsonSerializer.Serialize(d.AutoGoogleEvents);
    public static string ReviewSummary(IReadOnlyList<EventImportRow> rows)=>$"追加 {rows.Count(r=>r.Status=="追加")} / 既存 {rows.Count(r=>r.Status=="既存")} / 要確認 {rows.Count(r=>r.Status.StartsWith("要確認"))} / 見出し {rows.Count(r=>r.Status=="見出し・対象外")}";
    public static IReadOnlyList<EventImportRow> Prepare(SchoolData d,string path,string sheet,string dateColumn,string titleColumn,string timeColumn,int start)
    {
        using var book=new LegacyWorkbook(path);
        if(start<1||start>100000||!Regex.IsMatch(dateColumn,@"^[A-Z]{1,3}$")||!Regex.IsMatch(titleColumn,@"^[A-Z]{1,3}$")||(timeColumn!=""&&!Regex.IsMatch(timeColumn,@"^[A-Z]{1,3}$"))||dateColumn==titleColumn||timeColumn==dateColumn||timeColumn==titleColumn)throw new InvalidDataException("列・開始行を確認してください。");
        var visibility=book.SheetVisibility(sheet);
        if(visibility.Hidden||sheet.Equals("SelectOption",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("非表示または補助シートは取り込めません。");
        var selectedColumns=new[]{dateColumn,titleColumn,timeColumn}.Where(c=>c!="").Select(GenericRoster.ColumnNumber).ToArray();
        if(selectedColumns.Any(n=>n<1||n>16384||visibility.HiddenColumns.Contains(n)))throw new InvalidDataException("指定列が非表示または範囲外です。Excelで確認してください。");
        LegacyWorkbook.GuardUnmerged(visibility,start,100000,selectedColumns);
        var rows=book.Rows(sheet,ignoreFormattingOnly:true,visible:visibility);
        var candidates=new List<(int Row,string Date,string Title,string Time)>();
        var output=new List<EventImportRow>();
        foreach(var (number,row) in rows.OrderBy(x=>x.Key).Where(x=>x.Key>=start))
        {
            if(output.Count+candidates.Count>=10000)throw new InvalidDataException("予定は1万行までです。");
            // Validate each selected field independently so one bad cell does not conceal the others.
            LegacyWorkbook.Cell? Cell(string col)=>col!=""&&row.TryGetValue(col,out var c)?c:null;
            var dc=Cell(dateColumn);var tc=Cell(titleColumn);var tm=Cell(timeColumn);
            bool HasInput(LegacyWorkbook.Cell? c)=>c!=null&&(c.Error||c.CacheMissing||!string.IsNullOrWhiteSpace(c.Value));
            if(!HasInput(dc)&&!HasInput(tc)&&!HasInput(tm))continue;
            var errors=new List<string>();
            string Check(string col,string field,Func<string> read)
            {
                try{return read();}
                catch(InvalidDataException e){errors.Add(col+number+"（"+field+"）: "+e.Message);return "";}
                catch(Exception e)when(e is FormatException or ArgumentException){errors.Add(col+number+"（"+field+"）: 形式を確認してください。");return "";}
            }
            string date=Check(dateColumn,"日付",()=>{
                if(dc==null||!HasInput(dc))throw new InvalidDataException("日付を入力してください。");
                return SchoolData.Iso(book.Date(dc));
            });
            string title=Check(titleColumn,"予定名",()=>{
                if(tc==null||!HasInput(tc))throw new InvalidDataException("予定名を入力してください。");
                return LegacyWorkbook.VisibleLabel(tc);
            });
            string time=timeColumn==""?"":Check(timeColumn,"時刻",()=>tm==null?"":LegacyWorkbook.EventTime(tm));
            if(errors.Count==0)candidates.Add((number,date,title,time));
            else output.Add(new(number,date,title,time,"要確認: "+string.Join(" / ",errors)));
        }
        return Classify(d,candidates,output);
    }
    public static IReadOnlyList<EventImportRow> Paste(SchoolData d,string text)
    {
        if(text.Length>2_000_000)throw new InvalidDataException("貼り付けが大きすぎます。");
        // Excel clipboard TSV: keep quoted tabs/newlines, empty cells and original logical row numbers.
        // Recognize only an unambiguous first header. Never infer a missing year or treat a pasted number as an Excel date serial.
        var sheet=GenericRoster.ReadDelimited(text,'\t');
        if(sheet.Cells.Any(c=>c.Row>10000))throw new InvalidDataException("予定は1万行までです。");
        var candidates=new List<(int Row,string Date,string Title,string Time)>();var errors=new List<EventImportRow>();
        bool first=true;
        string Structural(string value)=>value.Normalize(System.Text.NormalizationForm.FormKC).Trim();
        foreach(var row in sheet.Cells.GroupBy(c=>c.Row).OrderBy(g=>g.Key))
        {
            var cols=row.OrderBy(c=>c.Column).Select(c=>c.Value).ToArray();
            if(cols.All(string.IsNullOrWhiteSpace))continue;
            bool header=first&&cols.Length is >=2 and <=3
                &&(Structural(cols[0]) is "日付" or "年月日" or "予定日")
                &&(Structural(cols[1]) is "予定" or "予定名" or "名称" or "行事" or "行事名")
                &&(cols.Length==2||(Structural(cols[2]) is "" or "時刻" or "開始時刻" or "開始時間"));
            first=false;
            if(header){errors.Add(new(row.Key,"","","","見出し・対象外"));continue;}
            string dateText=Structural(cols[0]),time=cols.Length==3?Structural(cols[2]):"";
            string? normalizedTime=time==""?"":Agenda.NormalizeTime(time);
            if(cols.Length is <2 or >3||!DateTime.TryParseExact(dateText,new[]{"yyyy-MM-dd","yyyy/M/d","yyyy/MM/dd","yyyy年M月d日"},CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)||string.IsNullOrWhiteSpace(cols[1])||normalizedTime==null)
            {errors.Add(new(row.Key,"","","","要確認: 日付・予定名・時刻を確認"));continue;}
            candidates.Add((row.Key,SchoolData.Iso(date),cols[1].Trim(),normalizedTime));
        }
        return Classify(d,candidates,errors);
    }
    private static IReadOnlyList<EventImportRow> Classify(SchoolData d,List<(int Row,string Date,string Title,string Time)> candidates,List<EventImportRow> output)
    {
        var existing=d.Events.GroupBy(e=>(e.Date,e.Title,e.Time)).ToDictionary(g=>g.Key,g=>g.Count());
        var seen=new Dictionary<(string,string,string),int>();
        foreach(var row in candidates)
        {
            var key=(row.Date,row.Title,row.Time);int n=seen.GetValueOrDefault(key)+1;seen[key]=n;
            output.Add(new(row.Row,row.Date,row.Title,row.Time,n<=existing.GetValueOrDefault(key)?"既存":"追加"));
        }
        return output.OrderBy(r=>r.Row).ToArray();
    }
    public static int Add(SchoolData d,IEnumerable<EventImportRow> rows)
    {
        int n=0;foreach(var row in rows.Where(r=>r.Status=="追加")){d.Events.Add(new LocalEvent{Date=row.Date,Title=row.Title,Time=row.Time});n++;}return n;
    }
}
