using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;

namespace KomuDesk.Core;

// Read-only OpenXML cache reader; deliberately no formula evaluator or external links.
public sealed class LegacyWorkbook : IDisposable
{
    private const long MaxTotal = 100_000_000, MaxXml = 20_000_000;
    private readonly FileStream file;
    private readonly ZipArchive archive;
    private readonly Dictionary<string,string> sheets = new(StringComparer.Ordinal);
    private readonly List<string> shared = new();
    private readonly HashSet<string> hiddenSheets = new(StringComparer.Ordinal);
    private readonly bool date1904;
    private readonly List<string> displayFormats=new();
    private readonly List<bool> shadedStyles=new();
    private static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public LegacyWorkbook(string path)
    {
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            if (file.Length > 50_000_000) throw new InvalidDataException("Excelファイルが大きすぎます。");
            archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen:true);
            if (archive.Entries.Count > 5000 || archive.Entries.Sum(e=>e.Length) > MaxTotal) throw new InvalidDataException("Excel展開量の上限を超えています。");
            if (archive.Entries.Any(e=>e.FullName.StartsWith("/") || e.FullName.Contains('\\') || e.FullName.Split('/').Contains(".."))) throw new InvalidDataException("安全でない内部パスです。");
            var workbook = Read("xl/workbook.xml");
            date1904 = (string?)workbook.Root?.Element(M+"workbookPr")?.Attribute("date1904") is "1" or "true";
            var relations=Read("xl/_rels/workbook.xml.rels").Root!.Elements().ToDictionary(x=>(string)x.Attribute("Id")!,x=>x);
            foreach(var s in workbook.Descendants(M+"sheet"))
            {
                string name=(string)s.Attribute("name")!;
                string id=(string)s.Attribute(R+"id")!;
                if(!relations.TryGetValue(id,out var rel) || (string?)rel.Attribute("TargetMode")=="External" || !((string?)rel.Attribute("Type")??"").EndsWith("/worksheet",StringComparison.Ordinal)) continue;
                string target=(string)rel.Attribute("Target")!;
                string resolved=target.StartsWith("/")?target.TrimStart('/'):"xl/"+target;
                if(!Regex.IsMatch(resolved,@"^xl/worksheets/[A-Za-z0-9_.-]+\.xml$")) throw new InvalidDataException("非対応のワークシート内部パスです。");
                sheets.Add(name,resolved);
                if((string?)s.Attribute("state") is "hidden" or "veryHidden")hiddenSheets.Add(name);
            }
            if(archive.GetEntry("xl/styles.xml")!=null)
            {
                var styles=Read("xl/styles.xml");
                var formats=styles.Descendants(M+"numFmt").ToDictionary(x=>(int)x.Attribute("numFmtId")!,x=>(string?)x.Attribute("formatCode")??"");
                var fills=styles.Root?.Element(M+"fills")?.Elements(M+"fill").Select(Shaded).ToArray()??Array.Empty<bool>();
                foreach(var xf in styles.Root?.Element(M+"cellXfs")?.Elements(M+"xf")??Enumerable.Empty<XElement>())
                {
                    int fill=(int?)xf.Attribute("fillId")??0;shadedStyles.Add(fill>=0&&fill<fills.Length&&fills[fill]);
                    int id=(int?)xf.Attribute("numFmtId")??0;string format=formats.GetValueOrDefault(id,"");
                    displayFormats.Add(format!=""?format:id switch{1=>"0",2=>"0.00",3=>"#,##0",4=>"#,##0.00",9=>"0%",10=>"0.00%",14=>"yyyy/m/d",15=>"d-mmm-yy",16=>"d-mmm",17=>"mmm-yy",18=>"h:mm AM/PM",19=>"h:mm:ss AM/PM",20=>"h:mm",21=>"h:mm:ss",22=>"m/d/yy h:mm",45=>"mm:ss",46=>"[h]:mm:ss",47=>"mmss.0",49=>"@",0=>"",_=>"[unsupported]"});
                }
            }
            if(archive.GetEntry("xl/sharedStrings.xml")!=null) foreach(var s in Read("xl/sharedStrings.xml").Root!.Elements(M+"si")) shared.Add(TextOf(s));
        }
        catch { file.Dispose(); throw; }
    }
    public IReadOnlyCollection<string> SheetNames => sheets.Keys;
    public bool IsHidden(string sheet)=>hiddenSheets.Contains(sheet);
    private XDocument Read(string name)
    {
        var entry=archive.GetEntry(name)??throw new InvalidDataException("Excelの必要な内部データがありません。");
        if(entry.Length>MaxXml) throw new InvalidDataException("ExcelのXMLが大きすぎます。");
        using var stream=entry.Open();
        using var xml=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxXml});
        return XDocument.Load(xml);
    }
    private static string TextOf(XElement x) => string.Concat(x.Elements().Where(e=>e.Name==M+"t"||e.Name==M+"r").Select(e=>e.Name==M+"t"?e.Value:string.Concat(e.Elements(M+"t").Select(t=>t.Value))));
    public sealed record Cell(string Value, bool HasFormula, bool CacheMissing, bool Error,string? Display=null,bool DisplayUnsupported=false)
    {
        public string ValueType {get;init;}="";
        public string NumberFormat {get;init;}="";
    }
    // A colour a person can see. No fill, plain white and the two reserved entries do not count.
    private static bool Shaded(XElement fill)
    {
        var pattern=fill.Element(M+"patternFill");var type=(string?)pattern?.Attribute("patternType")??"none";
        if(type is "none" or "gray125")return fill.Element(M+"gradientFill")!=null;
        if(type!="solid")return true;
        var color=pattern!.Element(M+"fgColor");if(color==null)return false;
        double tint=(double?)color.Attribute("tint")??0;
        if((string?)color.Attribute("rgb") is string rgb)return !rgb.EndsWith("FFFFFF",StringComparison.OrdinalIgnoreCase)||tint!=0;
        if((string?)color.Attribute("theme") is string theme)return theme!="0"||tint!=0;
        return (string?)color.Attribute("indexed") is not (null or "1" or "9" or "65");
    }
    // Only the colour set on the cell itself. Conditional formatting is not evaluated.
    public HashSet<(int Row,int Column)> ShadedCells(string sheet)
    {
        if(!sheets.TryGetValue(sheet,out var target))throw new InvalidDataException("シートが見つかりません。");
        var result=new HashSet<(int,int)>();
        foreach(var c in Read(target).Descendants(M+"c"))
        {
            if((int?)c.Attribute("s") is not int style||style<0||style>=shadedStyles.Count||!shadedStyles[style])continue;
            var match=Regex.Match((string?)c.Attribute("r")??"",@"^([A-Z]{1,3})([0-9]{1,6})$");
            if(match.Success)result.Add((int.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture),GenericRoster.ColumnNumber(match.Groups[1].Value)));
        }
        return result;
    }
    public sealed record Visibility(bool Hidden,int[] HiddenRows,int[] HiddenColumns,string[] Merges);
    public Visibility SheetVisibility(string sheet)
    {
        if(!sheets.TryGetValue(sheet,out var target))throw new InvalidDataException("シートが見つかりません。");
        var xml=Read(target);bool Hidden(XElement e)=>(string?)e.Attribute("hidden") is "1" or "true";
        var rows=xml.Descendants(M+"row").Where(Hidden).Select(e=>(int)e.Attribute("r")!).ToArray();
        var cols=new HashSet<int>();foreach(var col in xml.Descendants(M+"col").Where(Hidden))
        {
            int first=(int)col.Attribute("min")!,last=(int)col.Attribute("max")!;
            if(first<1||last<first||last>16384)throw new InvalidDataException("非表示列の範囲が不正です。");
            for(int n=first;n<=last;n++)cols.Add(n);
        }
        return new(hiddenSheets.Contains(sheet),rows,cols.ToArray(),xml.Descendants(M+"mergeCell").Select(e=>(string?)e.Attribute("ref")??"").ToArray());
    }
    public Dictionary<int,Dictionary<string,Cell>> Rows(string sheet,bool ignoreFormattingOnly=false,Visibility? visible=null)
    {
        if(!sheets.TryGetValue(sheet,out var target)) throw new InvalidDataException("選択したシートが見つかりません。");
        var result=new Dictionary<int,Dictionary<string,Cell>>();
        var hiddenRows=(visible?.HiddenRows??Array.Empty<int>()).ToHashSet();var hiddenColumns=(visible?.HiddenColumns??Array.Empty<int>()).ToHashSet();
        foreach(var row in Read(target).Descendants(M+"row"))
        {
            // Some Excel templates style entire columns or thousands of otherwise empty rows.
            // Ignore only cells with no value, inline string, formula or error marker.
            bool Meaningful(XElement c)=>c.Element(M+"f")!=null||c.Element(M+"v")!=null||c.Element(M+"is")!=null||(string?)c.Attribute("t")=="e";
            if(ignoreFormattingOnly&&!row.Elements(M+"c").Any(Meaningful))continue;
            if(!int.TryParse((string?)row.Attribute("r"),out int number)||number<1||number>100000) throw new InvalidDataException("行番号が上限外です。");
            if(hiddenRows.Contains(number))continue;
            var cells=new Dictionary<string,Cell>(StringComparer.Ordinal);
            foreach(var c in row.Elements(M+"c"))
            {
                if(ignoreFormattingOnly&&!Meaningful(c))continue;
                string address=(string?)c.Attribute("r")??"";
                var match=Regex.Match(address,@"^([A-Z]{1,3})([0-9]{1,6})$");
                if(!match.Success) throw new InvalidDataException("セル位置が不正です。");
                string col=match.Groups[1].Value;
                if(visible!=null&&hiddenColumns.Contains(GenericRoster.ColumnNumber(col)))continue;
                if(int.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture)!=number)throw new InvalidDataException("セル行番号が一致しません。");
                string type=(string?)c.Attribute("t")??"";
                var v=c.Element(M+"v"); bool formula=c.Element(M+"f")!=null;
                string text=v?.Value??"";
                if(type=="s"&&text!="")
                {
                    if(!int.TryParse(text,out int si)||si<0||si>=shared.Count) throw new InvalidDataException("文字列参照が不正です。");
                    text=shared[si];
                }
                if(type=="inlineStr"&&c.Element(M+"is") is XElement inline)text=TextOf(inline);
                string? display=type=="b"?text=="1"?"TRUE":text=="0"?"FALSE":null:null;
                bool unsupported=false;string format="";
                if(text!=""&&(type==""||type=="n"))
                {
                    var styleText=(string?)c.Attribute("s");
                    if(styleText!=null||displayFormats.Count>0)
                    {
                        if(!int.TryParse(styleText??"0",NumberStyles.None,CultureInfo.InvariantCulture,out int style)||style<0||style>=displayFormats.Count)
                        {unsupported=true;format="[invalid-style]";}
                        else
                        {
                            format=displayFormats[style];
                            if(format!=""&&format!="@"&&format!="General"){display=FormatVisible(text,format);unsupported=display==null;}
                        }
                    }
                }
                cells.Add(col,new Cell(text,formula,formula&&(v==null||v.Value==""&&type!="str"),type=="e",display,unsupported){ValueType=type,NumberFormat=format});
            }
            if(cells.Count>0)result.Add(number,cells);
        }
        return result;
    }
    // Conservative display formatter. No formula evaluation, arbitrary custom-format interpretation or Excel automation.
    private string? FormatVisible(string text,string format)
    {
        if(format.Length is <1 or >80||!decimal.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var n))return null;
        var culture=CultureInfo.InvariantCulture;
        if(Regex.IsMatch(format,@"\A(?:0+|#,##0)(?:\.0+)?%?\z"))return n.ToString(format,culture);
        // Simple literal Japanese unit suffix only; reject sections, conditions and arbitrary codes.
        var unit=Regex.Match(format,@"\A(?<number>0+|#,##0)(?<decimal>\.0+)?(?<space> ?)""(?<unit>[年月日時間分秒件人個冊回枚本]+)""\z");
        if(unit.Success)return n.ToString(unit.Groups["number"].Value+unit.Groups["decimal"].Value,culture)+unit.Groups["space"].Value+unit.Groups["unit"].Value;
        if(format is "yyyy/m/d" or "yyyy/mm/dd" or "m/d/yy" or "yyyy-mm-dd" or "h:mm" or "hh:mm" or "h:mm:ss" or "hh:mm:ss" or "m/d/yy h:mm" or "h:mm AM/PM" or "h:mm:ss AM/PM" or "d-mmm-yy" or "d-mmm" or "mmm-yy")
        {
            try
            {
                double serial=(double)n;if(serial<0||serial>100000)return null;
                bool timeOnly=format.StartsWith("h",StringComparison.Ordinal);
                var dt=timeOnly?DateTime.MinValue.AddDays(serial%1):date1904?new DateTime(1904,1,1).AddDays(serial):serial>=61?DateTime.FromOADate(serial):throw new ArgumentException();
                string dotnet=format switch{"yyyy/m/d"=>"yyyy/M/d","yyyy/mm/dd"=>"yyyy/MM/dd","m/d/yy"=>"M/d/yy","yyyy-mm-dd"=>"yyyy-MM-dd","m/d/yy h:mm"=>"M/d/yy H:mm","h:mm"=>"H:mm","hh:mm"=>"HH:mm","h:mm:ss"=>"H:mm:ss","hh:mm:ss"=>"HH:mm:ss","h:mm AM/PM"=>"h:mm tt","h:mm:ss AM/PM"=>"h:mm:ss tt","d-mmm-yy"=>"d-MMM-yy","d-mmm"=>"d-MMM","mmm-yy"=>"MMM-yy",_=>format};
                return dt.ToString(dotnet,culture);
            }
            catch(ArgumentException){return null;}
        }
        return null;
    }
    // Dedicated templates keep typed structural codes/dates, but labels must use visible values.
    public static string VisibleLabel(Cell cell)
    {
        if(cell.Error||cell.CacheMissing||cell.DisplayUnsupported)throw new InvalidDataException("表示値を確定できないセルがあります。Excelで表示内容を確認して保存してください。");
        return (cell.Display??cell.Value).Trim();
    }
    // Fixed records cannot infer whether a merged value is one lesson/event or several.
    // Reject only merges intersecting selected data columns and rows; unrelated layout stays usable.
    public static void GuardUnmerged(Visibility visibility,int first,int last,IEnumerable<int> selectedColumns)
    {
        var cols=selectedColumns.ToHashSet();
        foreach(var reference in visibility.Merges)
        {
            var match=Regex.Match(reference,@"\A([A-Z]{1,3})([1-9][0-9]{0,6}):([A-Z]{1,3})([1-9][0-9]{0,6})\z");
            if(!match.Success)throw new InvalidDataException("結合セルの範囲情報が不正です。Excelで確認してください。");
            int c1=GenericRoster.ColumnNumber(match.Groups[1].Value),c2=GenericRoster.ColumnNumber(match.Groups[3].Value);
            int r1=int.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture),r2=int.Parse(match.Groups[4].Value,CultureInfo.InvariantCulture);
            if(c1<1||c2<c1||c2>16384||r2<r1||r2>1048576||(c1==c2&&r1==r2))
                throw new InvalidDataException("結合セルの範囲情報が不正です。Excelで確認してください。");
            if(r1<=last&&r2>=first&&cols.Any(c=>c>=c1&&c<=c2))
                throw new InvalidDataException("取り込み範囲に結合セル（"+reference+"）があります。結合を解除し、各行・時限の値を確認してから取り込んでください。");
        }
    }
    public Dictionary<int,Dictionary<string,Cell>> RequiredTemplateRows(string sheet,int first,int last,string columns,bool allowHiddenRows=false)
    {
        var visibility=SheetVisibility(sheet);
        if(visibility.Hidden||visibility.HiddenColumns.Any(n=>n>=1&&n<=26&&columns.Contains((char)('A'+n-1))))throw new InvalidDataException("必要なシートまたは列が非表示です。Excelで表示してから取り込んでください。");
        GuardUnmerged(visibility,first,last,columns.Select(c=>c-'A'+1));
        var rows=Rows(sheet,true);
        if(!allowHiddenRows&&visibility.HiddenRows.Any(n=>n>=first&&n<=last&&rows.TryGetValue(n,out var row)&&row.Keys.Any(k=>k.Length==1&&columns.Contains(k[0]))))throw new InvalidDataException("固定形式の必要な行が非表示です。Excelで表示してから取り込んでください。");
        if(allowHiddenRows)foreach(int n in visibility.HiddenRows)rows.Remove(n);
        return rows;
    }
    private static string StructuralText(string text)=>text.Normalize(System.Text.NormalizationForm.FormKC).Trim();
    private static readonly string[] TextDates={"yyyy-MM-dd","yyyy/M/d","yyyy/MM/dd","yyyy年M月d日"};
    private static bool TimeFormat(string format)=>format.ToLowerInvariant() is "h:mm" or "hh:mm" or "h:mm:ss" or "hh:mm:ss" or "h:mm am/pm" or "h:mm:ss am/pm";
    private static bool DurationFormat(string format)=>Regex.IsMatch(format,@"\[(?:h+|m+|s+)\]",RegexOptions.IgnoreCase)||format.ToLowerInvariant() is "mm:ss" or "mmss.0";
    public DateTime Date(Cell cell)
    {
        if(cell.Error||cell.CacheMissing)throw new InvalidDataException("日付の計算値なし・セルエラー");
        string text=StructuralText(cell.Value);
        if(cell.ValueType is "" or "n")
        {
            if(cell.NumberFormat=="[invalid-style]"||TimeFormat(cell.NumberFormat)||DurationFormat(cell.NumberFormat)||cell.NumberFormat.Contains('%'))
                throw new InvalidDataException("日付セルの表示形式が不適切です。");
            return Date(text);
        }
        if(cell.ValueType is "s" or "inlineStr" or "str" or "d")
        {
            if(DateTime.TryParseExact(text,TextDates,CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))return date.Date;
            if(cell.ValueType=="d"&&DateTime.TryParseExact(text,"yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)&&date.TimeOfDay==TimeSpan.Zero)return date.Date;
        }
        throw new InvalidDataException("日付形式を読み取れません。年を含む日付を確認してください。");
    }
    public static string EventTime(Cell cell)
    {
        if(cell.Error||cell.CacheMissing)throw new InvalidDataException("時刻の計算値なし・セルエラー");
        string text=StructuralText(cell.Value);
        if(text=="")return "";
        if(cell.ValueType is "" or "n")
        {
            // Only clock time or general numeric fractions, not durations or date/time serials.
            if(cell.NumberFormat!=""&&cell.NumberFormat!="General"&&!TimeFormat(cell.NumberFormat))
                throw new InvalidDataException("時刻セルの表示形式が不適切です。");
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||value<0||value>=1)
                throw new InvalidDataException("時刻が不正です。");
            double minutes=value*1440;int minute=(int)Math.Round(minutes);
            if(minute>=1440||Math.Abs(minutes-minute)>0.000001)throw new InvalidDataException("分未満の時刻は登録できません。");
            return FormattableString.Invariant($"{minute/60:00}:{minute%60:00}");
        }
        if(cell.ValueType is "s" or "inlineStr" or "str")
        {
            // Exact seconds-zero text is representable. Never round nonzero seconds.
            if(Regex.IsMatch(text,@"\A[0-9]{1,2}:[0-9]{2}:00\z"))text=text[..^3];
            return Agenda.NormalizeTime(text)??throw new InvalidDataException("時刻が不正です。時:分を確認してください。");
        }
        throw new InvalidDataException("時刻形式を読み取れません。");
    }
    public DateTime Date(string text)
    {
        if(double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double serial))
        {
            if(!double.IsFinite(serial)||serial<0||serial>100000||Math.Abs(serial-Math.Round(serial))>0.0000001)throw new InvalidDataException("日付セルに時刻や不正な値があります。");
            if(date1904)return new DateTime(1904,1,1).AddDays(serial);
            if(serial<61)throw new InvalidDataException("1900年初頭の日付は対象外です。");
            return DateTime.FromOADate(serial).Date;
        }
        if(DateTime.TryParseExact(StructuralText(text),TextDates,CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))return date.Date;
        throw new InvalidDataException("日付形式を読み取れません。");
    }
    public void Dispose(){archive.Dispose();file.Dispose();}
}
