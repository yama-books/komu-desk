using System.Globalization;
using System.Text;

namespace KomuDesk.Core;

// Personal data stays in these ephemeral objects. No SchoolData persistence or network access.
public sealed record RosterCell(int Row,int Column,string Value,bool Formula=false,bool Invalid=false,string? RawValue=null,int? OriginalRow=null,int? OriginalColumn=null);
public sealed record RosterSheet(string Name,RosterCell[] Cells,bool Hidden=false,int[]? HiddenRows=null,int[]? HiddenColumns=null,string[]? Merges=null,bool Transposed=false,string? ReadError=null);
public sealed record RosterRegion(int Header,int FirstRow,int LastRow,int FirstColumn,int LastColumn,Dictionary<string,int> Roles,string? GradeId=null,string? ClassId=null);
public sealed record RosterRowCandidate(string Sheet,int Row,int FirstColumn,int LastColumn,string GradeId,string ClassId,int? Number,string Name,string Reading,string StudentCode,string Status,string Reason,RosterCell[] Raw,string SurnameKana="",string GivenKana="",Dictionary<string,string>? Extra=null);
public sealed record RosterAnalysis(RosterRegion[] Regions,RosterRowCandidate[] Rows);

public static class GenericRoster
{
    private const int MaxCells=300000, MaxRows=100000, MaxCols=16384, MaxText=2_000_000;
    private static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    private static string Norm(string s)=>s.Normalize(NormalizationForm.FormKC).Trim();
    private static string Header(string s)=>string.Concat(Norm(s).ToLowerInvariant().Where(c=>!char.IsWhiteSpace(c)));
    private static readonly Dictionary<string,string> Aliases=new()
    {
        ["学年番号"]="grade-number",["学年コード"]="grade-number",["gradecode"]="grade-number",["学年"]="grade-name",["学年名"]="grade-name",["年"]="grade-name",["grade"]="grade-name",
        ["組番号"]="class-number",["クラス番号"]="class-number",["組コード"]="class-number",["classcode"]="class-number",["組"]="class-name",["クラス"]="class-name",["学級"]="class-name",["組名"]="class-name",["class"]="class-name",
        ["出席番号"]="number",["番号"]="number",["番"]="number",["no."]="number",["no"]="number",
        ["氏名"]="name",["3氏名"]="name",["生徒名"]="name",["名前"]="name",["姓名"]="name",["name"]="name",["姓"]="surname",["名"]="given",
        ["フリガナ"]="reading",["ふりがな"]="reading",["読み"]="reading",["カナ"]="reading",["よみがな"]="reading",
        ["姓カナ"]="surname-kana",["姓(カナ)"]="surname-kana",["姓(かな)"]="surname-kana",["名カナ"]="given-kana",["名(カナ)"]="given-kana",["名(かな)"]="given-kana",["学籍番号"]="student-code",["生徒id"]="student-code",["学籍id"]="student-code",["id"]="student-code",["個人id"]="student-code",["生徒コード"]="student-code",["学籍コード"]="student-code",["学生id"]="student-code"
    };
    public static RosterSheet Transpose(RosterSheet sheet)
    {
        ValidateCells(sheet);Need(sheet.Cells.All(c=>c.Row<=MaxCols)&&(sheet.HiddenRows??Array.Empty<int>()).All(n=>n<=MaxCols),"転置後の列数が上限を超えます。");
        var cells=sheet.Cells.Select(c=>c with{Row=c.Column,Column=c.Row,OriginalRow=sheet.Transposed?null:c.Row,OriginalColumn=sheet.Transposed?null:c.Column}).ToArray();
        return sheet with{Cells=cells,HiddenRows=sheet.HiddenColumns,HiddenColumns=sheet.HiddenRows,Transposed=!sheet.Transposed};
    }
    public static int ColumnNumber(string letters)
    {
        int n=0;foreach(char c in letters){Need(c is >= 'A' and <= 'Z',"列番号が不正です。");n=checked(n*26+c-'A'+1);}Need(n is >=1 and <=MaxCols,"列番号が範囲外です。");return n;
    }
    public static Encoding Cp932(){Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);return Encoding.GetEncoding(932,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);}
    public static string[] Roles=>Aliases.Values.Distinct().Order().ToArray();
    public static RosterSheet[] ReadFile(string path,Encoding? csvEncoding=null,bool isolateSheets=false,bool visibleOnly=false)
    {
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is ".xlsx" or ".xlsm")
        {
            using var wb=new LegacyWorkbook(path);var result=new List<RosterSheet>();int total=0;
            foreach(var sheet in wb.SheetNames)
            {
                if(visibleOnly&&(wb.IsHidden(sheet)||sheet.Equals("SelectOption",StringComparison.OrdinalIgnoreCase)))continue;
                try
                {
                    var visibility=wb.SheetVisibility(sheet);
                    // Ignore formatting-only empty cells, not cached formulas/errors or values.
                    var cells=wb.Rows(sheet,ignoreFormattingOnly:true,visible:visibleOnly?visibility:null).SelectMany(r=>r.Value.Where(c=>c.Value.Value!=""||c.Value.CacheMissing||c.Value.Error).Select(c=>new RosterCell(r.Key,ColumnNumber(c.Key),visibleOnly&&c.Value.DisplayUnsupported?"（表示形式未対応）":c.Value.Display??c.Value.Value,c.Value.HasFormula,c.Value.Error||c.Value.CacheMissing||visibleOnly&&c.Value.DisplayUnsupported,visibleOnly||c.Value.Display==null?null:c.Value.Value))).ToArray();
                    ValidateCells(new(sheet,cells));Need(total+cells.Length<=MaxCells,"名列セル数が上限を超えています。");total+=cells.Length;
                    result.Add(new(sheet,cells,visibility.Hidden,visibility.HiddenRows,visibility.HiddenColumns,visibility.Merges));
                }
                catch(Exception ex) when(isolateSheets && ex is InvalidDataException or System.Xml.XmlException or ArgumentException or OverflowException or FormatException)
                {result.Add(new(sheet,Array.Empty<RosterCell>(),wb.IsHidden(sheet),ReadError:"シートの構造・座標・サイズが非対応です。Excelで別名保存したコピーをお試しください。"));}
            }
            return result.ToArray();
        }
        Need(ext==".csv"||ext==".tsv","この形式は未対応です。ExcelでxlsxまたはCSVに保存してください。");
        Need(new FileInfo(path).Length<=8_000_000,"名列ファイルが大きすぎます。");
        using var stream=new StreamReader(path,csvEncoding??new UTF8Encoding(false,true),detectEncodingFromByteOrderMarks:true);
        var buffer=new char[MaxText+1];int read=stream.ReadBlock(buffer,0,buffer.Length);Need(read<=MaxText&&stream.Peek()==-1,"名列テキストが大きすぎます。");
        return new[]{ReadDelimited(new string(buffer,0,read),ext==".csv"?',':'\t')};
    }
    public static RosterSheet ReadDelimited(string text,char separator)
    {
        Need(separator is ',' or '\t',"区切り文字が不正です。");Need(text.Length<=MaxText,"名列テキストが大きすぎます。");
        var result=new List<RosterCell>();var field=new StringBuilder();int row=1,col=1;bool quoted=false,afterQuote=false;
        void Cell()
        {
            Need(row<=MaxRows&&col<=MaxCols&&result.Count<MaxCells,"名列の行・列・セル数が上限を超えています。");
            result.Add(new(row,col++,field.ToString()));field.Clear();afterQuote=false;
        }
        for(int i=0;i<text.Length;i++)
        {
            char c=text[i];
            if(i==0&&c=='\uFEFF')continue;
            if(quoted)
            {
                if(c=='"'){if(i+1<text.Length&&text[i+1]=='"'){field.Append('"');i++;}else{quoted=false;afterQuote=true;}}
                else field.Append(c);
                continue;
            }
            if(c==separator){Cell();continue;}
            if(c=='\r'||c=='\n'){Cell();row++;col=1;if(c=='\r'&&i+1<text.Length&&text[i+1]=='\n')i++;continue;}
            Need(!afterQuote,"引用符の後に区切り文字が必要です。");
            if(c=='"'){Need(field.Length==0,"引用符の位置が不正です。");quoted=true;}
            else field.Append(c);
        }
        Need(!quoted,"CSVの引用符が閉じていません。");
        if(field.Length>0||col>1||afterQuote)Cell();
        return new("テキスト",result.ToArray());
    }
    public static Dictionary<string,int> HeaderRoles(RosterSheet sheet,int header,int left,int right)
    {
        var roles=new Dictionary<string,int>();
        foreach(var cell in sheet.Cells.Where(c=>c.Row==header&&c.Column>=left&&c.Column<=right&&!c.Invalid).OrderBy(c=>c.Column))
            if(Aliases.TryGetValue(Header(cell.Value),out var role))roles.TryAdd(role,cell.Column);
        return roles;
    }
    private static bool HasName(Dictionary<string,int> roles)=>roles.ContainsKey("name")||roles.ContainsKey("surname")&&roles.ContainsKey("given");
    public static RosterRegion[] Detect(RosterSheet sheet)
    {
        ValidateCells(sheet);
        var groups=sheet.Cells.GroupBy(c=>c.Row).OrderBy(g=>g.Key).ToArray();
        var headers=new List<(int Row,int First,int Last,Dictionary<string,int> Roles)>();
        foreach(var row in groups)
        {
            var cells=row.Where(c=>!c.Invalid&&Aliases.ContainsKey(Header(c.Value))).OrderBy(c=>c.Column).ToArray();
            var roles=new Dictionary<string,int>();int first=0,last=0;
            void Flush(){if(roles.ContainsKey("number")&&HasName(roles))headers.Add((row.Key,first,last,new(roles)));roles.Clear();first=0;last=0;}
            foreach(var c in cells)
            {
                string role=Aliases[Header(c.Value)];
                if(roles.ContainsKey(role))Flush();
                if(first==0)first=c.Column;
                roles[role]=c.Column;last=c.Column;
            }
            Flush();
        }
        int maxRow=groups.LastOrDefault()?.Key??0;
        var result=new List<RosterRegion>();
        Need(headers.Count<=1000,"見出し候補が多すぎます。領域を指定してください。");
        foreach(var h in headers)
        {
            int next=headers.Where(n=>n.Row>h.Row&&n.First<=h.Last&&n.Last>=h.First).Select(n=>n.Row).DefaultIfEmpty(maxRow+1).Min();
            if(next>h.Row+1)result.Add(new(h.Row,h.Row+1,next-1,h.First,h.Last,h.Roles));
        }
        return result.ToArray();
    }
    // Proposal only: an unlabelled first column in a single conventional table may be the source ID.
    // Do not change automatic analysis, infer identities from unrelated columns, or bypass user confirmation.
    public static RosterRegion[] Propose(RosterSheet sheet)
    {
        var detected=Detect(sheet);
        if(detected.Length!=1)return detected;
        var region=detected[0];
        var roles=new Dictionary<string,int>(region.Roles);
        int first=region.FirstColumn;
        // Propose a numeric class code only when the generic class column contains numbers throughout.
        // Explicit class-name/number mappings remain editable; no affiliation is inferred from source ID.
        if(roles.TryGetValue("class-name",out int cls)&&!roles.ContainsKey("class-number"))
        {
            var header=sheet.Cells.FirstOrDefault(c=>c.Row==region.Header&&c.Column==cls);
            var values=sheet.Cells.Where(c=>c.Column==cls&&c.Row>=region.FirstRow&&c.Row<=region.LastRow&&!string.IsNullOrWhiteSpace(c.Value)).ToArray();
            if(header!=null&&(Header(header.Value) is "組" or "クラス" or "学級")&& values.Length>0&&values.All(c=>!c.Invalid&&int.TryParse(Norm(c.Value),NumberStyles.None,CultureInfo.InvariantCulture,out int n)&&n is >=1 and <=9999))
            {roles.Remove("class-name");roles["class-number"]=cls;}
        }
        if(first==2&&!roles.ContainsKey("student-code")&&!(sheet.HiddenColumns??Array.Empty<int>()).Contains(1)
            &&!sheet.Cells.Any(c=>c.Row==region.Header&&c.Column==1&&(!string.IsNullOrWhiteSpace(c.Value)||c.Invalid))
            &&sheet.Cells.Any(c=>c.Row>=region.FirstRow&&c.Row<=region.LastRow&&c.Column==1&&!c.Invalid&&!string.IsNullOrWhiteSpace(c.Value)))
        {roles["student-code"]=1;first=1;}
        return new[]{region with{FirstColumn=first,Roles=roles}};
    }
    public static RosterRowCandidate[] MarkCrossSheetDuplicates(IEnumerable<RosterRowCandidate> rows)
    {
        var values=rows.ToArray();var duplicate=values.Where(x=>x.ClassId!=""&&x.Number.HasValue&&x.Status is "candidate" or "review").GroupBy(x=>(x.ClassId,x.Number)).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        return values.Select(x=>x.Status=="candidate"&&duplicate.Contains((x.ClassId,x.Number))?x with{Status="review",Reason="シート間の出席番号重複"}:x).ToArray();
    }
    private static void ValidateCells(RosterSheet sheet)
    {
        Need(sheet.Cells.Length<=MaxCells&&sheet.Cells.All(c=>c.Row is >=1 and <=MaxRows&&c.Column is >=1 and <=MaxCols),"名列セル数または座標が上限外です。");
        Need(sheet.Cells.Select(c=>(c.Row,c.Column)).Distinct().Count()==sheet.Cells.Length,"セル座標が重複しています。");
    }
    public static RosterAnalysis Analyze(SchoolData school,RosterSheet sheet,IReadOnlyList<RosterRegion>? manual=null,string? defaultGrade=null,string? defaultClass=null)
    {
        ValidateCells(sheet);var regions=manual?.ToArray()??Detect(sheet);Need(regions.Length<=1000,"領域数が多すぎます。");
        var output=new List<RosterRowCandidate>();var used=new HashSet<(int,int)>();
        var hiddenRows=(sheet.HiddenRows??Array.Empty<int>()).ToHashSet();var hiddenColumns=(sheet.HiddenColumns??Array.Empty<int>()).ToHashSet();
        var rows=sheet.Cells.GroupBy(c=>c.Row).ToDictionary(g=>g.Key,g=>g.OrderBy(c=>c.Column).ToArray());
        foreach(var region in regions)
        {
            Need(region.Header>=0&&region.FirstRow>region.Header&&region.LastRow>=region.FirstRow&&region.LastRow<=MaxRows&&region.FirstColumn>=1&&region.LastColumn>=region.FirstColumn&&region.LastColumn<=MaxCols,"領域範囲を確認してください。");
            Need(region.Roles.Values.Distinct().Count()==region.Roles.Count&&region.Roles.Values.All(c=>c>=region.FirstColumn&&c<=region.LastColumn),"列の対応が重複または領域外です。");
            Need(region.Roles.Keys.All(k=>Roles.Contains(k)||k.StartsWith("extra:",StringComparison.Ordinal)&&k.Length is >6 and <=106),"列役割を確認してください。");
            Need(HasName(region.Roles)&&region.Roles.ContainsKey("number"),"氏名・出席番号列を指定してください。");
            var fallbackGrade=region.GradeId??defaultGrade;var fallbackClass=region.ClassId??(region.GradeId==null?defaultClass:null);
            Need(region.GradeId==null||school.Grades.Any(g=>g.Id==region.GradeId),"領域の学年を確認してください。");
            Need(region.ClassId==null||school.Classes.Any(c=>c.Id==region.ClassId&&c.GradeId==fallbackGrade),"領域の組を確認してください。");
            foreach(var pair in rows.Where(x=>x.Key>=region.Header&&x.Key<=region.LastRow).OrderBy(x=>x.Key))
            {
                if(pair.Key!=region.Header&&pair.Key<region.FirstRow)continue;
                var cells=pair.Value.Where(c=>c.Column>=region.FirstColumn&&c.Column<=region.LastColumn).ToArray();
                if(cells.Length==0)continue;
                Need(cells.All(c=>used.Add((c.Row,c.Column))),"領域が重複しています。");
                if(pair.Key==region.Header){output.Add(new(sheet.Name,pair.Key,region.FirstColumn,region.LastColumn,"","",null,"","","","header","見出し",cells));continue;}
                string V(string role)=>region.Roles.TryGetValue(role,out var n)?cells.FirstOrDefault(c=>c.Column==n)?.Value??"":"";
                string name=V("name");if(name=="")name=string.Join(" ",new[]{V("surname"),V("given")}.Where(s=>s!=""));
                string surnameKana=V("surname-kana"),givenKana=V("given-kana");string reading=V("reading");if(reading=="")reading=surnameKana+givenKana;
                var extra=region.Roles.Keys.Where(k=>k.StartsWith("extra:",StringComparison.Ordinal)).ToDictionary(k=>k[6..],k=>V(k));
                string code=V("student-code");string grade="",cls="";
                bool numberOk=int.TryParse(Norm(V("number")),NumberStyles.None,CultureInfo.InvariantCulture,out int number)&&number is >=1 and <=9999;
                string reason="",status="candidate";
                if(cells.All(c=>string.IsNullOrWhiteSpace(c.Value)&&!c.Invalid)){status="blank";reason="空欄";}
                else if(sheet.Hidden||hiddenRows.Contains(pair.Key)||cells.Any(c=>hiddenColumns.Contains(c.Column))){status="review";reason="非表示シート・行・列の内容を確認";}
                else if(cells.Any(c=>c.Invalid&&region.Roles.Values.Contains(c.Column))){status="review";reason="登録対象セルの表示値を確認（表示形式・未計算・エラー）";}
                else if(string.IsNullOrWhiteSpace(name)||!numberOk){status="review";reason="氏名・出席番号が不足または不正";}
                else
                {
                    var g=SchoolMaster.ResolveGrade(school,V("grade-number"),V("grade-name"));
                    grade=g.Status=="未指定"&&fallbackGrade!=null?fallbackGrade:g.Id??"";
                    if(!school.Grades.Any(x=>x.Id==grade)){status="review";reason="学年："+g.Status;}
                    else
                    {
                        var c=SchoolMaster.ResolveClass(school,grade,V("class-number"),V("class-name"));
                        cls=c.Status=="未指定"&&fallbackClass!=null?fallbackClass:c.Id??"";
                        if(!school.Classes.Any(x=>x.Id==cls&&x.GradeId==grade)){status="review";reason="組："+c.Status;}
                    }
                }
                output.Add(new(sheet.Name,pair.Key,region.FirstColumn,region.LastColumn,grade,cls,numberOk?number:null,name,reading,code,status,reason,cells,surnameKana,givenKana,extra));
            }
        }
        foreach(var pair in rows.OrderBy(x=>x.Key))
        {
            var cells=pair.Value.Where(c=>!used.Contains((c.Row,c.Column))).ToArray();
            if(cells.Length==0)continue;
            bool empty=cells.All(c=>string.IsNullOrWhiteSpace(c.Value)&&!c.Invalid);
            output.Add(new(sheet.Name,pair.Key,cells.Min(c=>c.Column),cells.Max(c=>c.Column),"","",null,"","","",empty?"blank":"outside",empty?"空欄":"領域外・追加欄候補",cells));
        }
        var duplicate=output.Where(x=>x.Status=="candidate").GroupBy(x=>(x.ClassId,x.Number)).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        return new(regions,output.Select(x=>x.Status=="candidate"&&duplicate.Contains((x.ClassId,x.Number))?x with{Status="review",Reason="出席番号重複"}:x).OrderBy(x=>x.Row).ThenBy(x=>x.FirstColumn).ToArray());
    }
}
