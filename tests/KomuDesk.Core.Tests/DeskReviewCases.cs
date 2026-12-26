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
        passed=0;Focus();Records();Recovery();Placement();Continuity();return passed;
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
    private static void Continuity()
    {
        // One calculation for many days gives the same days, with an automatic examination period in between.
        var monday=new DateTime(2026,6,1);var d=School(monday);d.AutoAcademicEnabled=true;d.AutoAcademicContextReady=true;
        d.Events.Add(new LocalEvent{Title="期末考査開始",Date=SchoolData.Iso(monday.AddDays(28))});d.Events.Add(new LocalEvent{Title="期末考査終了",Date=SchoolData.Iso(monday.AddDays(31))});d.Validate();
        var now=monday.AddHours(12);var days=new LessonDays(d,now);string Text(DayResult x)=>System.Text.Json.JsonSerializer.Serialize(x);
        var all=Enumerable.Range(0,90).Select(i=>monday.AddDays(i)).ToArray();Equal(all.Count(x=>LessonEngine.Day(d,x,now).AcademicState=="exam")>=4,true,"examination period in the sample");
        Equal(all.All(x=>Text(days.Day(x))==Text(LessonEngine.Day(d,x,now))),true,"shared calculation gives the same days");Equal(all.All(x=>Agenda.Local(d,x,now,false,days).SequenceEqual(Agenda.Local(d,x,now))),true,"shared calculation gives the same agenda");
        var summer=School(monday);for(int i=1;i<=45;i++)summer.Days.Add(new DayChange{Date=SchoolData.Iso(monday.AddDays(i)),Closed=true});
        Equal(DayFocus.At(summer,monday.AddHours(20)).Following?.Date,monday.AddDays(46),"next lesson after a long holiday");
        Equal(Agenda.ReadTime("9時半"),"09:30","half past");Equal(Agenda.ReadTime("１３時半"),"13:30","half past in full width");Equal(Agenda.ReadTime("9半"),null,"half without an hour mark");

        var dir=Path.Combine(Path.GetTempPath(),"komu-continuity-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            Equal(LessonReports.CellText("一\v二\r\n三\u0001四\ud800五😀"),"一\n二\n三四五😀","workbook text");
            var book=Path.Combine(dir,"report.xlsx");LessonReports.WriteXlsx(book,new[]{new ReportTable("架空",new[]{"番号","氏名","記録"},new[]{new object?[]{1,"架空\u0002太郎","一\v二"}},2)});
            using(var zip=System.IO.Compression.ZipFile.OpenRead(book))using(var reader=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()))
            {
                var xml=reader.ReadToEnd();Equal(xml.Contains("xSplit=\"2\" ySplit=\"1\" topLeftCell=\"C2\" activePane=\"bottomRight\" state=\"frozen\""),true,"headings and names stay in view");Equal(xml.IndexOf("<sheetViews",StringComparison.Ordinal)<xml.IndexOf("<cols",StringComparison.Ordinal),true,"sheet parts in order");
            }
            using(var read=new LegacyWorkbook(book))Equal(read.Rows("架空")[2]["B"].Value,"架空太郎","control characters do not stop an export");

            var timer=Path.Combine(dir,"focus.json");FocusSession Work(string title)=>new(){Title=title,Mode="elapsed",Stages=new(){new(){Title=title,TargetMinutes=10,OriginalMinutes=10}}};
            var saved=new FocusBook{Active=Work("架空一")};FocusStore.Save(timer,saved);saved.Archive(DateTimeOffset.Now);FocusStore.Save(timer,saved);File.WriteAllText(timer,"{ broken");
            Equal(FocusStore.Previous(timer)!.Active!.Title,"架空一","last good timer save");
            var since=new FocusBook{Active=Work("架空二")};var recovered=FocusStore.Recover(timer,since,DateTimeOffset.Now);
            Equal(recovered.Active!.Title,"架空二","current timer continues");Equal(recovered.History.Single().Title,"架空一","saved timer becomes a record");Equal(FocusStore.Load(timer).History.Count,1,"recovered timers are saved");
            Equal(Directory.GetFiles(dir,"focus.json.unreadable-*").Select(File.ReadAllText).Single(),"{ broken","unreadable timers are kept");
            File.Delete(timer+".previous");File.WriteAllText(timer,"{ broken");Equal(FocusStore.Recover(timer,new FocusBook(),DateTimeOffset.Now).History.Count,0,"timers start anew without a copy");
            File.WriteAllText(timer,"{ broken");using(new FileStream(timer,FileMode.Open,FileAccess.Read,FileShare.None))Refuse<IOException>(()=>FocusStore.Recover(timer,new FocusBook(),DateTimeOffset.Now),"a file in use is not replaced");Equal(File.ReadAllText(timer),"{ broken","file in use unchanged");

            var path=Path.Combine(dir,"data.json");var store=new LocalStore(path);store.Save(School(monday));var second=School(monday);second.Tasks.Add(new Todo{Title="架空"});store.Save(second);File.Delete(path);
            var copies=StoreRecovery.Candidates(path,DateTime.Now);Equal(copies.Count>=1,true,"a missing store still has copies");
            var kept=StoreRecovery.PreservePrevious(path,DateTime.Now)!;store.Save(School(monday));store.Save(second);Equal(File.Exists(kept)&&StoreRecovery.Candidates(path,DateTime.Now).Any(c=>c.Path==kept),true,"old copy survives a fresh start");
            File.Delete(path);Equal(StoreRecovery.Recover(path,StoreRecovery.Candidates(path,DateTime.Now).First(c=>c.Path==kept),DateTime.Now),null,"nothing unreadable to keep");Equal(store.Load(monday).Groups.Count,2,"missing store recovered");
        }
        finally{Directory.Delete(dir,true);}
    }
    private static void Placement()
    {
        var primary=new WindowArea(0,0,1920,1040);var left=new WindowArea(-1280,0,1280,984);var both=new[]{primary,left};
        Equal(WindowPlacement.Restore(new Preferences(),370,740,primary,both),new WindowArea(1538,12,370,740),"first placement");
        Equal(WindowPlacement.Restore(new Preferences{Placed=true,Left=-900,Top=40},370,740,primary,both),new WindowArea(-900,40,370,740),"secondary monitor position is restored");
        Equal(WindowPlacement.Restore(new Preferences{Placed=true,Left=-900,Top=40},370,740,primary,new[]{primary}),new WindowArea(0,40,370,740),"disconnected monitor returns to a visible area");
        var above=new WindowArea(200,-864,1536,824);Equal(WindowPlacement.Restore(new Preferences{Placed=true,Left=500,Top=-700},370,740,primary,new[]{primary,above}),new WindowArea(500,-780,370,740),"monitor above, enlarged differently");
        Equal(WindowPlacement.Restore(new Preferences{Left=300,Top=20},370,740,primary,both),new WindowArea(300,20,370,740),"older release position is kept");
        Equal(WindowPlacement.Fit(new(1900,1000,370,740),both),new WindowArea(1550,300,370,740),"window is moved fully inside");
        Equal(WindowPlacement.Fit(new(100,100,370,740),new[]{new WindowArea(0,0,1366,680)}),new WindowArea(100,0,370,680),"window shrinks to a small screen");
    }
}
