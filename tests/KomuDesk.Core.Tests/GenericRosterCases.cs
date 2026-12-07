using System.Text;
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
        var csv=GenericRoster.ReadDelimited("氏名,出席番号,備考\r\n\"架空,甲\",1,\"行1\r\n行2\"",',');
        Check(csv.Cells.Any(c=>c.Value=="架空,甲")&&csv.Cells.Any(c=>c.Value=="行1\r\n行2"),"generic roster quoted csv multiline");
        Reject(()=>GenericRoster.ReadDelimited("\"unclosed",','),"generic roster malformed csv refused");
        var side=GenericRoster.ReadDelimited("出席番号\t氏名\t\t出席番号\t氏名\n1\t架空甲\t\t2\t架空乙", '\t');
        var sides=GenericRoster.Analyze(d,side,null,d.Grades[0].Id,d.Classes[0].Id);
        Check(sides.Regions.Length==2&&sides.Rows.Count(x=>x.Status=="candidate")==2,"generic roster side by side");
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
        var formula=new RosterSheet("架空",new[]{new RosterCell(1,1,"番号"),new RosterCell(1,2,"氏名"),new RosterCell(2,1,"1"),new RosterCell(2,2,"架空",true)});
        Check(GenericRoster.Analyze(d,formula,null,d.Grades[0].Id,d.Classes[0].Id).Rows.Any(x=>x.Status=="review"),"generic roster formula requires review");
        var hidden=s with{HiddenRows=new[]{2}};Check(GenericRoster.Analyze(d,hidden).Rows.Any(x=>x.Row==2&&x.Status=="review"&&x.Reason.Contains("非表示")),"generic roster hidden row review");
        var other=r.Rows.Where(x=>x.Status=="candidate").Select(x=>x with{Sheet="別シート"});
        Check(GenericRoster.MarkCrossSheetDuplicates(r.Rows.Concat(other)).Count(x=>x.Reason=="シート間の出席番号重複")==4,"generic roster cross-sheet duplicates");
        var extras=new RosterRegion(1,2,2,1,3,new(){{"name",1},{"number",2},{"extra:備考",3}});
        var extraRow=GenericRoster.Analyze(d,csv,new[]{extras},d.Grades[0].Id,d.Classes[0].Id).Rows.Single(x=>x.Status=="candidate");
        Check(extraRow.Extra!["備考"]=="行1\r\n行2","generic explicit extra column preserved");
        var dir=Path.Combine(Path.GetTempPath(),"roster-fictional-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{var path=Path.Combine(dir,"sample.csv");File.WriteAllText(path,"番号,氏名\n1,架空甲",new UTF8Encoding(true));var old=File.ReadAllBytes(path);Check(GenericRoster.ReadFile(path)[0].Cells.Length==4&&File.ReadAllBytes(path).SequenceEqual(old),"generic roster source unchanged");}
        finally{Directory.Delete(dir,true);}
        Check(GenericRoster.Cp932().GetString(GenericRoster.Cp932().GetBytes("架空名列"))=="架空名列","generic CP932 roundtrip");
        return passed;
    }
}
