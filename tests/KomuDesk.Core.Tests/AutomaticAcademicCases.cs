using KomuDesk.Core;
internal static class AutomaticAcademicCases
{
    public static int Run()
    {
        int passed=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        var d=SchoolData.Empty(new DateTime(2026,12,8));
        SchoolSetup.Register(d,"架空学年","架空科目",new[]{"A"});
        var group=d.Groups.Single().Id;
        for(int i=1;i<=5;i++)d.Timetables[0].Slots.Add(new Slot{Day=i,Period=1,GroupId=group});
        var now=new DateTime(2026,12,8,12,0,0);var start=new DateTime(2026,12,7);var end=new DateTime(2026,12,11);var resume=new DateTime(2027,1,8);
        DayResult Day(SchoolData x,DateTime t)=>LessonEngine.Day(x,t,now);
        d.Events.Add(new LocalEvent{Date=SchoolData.Iso(start),Title="二学期期末考査第１日"});
        Check(Day(d,start).AcademicState=="exam"&&Day(d,start).VisibleLessons.Count==0,"auto exam inclusive start and hidden ordinary lessons");
        Check(LessonEngine.Count(d,start,end,now).Single().Forecast==0,"auto count ordinary lessons excluded");
        Check(Attendance.Columns(d,group,start,end,now,Array.Empty<AttendanceSession>()).Length==0,"auto attendance no invented sessions");
        Check(!Agenda.Local(d,start,now).Any(x=>x.Source=="lesson"),"auto agenda no ordinary lesson");
        Check(Day(d,end).AcademicState=="exam","auto missing end still stops");
        d.Events.Add(new LocalEvent{Date=SchoolData.Iso(end),Title="期末考査終了"});
        d.Events.Add(new LocalEvent{Date=SchoolData.Iso(resume),Title="第三学期始業式"});
        Check(Day(d,end).AcademicState=="exam"&&Day(d,end.AddDays(3)).AcademicState=="closed","auto inclusive end then closure");
        Check(Day(d,resume).Lessons.Single().State=="remaining","auto resume same day");
        var next=d.Clone();next.AutoAcademicResumeNextDay=true;Check(Day(next,resume).AcademicState=="closed"&&Day(next,resume.AddDays(3)).Lessons.Single().State=="remaining","auto resume next day");
        var manual=d.Clone();manual.Days.Add(new DayChange{Date=SchoolData.Iso(start),ForceNormalLessons=true});Check(Day(manual,start).Lessons.Single().State=="estimated","auto manual normal override");
        var recorded=d.Clone();recorded.AutoProtectedDates.Add(SchoolData.Iso(start));Check(Day(recorded,start).Lessons.Single().State=="estimated","auto attendance date protected");
        var confirmed=d.Clone();confirmed.Actuals.Add(new ActualLesson{Date=SchoolData.Iso(start),Period=1,GroupId=group,Start="08:40",End="09:30",Held=true});
        Check(Day(confirmed,start).VisibleLessons.Single().State=="confirmed","auto confirmed actual visible");
        var off=d.Clone();off.AutoAcademicEnabled=false;Check(Day(off,start).Lessons.Single().State=="estimated","auto opt out");
        var google=SchoolData.Empty(now);SchoolSetup.Register(google,"架空学年","架空科目",new[]{"A"});google.Timetables[0].Slots.Add(new Slot{Day=1,Period=1,GroupId=google.Groups[0].Id});
        google.AutoGoogleEvents=new[]{new AcademicEvent("google","chosen","one","",SchoolData.Iso(start),"期末考査開始")};
        Check(Day(google,start).AcademicState=="","auto unselected Google ignored");google.AutoGoogleSelected.Add("chosen");
        Check(Day(google,start).AcademicState=="exam"&&Day(google.Clone(),start).AcademicState=="exam","auto cached selected Google and clone context");
        Check(!System.Text.Json.JsonSerializer.Serialize(google).Contains("AutoGoogle")&&!System.Text.Json.JsonSerializer.Serialize(recorded).Contains("AutoProtectedDates"),"auto runtime context not serialized");
        google.AutoAcademicContextReady=false;Check(Day(google,start).AcademicState=="","auto unreadable attendance fail closed");
        var falseTitle=d.Clone();falseTitle.Events.Clear();falseTitle.Events.Add(new LocalEvent{Date=SchoolData.Iso(start),Title="期末考査開始のお知らせ"});Check(Day(falseTitle,start).AcademicState=="","auto not substring notice");
        var cancelledActual=confirmed.Clone();cancelledActual.Actuals[0].Held=false;cancelledActual.Actuals[0].Note="自動判定：架空の確定休講";
        Check(Day(cancelledActual,start).VisibleLessons.Single().State=="cancelled","auto never hides confirmed cancelled record");
        var overlap=d.Clone();overlap.Events.RemoveAll(e=>e.Title=="第三学期始業式");overlap.Events.Add(new LocalEvent{Date=SchoolData.Iso(end),Title="始業式"});
        Check(Day(overlap,end).AcademicState=="exam"&&Day(overlap,end.AddDays(3)).Lessons.Single().State=="remaining","auto same-day end and resume preserves inclusive exam end");
        return passed;
    }
}
