
using KomuDesk.Core;
internal static class ScopedAcademicCases
{
    public static int Run()
    {
        int passed=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        var start=new DateTime(2028,6,12);var second=start.AddDays(2);var resume=new DateTime(2028,9,1);
        var d=SchoolData.Empty(start);var rules=AcademicRules.DefaultTitles;
        var labels=new[]{"中学1年","中学2年","中学3年","高校1年","高校2年","高校3年"};
        for(int i=0;i<6;i++)
        {
            SchoolSetup.Register(d,labels[i],"架空科目",new[]{"A"});
            var grade=d.Grades.Single(g=>g.Name==labels[i]);grade.Number=i+1;
            var cls=d.Classes.Single(c=>c.GradeId==grade.Id);var g=d.Groups.Single(g=>g.ClassId==cls.Id);
            for(int day=1;day<=5;day++)d.Timetables[0].Slots.Add(new Slot{Day=day,Period=i+1,GroupId=g.Id});
        }
        d.Schema=4;d.Validate();
        var g1=d.Groups.Single(g=>d.Classes.Single(c=>c.Id==g.ClassId).GradeId==d.Grades.Single(g=>g.Number==1).Id).Id;
        var g2=d.Groups.Single(g=>d.Classes.Single(c=>c.Id==g.ClassId).GradeId==d.Grades.Single(g=>g.Number==2).Id).Id;
        var g3=d.Groups.Single(g=>d.Classes.Single(c=>c.Id==g.ClassId).GradeId==d.Grades.Single(g=>g.Number==3).Id).Id;
        AcademicEvent E(DateTime date,string title,string id="s")=>new("local","local",id,"",SchoolData.Iso(date),title);
        var p=AcademicTitleParser.Parse("中二以上期末考査開始(～16)",rules)!;
        Check(p.Kind=="final-start"&&p.Scope=="中二以上"&&AcademicTitleParser.EndDate(p,E(start,"架空"))=="2028-06-16","scoped parser grade threshold and same-month suffix");
        Check(AcademicTitleParser.ResolveScope(d,p)!.Length==5,"scoped threshold grade resolution");
        var list=AcademicTitleParser.Parse("中一・中二期末考査開始（〜16）",rules)!;
        Check(list.Kind=="final-start"&&AcademicTitleParser.ResolveScope(d,list)!.Length==2,"scoped parser grade list and wave dash");
        Check(AcademicTitleParser.Parse("中二以上期末考査開始延期のお知らせ",rules)==null&&AcademicTitleParser.Parse("期末考査開始について",rules)==null,"scoped parser rejects notices");
        Check(AcademicTitleParser.Parse("二学期期末考査",rules)?.Kind=="final-start","scoped parser clean bare exam");
        Check(AcademicTitleParser.EndDate(AcademicTitleParser.Parse("期末考査開始(～7/2)",rules)!,E(new DateTime(2028,6,29),"架空"))=="2028-07-02","scoped explicit next-month suffix");
        Check(AcademicTitleParser.EndDate(AcademicTitleParser.Parse("期末考査開始(～2)",rules)!,E(start,"架空"))==null,"scoped invalid preceding day not inferred");
        void Add(DateTime date,string title)=>d.Events.Add(new LocalEvent{Date=SchoolData.Iso(date),Title=title});
        Add(start,"中三以上期末考査開始(～16)");Add(second,"中一・中二期末考査開始(～16)");Add(resume,"始業式");
        DayResult Day(SchoolData x,DateTime date)=>LessonEngine.Day(x,date,start.AddDays(-1));
        var early=Day(d,start);
        Check(early.VisibleLessons.Select(l=>l.GroupId).ToHashSet().SetEquals(new[]{g1,g2})&&early.AcademicState=="exam","scoped first group only suppressed");
        Check(Day(d,second).VisibleLessons.Count==0,"scoped all grades stopped when both starts reached");
        Check(Day(d,new DateTime(2028,6,16)).AcademicState=="exam"&&Day(d,new DateTime(2028,6,19)).AcademicState=="closed","scoped suffix inclusive exam end and final closure");
        Check(Day(d,resume).VisibleLessons.Count==6,"scoped whole-school restart");
        Check(LessonEngine.Count(d,start,start,start.AddDays(-1)).Sum(c=>c.Forecast)==2,"scoped lesson count");
        Check(Attendance.Columns(d,g3,start,start,start.AddDays(-1),Array.Empty<AttendanceSession>()).Length==0&&Attendance.Columns(d,g1,start,start,start.AddDays(-1),Array.Empty<AttendanceSession>()).Length==1,"scoped attendance columns match grade");
        var recorded=d.Clone();recorded.AutoProtectedLessons.Add(new(recorded.YearFrom,SchoolData.Iso(second),3,g3));
        Check(Day(recorded,second).VisibleLessons.Single().GroupId==g3,"scoped individual attendance key protects one lesson only");
        Check(!System.Text.Json.JsonSerializer.Serialize(recorded).Contains("AutoProtectedLessons"),"scoped attendance keys never serialized");
        var manual=d.Clone();manual.Days.Add(new DayChange{Date=SchoolData.Iso(second),ForceNormalLessons=true});
        Check(Day(manual,second).VisibleLessons.Count==6,"scoped explicit day override");
        var normal=d.Clone();var profile=new BellProfile{Name="架空考査",ExamOnly=true,Bells=new(){new Bell{Number=1,Start="09:00",End="09:50"}}};normal.BellProfiles.Add(profile);
        AcademicBoundary B(string date,string kind)=>new(date,kind,Array.Empty<AcademicEvent>());
        normal.Schema=5;normal.Academic=new AcademicPlan{Terms=new[]{new AcademicTermPlan(B("2028-04-10","first-start"),new AcademicExamWindow("future",B("2028-07-03","final-start"),B("2028-07-07","final-end"),profile.Id),Array.Empty<AcademicExamWindow>())}};
        normal.Validate();Check(Day(normal,second).VisibleLessons.Count==0,"scoped automatic closure wins approved ordinary timetable");
        var onlyUnknown=SchoolData.Empty(start);SchoolSetup.Register(onlyUnknown,"架空区分","架空科目",new[]{"A"});onlyUnknown.Events.Add(new LocalEvent{Date=SchoolData.Iso(start),Title="中二以上期末考査開始(～16)"});
        Check(AutomaticAcademic.Inspect(onlyUnknown).Single().Resolved==false&&AcademicSchedule.Derive(onlyUnknown)!.Days.Length==0,"scoped unknown grade never closes unrelated classes");
        var mid=d.Clone();mid.Events.Clear();mid.Events.Add(new LocalEvent{Date=SchoolData.Iso(start),Title="中一中間考査開始(～14)"});
        Check(Day(mid,start).VisibleLessons.Count==5&&Day(mid,second).VisibleLessons.Count==5&&Day(mid,second.AddDays(1)).VisibleLessons.Count==6,"scoped midterm bounded inclusive");
        var midMissing=mid.Clone();midMissing.Events[0].Title="中一中間考査開始";
        Check(Day(midMissing,start).VisibleLessons.Count==5&&Day(midMissing,start.AddDays(1)).VisibleLessons.Count==6,"scoped unknown midterm end only start day");
        var cache=d.Clone();cache.Events.Clear();cache.AutoGoogleSelected.Add("chosen");
        cache.AutoGoogleEvents=new[]{new AcademicEvent("google","chosen","1","",SchoolData.Iso(start),"中三以上期末考査開始(～16)"),new AcademicEvent("google","ignored","2","",SchoolData.Iso(start),"中一・中二期末考査開始(～16)")};
        Check(Day(cache,start).VisibleLessons.Count==2,"scoped selected Google source");
        var named=d.Grades.Single(g=>g.Number==3);var numberBefore=named.Number;named.Number=99;
        Check(AcademicTitleParser.GradeOrdinal(named)==3,"scoped recognized grade name takes precedence over management number");named.Number=numberBefore;
        var suffixConflict=d.Clone();suffixConflict.Events.Clear();suffixConflict.Events.Add(new LocalEvent{Date=SchoolData.Iso(start),Title="期末考査開始(～16)"});suffixConflict.Events.Add(new LocalEvent{Date="2028-06-16",Title="始業式"});
        Check(Day(suffixConflict,new DateTime(2028,6,16)).VisibleLessons.Count==0&&Day(suffixConflict,new DateTime(2028,6,19)).VisibleLessons.Count==6,"scoped suffix end inclusive even with same-day resume");
        var confirmedResume=normal.Clone();confirmedResume.Events.RemoveAll(e=>e.Title=="始業式");confirmedResume.Academic!.Terms=new[]{
            new AcademicTermPlan(B("2028-04-10","first-start"),new AcademicExamWindow("pending",B("2028-06-12","final-start"),null,profile.Id),Array.Empty<AcademicExamWindow>()),
            new AcademicTermPlan(B("2028-09-01","term-start"),null,Array.Empty<AcademicExamWindow>())};
        confirmedResume.Validate();
        Check(Day(confirmedResume,resume).VisibleLessons.Count==6,"scoped confirmed next term start resumes absent Google marker");
        return passed;
    }
}
