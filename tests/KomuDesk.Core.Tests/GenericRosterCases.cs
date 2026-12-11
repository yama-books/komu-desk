using System.Text;
using System.IO.Compression;
using KomuDesk.Core;
internal static class GenericRosterCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        void Reject(Action a,string label){try{a();}catch(InvalidDataException){Check(true,label);return;}throw new Exception(label);}
        var d=SchoolData.Empty(new DateTime(2026,4,1));SchoolSetup.Register(d,"架空学年","架空科目",new[]{"A","B"});d.Grades[0].Number=1;d.Classes[0].Number=1;d.Classes[1].Number=2;d.Schema=4;d.Validate();
        var s=GenericRoster.ReadDelimited("学年番号\t組番号\t出席番号\t\t氏名\t学籍番号\n０１\t1\t01\t\t架空甲\t00012\n1\t2\t2\t\t架空乙\t00013\n欄外", '\t');
        var r=GenericRoster.Analyze(d,s);
        Check(r.Regions.Length==1&&r.Rows.Count(x=>x.Status=="candidate")==2,"generic roster reordered columns and gaps");
        Check(r.Rows.Single(x=>x.Name=="架空甲").StudentCode=="00012","generic roster text leading zero retained");
        Check(r.Rows.SelectMany(x=>x.Raw).Count()==s.Cells.Length,"generic roster cell accounting");
        Check(r.Rows.Any(x=>x.Status=="review"&&x.Raw.Any(c=>c.Value=="欄外")),"generic roster extra incomplete row retained");
        var idSheet=GenericRoster.ReadDelimited("ＩＤ\t学年番号\t組番号\t出席番号\t氏名\r\n00042\t1\t2\t3\t架空ID甲", '\t');
        var idResult=GenericRoster.Analyze(d,idSheet);
        Check(idResult.Regions.Single().Roles["student-code"]==1&&idResult.Rows.Single(x=>x.Status=="candidate").StudentCode=="00042"&&idResult.Rows.Single(x=>x.Status=="candidate").Number==3,"generic roster first ID column separate from seat number");
        var unlabelledId=GenericRoster.ReadDelimited("\t出席番号\t氏名\n00042\t3\t架空ID甲",'\t');
        var idProposal=GenericRoster.Propose(unlabelledId);
        Check(idProposal.Single().Roles["student-code"]==1&&GenericRoster.Analyze(d,unlabelledId,idProposal,d.Grades[0].Id,d.Classes[0].Id).Rows.Single(x=>x.Status=="candidate").StudentCode=="00042","unlabelled first column ID proposal requires confirmation");
        Check(!GenericRoster.Detect(unlabelledId).Single().Roles.ContainsKey("student-code"),"ID proposal does not change legacy automatic analysis");
        var labelledOther=GenericRoster.ReadDelimited("備考\t出席番号\t氏名\n架空備考\t3\t架空ID甲",'\t');
        Check(!GenericRoster.Propose(labelledOther).Single().Roles.ContainsKey("student-code"),"do not infer unrelated labelled column as ID");
        var commonFormat=GenericRoster.ReadDelimited("\t組\t番\t3氏名\t姓(ｶﾅ)\t名(ｶﾅ)\r\n00042\t2\t3\t架空甲\tカクウ\tコウ",'\t');
        var commonProposal=GenericRoster.Propose(commonFormat);
        Check(commonProposal.Single().Roles["class-number"]==2&&commonProposal.Single().Roles["student-code"]==1&&commonProposal.Single().Roles["surname-kana"]==5&&commonProposal.Single().Roles["given-kana"]==6,"generic school roster header and numeric class proposal");
        var commonRow=GenericRoster.Analyze(d,commonFormat,commonProposal,d.Grades[0].Id).Rows.Single(x=>x.Status=="candidate");
        Check(commonRow.StudentCode=="00042"&&commonRow.ClassId==d.Classes[1].Id&&commonRow.Reading=="カクウコウ","generic school roster ID affiliation and split reading");
        Check(GenericRoster.Analyze(d,commonFormat,commonProposal).Rows.Any(x=>x.Status=="review"),"source ID never implies grade");
        var csv=GenericRoster.ReadDelimited("氏名,出席番号,備考\r\n\"架空,甲\",1,\"行1\r\n行2\"",',');
        Check(csv.Cells.Any(c=>c.Value=="架空,甲")&&csv.Cells.Any(c=>c.Value=="行1\r\n行2"),"generic roster quoted csv multiline");
        Reject(()=>GenericRoster.ReadDelimited("\"unclosed",','),"generic roster malformed csv refused");
        var side=GenericRoster.ReadDelimited("出席番号\t氏名\t\t出席番号\t氏名\n1\t架空甲\t\t2\t架空乙", '\t');
        var sides=GenericRoster.Analyze(d,side,null,d.Grades[0].Id,d.Classes[0].Id);
        Check(sides.Regions.Length==2&&sides.Rows.Count(x=>x.Status=="candidate")==2,"generic roster side by side");
        var distinct=sides.Regions.Select((x,i)=>x with{GradeId=d.Grades[0].Id,ClassId=d.Classes[i].Id}).ToArray();
        Check(GenericRoster.Analyze(d,side,distinct).Rows.Where(x=>x.Status=="candidate").Select(x=>x.ClassId).Distinct().Count()==2,"generic roster per-region classes");
        var transposed=GenericRoster.Transpose(GenericRoster.ReadDelimited("番号\t1\t2\n氏名\t架空甲\t架空乙", '\t'));
        Check(GenericRoster.Analyze(d,transposed,null,d.Grades[0].Id,d.Classes[0].Id).Rows.Count(x=>x.Status=="candidate")==2&&transposed.Cells.Any(c=>c.OriginalRow==2&&c.OriginalColumn==3&&c.Row==3&&c.Column==2),"generic roster explicit transpose preserves source coordinates");
        Check(!GenericRoster.Transpose(transposed).Transposed&&GenericRoster.Transpose(transposed).Cells.All(c=>!c.OriginalRow.HasValue),"generic roster transpose reversible");
        var split=GenericRoster.ReadDelimited("学年番号\t組番号\t組名\t出席番号\t姓\t名\n1\t2\tA\t1\t架空\t甲", '\t');
        Check(GenericRoster.Analyze(d,split).Rows.Any(x=>x.Status=="review"&&x.Reason.Contains("不一致")),"generic roster conflicting number and label refused");
        var missing=GenericRoster.ReadDelimited("番号\t氏名\n1\t架空甲\n1\t架空乙", '\t');
        var dup=GenericRoster.Analyze(d,missing,null,d.Grades[0].Id,d.Classes[0].Id);
        Check(dup.Rows.Count(x=>x.Reason=="出席番号重複")==2,"generic roster duplicate seat marked");
        Check(GenericRoster.Analyze(d,missing).Rows.Count(x=>x.Status=="review")==2,"generic roster missing affiliation not inferred");
        var noHeader=GenericRoster.ReadDelimited("1\t架空甲", '\t');
        Check(GenericRoster.Analyze(d,noHeader).Rows.Single().Status=="outside","generic roster no header retained");
        var manual=new RosterRegion(0,1,1,1,2,new(){{"number",1},{"name",2}});
        Check(GenericRoster.Analyze(d,noHeader,new[]{manual},d.Grades[0].Id,d.Classes[0].Id).Rows.Single().Status=="candidate","generic roster manual mapping");
        Check(GenericRoster.HeaderRoles(s,1,3,5).Count==2&&GenericRoster.HeaderRoles(s,1,3,5)["name"]==5,"selected range header mapping");
        var formula=new RosterSheet("架空",new[]{new RosterCell(1,1,"番号"),new RosterCell(1,2,"氏名"),new RosterCell(2,1,"1"),new RosterCell(2,2,"架空",true)});
        Check(GenericRoster.Analyze(d,formula,null,d.Grades[0].Id,d.Classes[0].Id).Rows.Any(x=>x.Status=="candidate"),"generic roster cached formula uses displayed result");
        var invalid=formula with{Cells=formula.Cells.Select(c=>c.Row==2&&c.Column==2?c with{Invalid=true}:c).ToArray()};
        Check(GenericRoster.Analyze(d,invalid,null,d.Grades[0].Id,d.Classes[0].Id).Rows.Any(x=>x.Status=="review"),"generic roster missing selected display value requires review");
        var hidden=s with{HiddenRows=new[]{2}};Check(GenericRoster.Analyze(d,hidden).Rows.Any(x=>x.Row==2&&x.Status=="review"&&x.Reason.Contains("非表示")),"generic roster hidden row review");
        var other=r.Rows.Where(x=>x.Status=="candidate").Select(x=>x with{Sheet="別シート"});
        Check(GenericRoster.MarkCrossSheetDuplicates(r.Rows.Concat(other)).Count(x=>x.Reason=="シート間の出席番号重複")==4,"generic roster cross-sheet duplicates");
        var extras=new RosterRegion(1,2,2,1,3,new(){{"name",1},{"number",2},{"extra:備考",3}});
        var extraRow=GenericRoster.Analyze(d,csv,new[]{extras},d.Grades[0].Id,d.Classes[0].Id).Rows.Single(x=>x.Status=="candidate");
        Check(extraRow.Extra!["備考"]=="行1\r\n行2","generic explicit extra column preserved");
        var dir=Path.Combine(Path.GetTempPath(),"roster-fictional-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            var path=Path.Combine(dir,"sample.csv");File.WriteAllText(path,"番号,氏名\n1,架空甲",new UTF8Encoding(true));var old=File.ReadAllBytes(path);Check(GenericRoster.ReadFile(path)[0].Cells.Length==4&&File.ReadAllBytes(path).SequenceEqual(old),"generic roster source unchanged");
            var cp=Path.Combine(dir,"cp932.csv");File.WriteAllText(cp,"番号,氏名\n1,架空甲",GenericRoster.Cp932());Check(GenericRoster.ReadFile(cp,GenericRoster.Cp932())[0].Cells.Any(c=>c.Value=="架空甲"),"generic CP932 actual file");
            var xlsx=Path.Combine(dir,"fixture.xlsx");BuildWorkbook(xlsx,false);
            var bytes=File.ReadAllBytes(xlsx);var book=GenericRoster.ReadFile(xlsx).Single();
            Check(book.Cells.All(c=>c.Row<1000000),"generic formatting-only millionth row ignored");
            Check(GenericRoster.ReadFile(xlsx,visibleOnly:true).Length==0,"generic visible-only excludes hidden workbook sheet");
            Check(book.Hidden&&book.HiddenRows!.Contains(3)&&book.HiddenColumns!.Contains(4)&&book.Merges!.Contains("A4:B4"),"generic xlsx visibility and merges");
            var id=book.Cells.Single(c=>c.Row==2&&c.Column==3);Check(id.Value=="00012"&&id.RawValue=="12","generic xlsx simple zero format raw/display");
            Check(book.Cells.Any(c=>c.Row==3&&c.Column==2&&c.Formula&&c.Invalid),"generic xlsx missing cache flagged");
            Check(File.ReadAllBytes(xlsx).SequenceEqual(bytes),"generic xlsx source unchanged");
            BuildWorkbook(xlsx,false,true);
            var visible=GenericRoster.ReadFile(xlsx,visibleOnly:true).Single();
            Check(visible.Cells.All(c=>c.Row!=3&&c.Column!=4&&c.RawValue==null),"visible-only excludes hidden rows columns and raw values");
            Check(visible.Cells.Any(c=>c.Value=="架空甲"&&c.Formula&&!c.Invalid)&&visible.Cells.Any(c=>c.Value=="00012")&&visible.Cells.Any(c=>c.Value=="1.50"),"visible cached formula and numeric format");
            Check(visible.Cells.Any(c=>c.Column==6&&c.Invalid&&c.Value=="（表示形式未対応）"),"unsupported format does not silently expose raw number");
             Check(visible.Cells.Any(c=>c.Column==7&&!c.Invalid&&c.Value=="7 件"),"simple quoted Japanese unit display");
            var selected=new RosterRegion(1,2,2,1,3,new(){{"number",1},{"name",2},{"student-code",3}});
            Check(GenericRoster.Analyze(d,visible,new[]{selected},d.Grades[0].Id,d.Classes[0].Id).Rows.Any(c=>c.Status=="candidate"&&c.Name=="架空甲"&&c.StudentCode=="00012"),"visible formula row accepted");
            BuildWorkbook(xlsx,true);Reject(()=>GenericRoster.ReadFile(xlsx),"generic xlsx inconsistent coordinates refused");
            Check(GenericRoster.ReadFile(xlsx,isolateSheets:true).Single().ReadError!=null,"generic malformed sheet isolated");
            var macro=Path.Combine(dir,"fixture.xlsm");BuildWorkbook(macro,false);Check(GenericRoster.ReadFile(macro).Single().Cells.Any(c=>c.Value=="架空甲"),"generic xlsm cached worksheet read");
        }
        finally{Directory.Delete(dir,true);}
        Check(GenericRoster.Cp932().GetString(GenericRoster.Cp932().GetBytes("架空名列"))=="架空名列","generic CP932 roundtrip");
        return passed;
    }
    private static void BuildWorkbook(string path,bool broken,bool visible=false)
    {
        const string ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main",rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var file=File.Create(path);using var zip=new ZipArchive(file,ZipArchiveMode.Create);
        void Put(string name,string xml){using var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false));writer.Write(xml);}
        Put("xl/workbook.xml",$"<workbook xmlns='{ns}' xmlns:r='{rel}'><sheets><sheet name='架空' sheetId='1' {(visible?"":"state='hidden'")} r:id='rId1'/></sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels",$"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='{rel}/worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
        Put("xl/styles.xml",$"<styleSheet xmlns='{ns}'><numFmts count='3'><numFmt numFmtId='164' formatCode='00000'/><numFmt numFmtId='165' formatCode='0 &amp;quot;件&amp;quot;'/><numFmt numFmtId='166' formatCode='0 &quot;件&quot;'/></numFmts><cellXfs count='5'><xf numFmtId='0'/><xf numFmtId='164'/><xf numFmtId='2'/><xf numFmtId='165'/><xf numFmtId='166'/></cellXfs></styleSheet>");
        string Cell(string id,string text)=>$"<c r='{id}' t='inlineStr'><is><t>{text}</t></is></c>";
        string row2=broken?"A7":"A2";
        Put("xl/worksheets/sheet1.xml",$"<worksheet xmlns='{ns}'><cols><col min='4' max='4' hidden='1'/></cols><sheetData><row r='1'>{Cell("A1","番号")}{Cell("B1","氏名")}{Cell("C1","学籍番号")}</row><row r='2'><c r='{row2}'><v>1</v></c><c r='B2' t='str'><f>CONCAT(&quot;架空&quot;,&quot;甲&quot;)</f><v>架空甲</v></c><c r='C2' s='1'><v>12</v></c>{Cell("D2","HIDDEN_CANARY")}<c r='E2' s='2'><v>1.5</v></c><c r='F2' s='3'><v>98</v></c><c r='G2' s='4'><v>7</v></c></row><row r='3' hidden='1'><c r='A3'><v>2</v></c><c r='B3'><f>NA()</f></c></row><row r='4'>{Cell("A4","架空注記")}</row><row r='1000000'><c r='A1000000' s='1'/></row></sheetData><mergeCells count='1'><mergeCell ref='A4:B4'/></mergeCells></worksheet>");
    }
}
