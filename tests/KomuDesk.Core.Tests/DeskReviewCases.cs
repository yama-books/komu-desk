using KomuDesk.Core;

// Fictional data only.
internal static class DeskReviewCases
{
    private static int passed;
    private static void Equal<T>(T actual,T expected,string label)
    {
        if(!EqualityComparer<T>.Default.Equals(actual,expected))throw new Exception($"{label}: expected {expected}, got {actual}");
        Console.WriteLine("PASS "+label);passed++;
    }
    private static void Refuse<T>(Action action,string label) where T:Exception
    {
        try{action();}catch(T){Console.WriteLine("PASS "+label);passed++;return;}
        throw new Exception("Expected refusal: "+label);
    }
    private static SchoolData School(DateTime monday)
    {
        var d=SchoolData.Empty(monday);SchedulePresets.Apply(d);
        var grade=new Grade{Name="架空1年"};var a=new SchoolClass{Name="A組",GradeId=grade.Id};var b=new SchoolClass{Name="B組",GradeId=grade.Id};var subject=new Subject{Name="架空科目"};
        d.Grades.Add(grade);d.Classes.AddRange(new[]{a,b});d.Subjects.Add(subject);
        d.Groups.AddRange(new[]{new TeachingGroup{ClassId=a.Id,SubjectId=subject.Id},new TeachingGroup{ClassId=b.Id,SubjectId=subject.Id}});
        for(int day=1;day<=5;day++){d.Timetables[0].Slots.Add(new Slot{Day=day,Period=1,GroupId=d.Groups[0].Id});d.Timetables[0].Slots.Add(new Slot{Day=day,Period=3,GroupId=d.Groups[1].Id});}
        d.Validate();return d;
    }
    public static int Run()
    {
        passed=0;Focus();Records();Recovery();Placement();return passed;
    }
    private static void Focus()
    {
        var friday=new DateTime(2026,5,15);var d=School(friday);
        DateTime Bell(int n,bool end)=>friday.Add(SchoolData.ParseTime(SchoolSetup.BellsFor(d,null,friday).Single(b=>b.Number==n) is var x&&end?x.End:x.Start));
        var before=DayFocus.At(d,Bell(1,false).AddMinutes(-20));Equal(before.Phase,DayPhase.Before,"moment before school");Equal(before.Next!.Period,1,"moment first lesson");
        var inside=DayFocus.At(d,Bell(1,false));Equal(inside.Phase,DayPhase.InLesson,"moment starts at the bell");Equal(inside.Current!.Period,1,"moment current lesson");Equal(inside.Next!.Period,3,"moment following lesson today");
        Equal(DayFocus.At(d,Bell(1,true)).Phase!=DayPhase.InLesson,true,"moment ends at the bell");
        Equal(DayFocus.At(d,Bell(2,false).AddMinutes(1)).Phase,DayPhase.Free,"moment free period");
        var after=DayFocus.At(d,Bell(3,true));Equal(after.Phase,DayPhase.After,"moment after last lesson");Equal(after.Unconfirmed,2,"moment unrecorded lessons");Equal(after.Following!.Date,friday.AddDays(3),"moment skips the weekend");Equal(after.Focus!.Period,1,"moment next school day lesson");
        Equal(DayFocus.At(d,friday.AddDays(1).AddHours(10)).Phase,DayPhase.NoLessons,"moment day without lessons");
        var held=d.Clone();var now=Bell(1,false).AddMinutes(10);LessonEngine.Confirm(held,LessonEngine.Day(held,friday,now).Lessons[0],true,"");
        Equal(DayFocus.At(held,now).Phase,DayPhase.InLesson,"recorded lesson remains current until the bell");
        var off=d.Clone();off.Days.Add(new DayChange{Date=SchoolData.Iso(friday.AddDays(3)),Closed=true});Equal(DayFocus.At(off,Bell(3,true)).Following!.Date,friday.AddDays(4),"moment skips a closed day");
        var none=d.Clone();none.Timetables[0].Slots.Clear();Equal(DayFocus.At(none,now).Focus,null,"moment without a timetable");
        Todo T(string title,int? days,bool done=false)=>new(){Title=title,Due=days is int n?SchoolData.Iso(friday.AddDays(n)):"",Done=done};
        var tasks=DayFocus.Tasks(new[]{T("後",20),T("なし",null),T("超過",-2),T("今日",0),T("明日",1),T("三日",3),T("済",0,true)},friday);
        Equal(string.Join(",",tasks.Urgent.Select(t=>t.Title)),"超過,今日,明日,三日","tasks near deadline first");Equal(string.Join(",",tasks.Later.Select(t=>t.Title)),"後,なし","tasks later are counted, not lost");
        Equal(DayFocus.Tasks(new[]{T("一",null),T("二",40)},friday).Later.Count,0,"few tasks are never folded");
        Equal(DayFocus.DueLabel(SchoolData.Iso(friday),friday),"今日まで","due today");Equal(DayFocus.DueLabel(SchoolData.Iso(friday.AddDays(-2)),friday).StartsWith("期限超過"),true,"due overdue");
    }
    private static void Records()
    {
        var monday=new DateTime(2026,5,11);var d=School(monday);d.Changes.Add(new LessonChange{Date=SchoolData.Iso(monday),Period=3,Action="cancel"});d.Validate();
        var now=monday.AddDays(2).AddHours(12.5);var pending=LessonRecords.Pending(d,monday,monday.AddDays(4),now);
        Equal(pending.Length,5,"pending excludes cancelled and future lessons");
        Equal(LessonRecords.ConfirmHeld(d,pending),5,"bulk confirm count");d.Validate();Equal(LessonRecords.Pending(d,monday,monday.AddDays(4),now).Length,0,"bulk confirm leaves nothing pending");
        var before=System.Text.Json.JsonSerializer.Serialize(d.Actuals);Refuse<InvalidOperationException>(()=>LessonRecords.ConfirmHeld(d,pending),"bulk confirm refuses existing records");Equal(System.Text.Json.JsonSerializer.Serialize(d.Actuals),before,"existing records unchanged");
        var future=LessonEngine.Day(d,monday.AddDays(3),now).Lessons[0];Refuse<InvalidOperationException>(()=>LessonRecords.ConfirmHeld(d,new[]{future}),"bulk confirm refuses future lessons");
        Equal(LessonRecords.CanRecord(future,now),false,"future lesson cannot be recorded");
        var start=monday.AddDays(3).Add(SchoolData.ParseTime(future.Start));Equal(LessonRecords.CanRecord(LessonEngine.Day(d,start,start).Lessons[0],start),true,"lesson can be recorded once it starts");
        var iso=SchoolData.Iso(monday);LessonRecords.Correct(d,iso,1,false,"架空メモ");Equal(LessonEngine.Day(d,monday,now).Lessons[0].State,"cancelled","correction changes held state");Equal(d.Actuals.Single(a=>a.Date==iso&&a.Period==1).Note,"架空メモ","correction keeps note");
        var returned=LessonRecords.Withdraw(d,iso,1,now);Equal(returned!.State,"estimated","withdrawn record returns to unrecorded");
        Refuse<InvalidOperationException>(()=>LessonRecords.Withdraw(d,iso,1,now),"withdraw requires a record");
        d.Timetables[0].Slots.RemoveAll(s=>s.Day==2&&s.Period==1);Equal(LessonRecords.Withdraw(d,SchoolData.Iso(monday.AddDays(1)),1,now),null,"withdraw reports a lesson no longer scheduled");
    }
    private static void Recovery()
    {
        var dir=Path.Combine(Path.GetTempPath(),"komu-recovery-"+Guid.NewGuid().ToString("N"));var path=Path.Combine(dir,"data.json");
        try
        {
            var monday=new DateTime(2026,5,11);var store=new LocalStore(path);var d=School(monday);store.Save(d);
            Equal(Directory.Exists(StoreRecovery.HistoryDirectory(path)),false,"first save has nothing to snapshot");
            d.Tasks.Add(new Todo{Title="架空一"});store.Save(d);d.Tasks.Add(new Todo{Title="架空二"});store.Save(d);
            var daily=Directory.GetFiles(StoreRecovery.HistoryDirectory(path));Equal(daily.Length,1,"one snapshot per day");Equal(new LocalStore(daily[0]).Load(monday).Tasks.Count,0,"snapshot is the state before the first change");
            for(int i=1;i<=9;i++)StoreRecovery.SnapshotDaily(path,DateTime.Now.AddDays(i));File.WriteAllText(Path.Combine(StoreRecovery.HistoryDirectory(path),"data-note.json"),"keep");
            StoreRecovery.SnapshotDaily(path,DateTime.Now.AddDays(10));Equal(Directory.GetFiles(StoreRecovery.HistoryDirectory(path),"data-2*.json").Length,StoreRecovery.KeepDays,"old snapshots are pruned");Equal(File.Exists(Path.Combine(StoreRecovery.HistoryDirectory(path),"data-note.json")),true,"unknown files are not pruned");
            var kept=StoreRecovery.PreserveBeforeRestore(path,DateTime.Now)!;store.Save(School(monday));store.Save(School(monday));Equal(new LocalStore(kept).Load(monday).Tasks.Count,2,"pre-restore copy survives later saves");
            File.WriteAllText(path,"{ broken");Refuse<System.Text.Json.JsonException>(()=>store.Load(monday),"damaged store is refused");Equal(StoreRecovery.IsNewerFormat(path),false,"damage is not a newer format");
            Equal(StoreRecovery.SnapshotDaily(path,DateTime.Now.AddDays(30)),false,"damaged store is never snapshotted");
            var candidates=StoreRecovery.Candidates(path,DateTime.Now);Equal(candidates.Count>=3,true,"recovery candidates");Equal(candidates.Any(c=>c.Path==path),false,"damaged store is not a candidate");
            var chosen=candidates.Single(c=>c.Path==kept);var broken=StoreRecovery.Recover(path,chosen,DateTime.Now)!;Equal(store.Load(monday).Tasks.Count,2,"recovered store");Equal(File.ReadAllText(broken),"{ broken","unreadable bytes are kept");Equal(File.Exists(kept),true,"recovery source is kept");
            File.WriteAllText(path,"{\"Schema\":99}");Equal(StoreRecovery.IsNewerFormat(path),true,"newer format is recognized");
        }
        finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
    private static void Placement()
    {
        var primary=new WindowArea(0,0,1920,1040);var left=new WindowArea(-1280,0,1280,984);var both=new[]{primary,left};
        Equal(WindowPlacement.Restore(new Preferences(),370,740,primary,both),new WindowArea(1538,12,370,740),"first placement");
        Equal(WindowPlacement.Restore(new Preferences{Placed=true,Left=-900,Top=40},370,740,primary,both),new WindowArea(-900,40,370,740),"secondary monitor position is restored");
        Equal(WindowPlacement.Restore(new Preferences{Placed=true,Left=-900,Top=40},370,740,primary,new[]{primary}),new WindowArea(0,40,370,740),"disconnected monitor returns to a visible area");
        Equal(WindowPlacement.Restore(new Preferences{Left=300,Top=20},370,740,primary,both),new WindowArea(300,20,370,740),"older release position is kept");
        Equal(WindowPlacement.Fit(new(1900,1000,370,740),both),new WindowArea(1550,300,370,740),"window is moved fully inside");
        Equal(WindowPlacement.Fit(new(100,100,370,740),new[]{new WindowArea(0,0,1366,680)}),new WindowArea(100,0,370,680),"window shrinks to a small screen");
    }
}
