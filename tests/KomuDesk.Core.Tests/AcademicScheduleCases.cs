using KomuDesk.Core;
internal static class AcademicScheduleCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool b,string title){if(!b)throw new Exception(title);Console.WriteLine("PASS "+title);passed++;}
        void Reject(Action a,string title){try{a();}catch(InvalidDataException){Check(true,title);return;}throw new Exception(title);}
        var date=new DateTime(2026,4,6);
        var d=SchoolData.Empty(date);
        SchoolSetup.Register(d,"架空学年","架空科目",new[]{"A","B"});
        var a=d.Groups[0];var b=d.Groups[1];
        d.Timetables[0].Slots.Add(new Slot{Day=1,Period=1,GroupId=a.Id});
        d.Timetables[0].Slots.Add(new Slot{Day=1,Period=2,GroupId=b.Id});
        var profile=new BellProfile{Name="架空考査",ExamOnly=true,Bells=new(){new Bell{Number=2,Start="09:30",End="10:20"}}};d.BellProfiles.Add(profile);
        AcademicBoundary B(string day,string kind)=>new(day,kind,Array.Empty<AcademicEvent>());
        var plan=new AcademicPlan{Terms=new[]{new AcademicTermPlan(B("2026-04-07","first-start"),new AcademicExamWindow("f",B("2026-07-06","final-start"),B("2026-07-08","final-end"),profile.Id),Array.Empty<AcademicExamWindow>())},Exams=new(){new ExamDecision{ExamId="f",GroupId=a.Id,Status="scheduled",Date="2026-07-06",Period=2,Count=true},new ExamDecision{ExamId="f",GroupId=b.Id,Status="none"}}};
        var now=date.AddHours(12);
        var next=AcademicSchedule.Approve(d,plan,Array.Empty<AttendanceSession>(),now);
        Check(d.Academic==null&&next.Schema==5&&next.Days.Count==0,"academic explicit approval no derived day writes");
        Check(LessonEngine.Count(next,date,date,now).Sum(x=>x.Forecast)==0,"academic pre-start cancelled");
        var exam=new DateTime(2026,7,6);var lessons=LessonEngine.Day(next,exam,now).Lessons;
        Check(lessons.Count(l=>l.Kind=="exam"&&l.GroupId==a.Id&&l.Start=="09:30")==1,"academic explicit exam replaces weekly slots");
        Check(LessonEngine.Count(next,exam,exam,now).Sum(x=>x.Forecast)==1,"academic exam individual count overrides default");
        Check(LessonReports.Lines(next,exam,exam,now).Count(x=>x.Number!=null)==1,"academic report and count agree");
        Check(Attendance.Columns(next,a.Id,exam,exam,now,Array.Empty<AttendanceSession>()).Single().Key.Period==2,"academic attendance uses exam assignment");
        Check(Attendance.Columns(next,b.Id,exam,exam,now,Array.Empty<AttendanceSession>()).Length==0,"academic exam none not attendance");
        Check(AcademicSchedule.MissingDecisions(next).Length==0,"academic exam none explicitly configured");
        var old=next.Clone();old.Academic!.Exams.RemoveAt(1);Check(AcademicSchedule.MissingDecisions(old).Length==1,"academic missing decision distinguish none");
        var bad=next.Clone();bad.Academic!.Exams[1]=new ExamDecision{ExamId="f",GroupId=b.Id,Status="scheduled",Date="2026-07-06",Period=2};Reject(bad.Validate,"academic overlapping assignment rejected");
        var noBell=next.Clone();noBell.Academic!.Exams[0].Period=1;Reject(noBell.Validate,"academic missing exam bell rejected");
        var outside=next.Clone();outside.Academic!.Exams[0].Date="2026-07-09";Reject(outside.Validate,"academic assignment outside exam rejected");
        var manual=next.Clone();manual.Days.Add(new DayChange{Date="2026-04-06",ForceNormalLessons=true});manual.Validate();Check(LessonEngine.Count(manual,date,date,now).Sum(x=>x.Forecast)==2,"academic explicit normal day wins");
        var conflict=next.Clone();conflict.Days.Add(new DayChange{Date="2026-07-06",Closed=true});Reject(conflict.Validate,"academic manual closure conflict rejected");
        var partial=new AttendanceSession(new(d.YearFrom,"2026-04-06",1,a.Id),new[]{new AttendanceEntry(Guid.NewGuid().ToString("N"),1,DateTimeOffset.Now)},null);
        Reject(()=>AcademicSchedule.Approve(d,plan,new[]{partial},now),"academic partial attendance protection");
        var confirmed=next.Clone();LessonEngine.Confirm(confirmed,lessons.Single(x=>x.Kind=="exam"),true,"架空");
        confirmed.CountExams=false;confirmed.Academic!.Exams[0].Count=false;
        Check(LessonEngine.Count(confirmed,exam,exam,now).Sum(x=>x.Confirmed)==1,"academic confirmed count frozen");
        var folder=Path.Combine(Path.GetTempPath(),"academic-"+Guid.NewGuid().ToString("N"));
        try{var store=new LocalStore(Path.Combine(folder,"school.json"));store.Save(next);var loaded=store.Load(date);Check(loaded.Schema==5&&LessonEngine.Count(loaded,exam,exam,now).Sum(x=>x.Forecast)==1,"academic persisted roundtrip");}
        finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
        return passed;
    }
}
