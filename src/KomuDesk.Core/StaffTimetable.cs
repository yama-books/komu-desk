using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KomuDesk.Core;

// The weekly table of all teachers. It holds names, so it is kept apart from SchoolData and never leaves this PC.
public sealed class StaffSlot{public int Day{get;set;}public int Period{get;set;}public string Label{get;set;}="";public string Kind{get;set;}="lesson";} // lesson, duty or off
public sealed class StaffTeacher
{
    public string Id{get;set;}=Guid.NewGuid().ToString("N");public string Name{get;set;}="";public string Subject{get;set;}="";public string Role{get;set;}="";public string Note{get;set;}="";
    public List<StaffSlot> Slots{get;set;}=new();
}
// One lesson that changes hands. A chain of these keeps every class taught in every period.
public sealed class SwapMove
{
    public string Date{get;set;}="";public int Period{get;set;}public string Label{get;set;}="";
    public string FromId{get;set;}="";public string FromName{get;set;}="";public string ToId{get;set;}="";public string ToName{get;set;}="";
}
// What the exchange did to the own timetable, and what the period held before.
public sealed class SwapChange{public string Date{get;set;}="";public int Period{get;set;}public string GroupId{get;set;}="";public LessonChange? Before{get;set;}} // an empty group is a cancelled period
public sealed class LessonSwap
{
    public string Id{get;set;}=Guid.NewGuid().ToString("N");public string Kind{get;set;}="swap"; // swap, cover or trio
    public string Label{get;set;}="";public List<SwapMove> Moves{get;set;}=new();public List<SwapChange> Changes{get;set;}=new();
}
public sealed class StaffBook
{
    public int Schema{get;set;}=1;public string YearFrom{get;set;}="";public string MeId{get;set;}="";
    public List<StaffTeacher> Teachers{get;set;}=new();public List<LessonSwap> Swaps{get;set;}=new();
    public List<string> Away{get;set;}=new(); // dates on which I cannot teach
    public StaffTeacher? Me=>Teachers.Find(t=>t.Id==MeId);
    public StaffBook Clone()=>JsonSerializer.Deserialize<StaffBook>(JsonSerializer.Serialize(this))!;
    public void Validate()
    {
        void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        Require(Schema==1,"対応していない時間割表の形式です。");SchoolData.ParseDate(YearFrom);foreach(var d in Away)SchoolData.ParseDate(d);
        Require(Teachers.Count is >=1 and <=1000&&Swaps.Count<=5000&&Away.Count<=400,"時間割表の人数を確認してください。");
        Require(Teachers.Select(t=>t.Id).Distinct().Count()==Teachers.Count&&Teachers.All(t=>t.Id!=""&&!string.IsNullOrWhiteSpace(t.Name)&&t.Name.Length<=100),"先生の名前を確認してください。");
        Require(Me!=null,"自分の名前を選んでください。");
        foreach(var t in Teachers)Require(t.Slots.All(s=>s.Day is >=0 and <=6&&s.Period is >=1 and <=20&&s.Kind is "lesson" or "duty" or "off"&&s.Label.Length<=100)&&t.Slots.Select(s=>(s.Day,s.Period)).Distinct().Count()==t.Slots.Count,"時間割表のコマを確認してください。");
        foreach(var s in Swaps){Require(s.Kind is "swap" or "cover" or "trio"&&s.Moves.Count is >=1 and <=6&&s.Moves.All(m=>m.FromId!=m.ToId&&m.ToName!=""),"交換の記録を確認してください。");foreach(var m in s.Moves)SchoolData.ParseDate(m.Date);foreach(var c in s.Changes)SchoolData.ParseDate(c.Date);}
    }
}
public static class ClassLabel
{
    // Ⅱ and II, half and full width, and spaces inside a cell do not make another class.
    public static string Key(string label)
    {
        var text=new StringBuilder();foreach(char c in label)text.Append(c is >='Ⅰ' and <='Ⅵ'?(char)(c-'Ⅰ'+'\uE000'):c is >='ⅰ' and <='ⅵ'?(char)(c-'ⅰ'+'\uE000'):c);
        var key=Regex.Replace(text.ToString().Normalize(NormalizationForm.FormKC),@"[\s年組\-]","").ToUpperInvariant();
        var roman=Regex.Match(key,@"\AI{1,3}(?!I)");if(roman.Success)key=(char)('\uE000'+roman.Length-1)+key[roman.Length..];
        return key;
    }
    public static bool Same(string a,string b)=>Key(a)==Key(b);
}
public sealed record StaffRow(int Number,IReadOnlyDictionary<int,string> Left,IReadOnlyList<StaffSlot> Slots,IReadOnlyList<(int Day,int Period)> Shaded,string Note);
public sealed record StaffSheet(string Name,IReadOnlyList<int> LeftColumns,int NameColumn,int SubjectColumn,int RoleColumn,IReadOnlyList<StaffRow> Rows);
public sealed record StaffBuild(StaffBook Book,IReadOnlyList<string> Notes);
public static class StaffImport
{
    private static readonly string[] DayNames={"日","月","火","水","木","金","土"};
    private static string Plain(string text)=>Regex.Replace(text.Normalize(NormalizationForm.FormKC),@"\s","");
    private static int? DayOf(string text){var m=Regex.Match(Plain(text),@"\A([日月火水木金土])(?:曜日?)?\z");return m.Success?Array.IndexOf(DayNames,m.Groups[1].Value):null;}
    private static int? PeriodOf(string text){var m=Regex.Match(Plain(text),@"\A([1-9][0-9]?)(?:限|時限|校時|時間目)?\z");return m.Success&&int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture) is >=1 and <=20 and var n?n:null;}
    private static (int Day,int Period)? BothOf(string text){var m=Regex.Match(Plain(text),@"\A([日月火水木金土])(?:曜日?)?([1-9])限?\z");return m.Success?(Array.IndexOf(DayNames,m.Groups[1].Value),m.Groups[2].Value[0]-'0'):null;}
    private static bool Blank(string text)=>Plain(text) is "" or "-" or "―" or "‐" or "ー" or "—" or "・";
    // Meetings and homeroom occupy the teacher but are not lessons that can be exchanged.
    public static string KindOf(string label)
    {
        var text=Plain(label).ToUpperInvariant();
        if(text is "×" or "✕" or "✖" or "/" or "研" or "研究日" or "研修日" or "休" or "休み" or "不在" or "出勤なし")return "off";
        return text.Contains('会')&&!text.StartsWith("社会",StringComparison.Ordinal)||text.Contains("HR")||text.Contains("学活")||text.Contains("研修")||text.Contains("打合")?"duty":"lesson";
    }
    public static StaffSheet[] Read(string path)
    {
        using var book=new LegacyWorkbook(path);var found=new List<StaffSheet>();
        foreach(var name in book.SheetNames.Where(n=>!book.IsHidden(n)))if(ReadSheet(book,name) is {} sheet)found.Add(sheet);
        return found.Count>0?found.ToArray():throw new InvalidDataException("時間割表が見つかりません。先生が縦に並び、曜日と時限の見出しがある表を選んでください。");
    }
    private static StaffSheet? ReadSheet(LegacyWorkbook book,string name)
    {
        var visibility=book.SheetVisibility(name);var cells=new Dictionary<(int Row,int Column),string>();
        foreach(var (number,row) in book.Rows(name,true,visibility))foreach(var (letters,cell) in row)
        {
            if(cell.Error||cell.CacheMissing)throw new InvalidDataException(name+"!"+letters+number+"：計算結果がないかエラーのセルです。Excelで開いて保存し直してください。");
            var text=PastedTable.OneLine(cell.Display??cell.Value).Trim();if(text!="")cells[(number,GenericRoster.ColumnNumber(letters))]=text;
        }
        // One value written across merged cells belongs to each of them.
        foreach(var reference in visibility.Merges)
        {
            var m=Regex.Match(reference,@"\A([A-Z]{1,3})([0-9]{1,6}):([A-Z]{1,3})([0-9]{1,6})\z");if(!m.Success)continue;
            int c1=GenericRoster.ColumnNumber(m.Groups[1].Value),c2=GenericRoster.ColumnNumber(m.Groups[3].Value),r1=int.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture),r2=int.Parse(m.Groups[4].Value,CultureInfo.InvariantCulture);
            if(c2<c1||r2<r1||(long)(c2-c1+1)*(r2-r1+1)>5000||!cells.TryGetValue((r1,c1),out var text))continue;
            for(int r=r1;r<=r2;r++)for(int c=c1;c<=c2;c++)cells.TryAdd((r,c),text);
        }
        var shaded=book.ShadedCells(name);var hidden=visibility.HiddenColumns.ToHashSet();
        var byRow=cells.GroupBy(x=>x.Key.Row).OrderBy(g=>g.Key).ToDictionary(g=>g.Key,g=>g.ToDictionary(x=>x.Key.Column,x=>x.Value));
        Dictionary<int,(int Day,int Period)>? columns=null;var left=new SortedSet<int>();var rows=new List<StaffRow>();int skip=0;
        foreach(var (number,row) in byRow)
        {
            // A printed table repeats its headings on every page.
            if(Header(byRow,number) is {} header){columns=header.Columns;skip=header.Last;continue;}
            if(columns==null||number<=skip)continue;
            int first=columns.Keys.Min(),last=columns.Keys.Max();
            var before=row.Where(x=>x.Key<first&&!hidden.Contains(x.Key)).ToDictionary(x=>x.Key,x=>x.Value);
            var slots=columns.Where(x=>row.TryGetValue(x.Key,out var label)&&!Blank(label)).Select(x=>new StaffSlot{Day=x.Value.Day,Period=x.Value.Period,Label=row[x.Key],Kind=KindOf(row[x.Key])}).ToArray();
            if(slots.Length==0&&before.Values.All(Blank))continue;
            // A page title merged across the table is not a teacher.
            if(slots.Length>=5&&slots.All(s=>s.Label==slots[0].Label)&&before.Values.All(v=>v==slots[0].Label))continue;
            foreach(int c in before.Keys)left.Add(c);
            rows.Add(new(number,before,slots,columns.Where(x=>shaded.Contains((number,x.Key))&&(!row.TryGetValue(x.Key,out var label)||Blank(label))).Select(x=>x.Value).ToArray(),string.Join(" ",row.Where(x=>x.Key>last).OrderBy(x=>x.Key).Select(x=>x.Value))));
        }
        if(rows.Count==0||left.Count==0)return null;
        // Names differ on almost every row, subjects repeat, and numbers are neither.
        double Variety(int c)=>rows.Select(r=>r.Left.GetValueOrDefault(c,"")).Where(x=>!Blank(x)&&!double.TryParse(x,out _)).Distinct().Count()/(double)rows.Count;
        int nameColumn=left.OrderByDescending(Variety).ThenByDescending(c=>c).First();
        var others=left.Where(c=>c!=nameColumn&&Variety(c)>0).ToArray();int subject=others.FirstOrDefault(),role=others.Skip(1).FirstOrDefault();
        return new(name,left.ToArray(),nameColumn,subject,role,rows);
    }
    private static (Dictionary<int,(int,int)> Columns,int Last)? Header(Dictionary<int,Dictionary<int,string>> rows,int number)
    {
        var row=rows[number];
        Dictionary<int,(int,int)> Unique(IEnumerable<(int Column,(int Day,int Period) Slot)> all)=>all.OrderBy(x=>x.Column).DistinctBy(x=>x.Slot).ToDictionary(x=>x.Column,x=>x.Slot);
        var single=Unique(row.Where(x=>BothOf(x.Value)!=null).Select(x=>(x.Key,BothOf(x.Value)!.Value)));if(single.Count>=5)return (single,number);
        var days=row.Where(x=>DayOf(x.Value)!=null).OrderBy(x=>x.Key).Select(x=>(Column:x.Key,Day:DayOf(x.Value)!.Value)).ToArray();
        if(days.Select(x=>x.Day).Distinct().Count()<3)return null;
        for(int next=number+1;next<=number+2;next++)
        {
            if(!rows.TryGetValue(next,out var below))continue;
            var columns=Unique(below.Where(x=>x.Key>=days[0].Column&&PeriodOf(x.Value)!=null).Select(x=>(x.Key,(days.Last(d=>d.Column<=x.Key).Day,PeriodOf(x.Value)!.Value))));
            if(columns.Count>=5)return (columns,next);
        }
        return null;
    }
    public static StaffBuild Build(IReadOnlyList<StaffSheet> sheets,string yearFrom,int? nameColumn=null,bool shadedOff=true,IReadOnlyDictionary<string,string>? kinds=null,StaffBook? previous=null)
    {
        var teachers=new List<StaffTeacher>();var notes=new List<string>();
        foreach(var sheet in sheets)foreach(var row in sheet.Rows)
        {
            string Left(int c)=>c>0&&row.Left.TryGetValue(c,out var text)&&!Blank(text)?text:"";
            var name=Left(nameColumn??sheet.NameColumn);var slots=row.Slots.Select(s=>new StaffSlot{Day=s.Day,Period=s.Period,Label=s.Label,Kind=kinds?.GetValueOrDefault(s.Label)??s.Kind}).ToList();
            if(shadedOff)slots.AddRange(row.Shaded.Select(x=>new StaffSlot{Day=x.Day,Period=x.Period,Kind="off"}));
            if(name=="")
            {
                if(row.Slots.Count==0)continue;
                name=(Left(sheet.SubjectColumn)+" "+row.Number+"行目").Trim();notes.Add(sheet.Name+" "+row.Number+"行目の名前が空です。");
            }
            // The same person on two rows or pages is one teacher, unless the rows disagree.
            var same=teachers.Find(t=>Plain(t.Name)==Plain(name));
            if(same!=null)
            {
                foreach(var slot in slots)
                {
                    var old=same.Slots.Find(s=>s.Day==slot.Day&&s.Period==slot.Period);
                    if(old==null)same.Slots.Add(slot);
                    else if(old.Kind=="off"){same.Slots.Remove(old);same.Slots.Add(slot);}
                    else if(slot.Kind!="off"&&!ClassLabel.Same(old.Label,slot.Label))throw new InvalidDataException("「"+name+"」の行が2つあり、"+DayNames[slot.Day]+"曜"+slot.Period+"限の内容が違います。使うシートを1つに絞るか、Excelで名前を区別してください。");
                }
                continue;
            }
            teachers.Add(new StaffTeacher{Id=previous?.Teachers.Find(t=>Plain(t.Name)==Plain(name))?.Id??Guid.NewGuid().ToString("N"),Name=name,Subject=Left(sheet.SubjectColumn),Role=Left(sheet.RoleColumn),Note=row.Note,Slots=slots});
        }
        if(teachers.Count==0)throw new InvalidDataException("先生の行が見つかりません。名前の列を確認してください。");
        var book=new StaffBook{YearFrom=yearFrom,Teachers=teachers,Swaps=previous?.YearFrom==yearFrom?previous.Clone().Swaps:new(),Away=previous?.YearFrom==yearFrom?previous.Away.ToList():new()};
        if(teachers.Any(t=>t.Id==previous?.MeId))book.MeId=previous!.MeId;
        return new(book,notes);
    }
}
