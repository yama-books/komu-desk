using KomuDesk.Core;
using System.IO.Compression;
internal static class ExamCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool b,string name){if(!b)throw new Exception(name);Console.WriteLine("PASS "+name);passed++;}
        void Reject(Action a,string name){try{a();}catch(InvalidDataException){Check(true,name);return;}throw new Exception(name);}
        var date=new DateTime(2026,4,6);var data=SchoolData.Empty(date);SchoolSetup.Register(data,"架空学年","架空科目",new[]{"A"});
        var g=data.Groups[0];
        var roster=new[]{new RosterStudent(Guid.NewGuid().ToString("N"),data.YearFrom,g.ClassId,1,"架空 花","カクウ","ハナ",""),new RosterStudent(Guid.NewGuid().ToString("N"),data.YearFrom,g.ClassId,3,"架空 葵","カクウ","アオイ",""),new RosterStudent(Guid.NewGuid().ToString("N"),data.YearFrom,g.ClassId,4,"架空 転出","","","",EnrolledTo:SchoolData.Iso(date.AddDays(-1)))};
        var s=ExamAttendance.Create(data,roster,"架空考査",date,2,g.Id);
        Check(s.Seats.Select(x=>x.Number).SequenceEqual(new[]{1,3})&&!s.Confirmed,"exam snapshot only active no inferred gaps");
        Check(ExamAttendance.Search(s,"かくう").Length==2&&ExamAttendance.Search(s,"ｶｸﾊﾅ").Single().Number==1&&ExamAttendance.Search(s,"架空はな").Single().Number==1&&ExamAttendance.Search(s,"３").Single().Number==3,"exam fuzzy kana mixed number");
        Reject(()=>ExamAttendance.Export(s,"1","A"),"exam unconfirmed export refused");
        s=ExamAttendance.MarkAbsent(s,1);Check(ReferenceEquals(s,ExamAttendance.MarkAbsent(s,1)),"exam repeat absent idempotent");
        s=ExamAttendance.AddVacant(s,2);Reject(()=>ExamAttendance.AddVacant(s,1),"exam occupied number not vacant");
        s=ExamAttendance.Set(s,3,ExamStatus.Exempt,"留学");Reject(()=>ExamAttendance.MarkAbsent(s,3),"exam exempt not overwritten");
        s=ExamAttendance.Confirm(s);var output=ExamAttendance.Export(s,"1","A");
        Check(output.Rows.Count==3&&output.Rows.All(r=>Equals(r[4],1))&&Equals(output.Rows[1][3],""),"exam absent exempt vacant output");
        s=ExamAttendance.Set(s,1,ExamStatus.Unknown);Reject(()=>ExamAttendance.Export(s,"1","A"),"exam correction invalidates confirmation");
        s=ExamAttendance.Confirm(s);Check(ExamAttendance.Export(s,"1","A").Rows[0][4]==null,"exam present blank");
        Reject(()=>ExamAttendance.Validate(new[]{s,s with{Id=Guid.NewGuid().ToString("N")}}),"exam duplicate slot refused");
        var next=ExamAttendance.Create(data,roster,"架空別考査",date,3,g.Id);Check(next.Seats.All(x=>x.Status==ExamStatus.Unknown),"exam session isolation");
        var reused=ExamAttendance.ReuseExceptions(next,s);
        Check(reused.Seats.Single(x=>x.Number==2).Status==ExamStatus.Vacant&&reused.Seats.Single(x=>x.Number==3).Status==ExamStatus.Exempt&&reused.Seats.Single(x=>x.Number==1).Status==ExamStatus.Unknown,"exam reuse exceptions only");
        Reject(()=>ExamAttendance.ReuseExceptions(ExamAttendance.Set(next,3,ExamStatus.Absent),s),"exam reuse refuses overwrite");
        var other=s with{Id=Guid.NewGuid().ToString("N"),GroupId="fictional-group-b",ClassName="B"};
        var batch=ExamAttendance.BatchExport(new[]{(s,"1","A"),(other,"1","B")});
        Check(batch.Rows.Count==6&&Equals(batch.Rows[3][1],"B"),"exam batch class export");
        Reject(()=>ExamAttendance.BatchExport(new[]{(s,"1","A"),(other,"1","A")}),"exam batch duplicate class code refused");
        Check(ExamAttendance.ToTsv(batch).Split('\n').Length==7,"exam clipboard TSV");
        Reject(()=>ExamAttendance.ToTsv(ExamAttendance.Export(s,"=1","A")),"exam clipboard formula refused");
        Check(ExamAttendance.CanDiscard(next)&&!ExamAttendance.CanDiscard(s)&&ExamAttendance.Rename(s,"架空修正").Confirmed,"exam safe cancellation and rename");
        var dir=Path.Combine(Path.GetTempPath(),"exam-case-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{var file=Path.Combine(dir,"exam.xlsx");LessonReports.WriteXlsx(file,new[]{ExamAttendance.Export(s,"1","A")});using var zip=ZipFile.OpenRead(file);using var r=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());var xml=r.ReadToEnd();Check(xml.Contains("inlineStr")&&xml.Contains("欠席")&&!xml.Contains("<f>")&&xml.Contains("E3"),"exam xlsx literal cells and gap");}finally{Directory.Delete(dir,true);}
        return passed;
    }
}
