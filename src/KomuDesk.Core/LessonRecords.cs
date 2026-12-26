namespace KomuDesk.Core;

// Explicit teacher actions on lesson records. Recalculation and imports never call these.
public static class LessonRecords
{
    public static bool CanRecord(Lesson lesson,DateTime now)=>
        lesson.State=="estimated"||lesson.State=="remaining"&&SchoolData.ParseDate(lesson.Date).Add(SchoolData.ParseTime(lesson.Start))<=now;
    public static Lesson[] Pending(SchoolData data,DateTime from,DateTime to,DateTime now)
    {
        from=from.Date;to=to.Date;
        if(from>to||(to-from).TotalDays>730)throw new ArgumentException("期間を確認してください。");
        var preview=AcademicSchedule.Derive(data);var result=new List<Lesson>();
        for(var day=from;day<=to&&day<=now.Date;day=day.AddDays(1))result.AddRange(LessonEngine.Day(data,day,now,preview).Lessons.Where(l=>l.State=="estimated"));
        return result.ToArray();
    }
    // Finished lessons only. Existing records, cancellations and unresolved lessons are left as they are.
    public static int ConfirmHeld(SchoolData data,IReadOnlyList<Lesson> lessons)
    {
        if(lessons.Any(l=>l.State!="estimated"))throw new InvalidOperationException("終了した未確定の授業だけをまとめて確定できます。");
        foreach(var lesson in lessons)LessonEngine.Confirm(data,lesson,true,lesson.Note);
        return lessons.Count;
    }
    private static ActualLesson Find(SchoolData data,string date,int period)=>data.Actuals.SingleOrDefault(a=>a.Date==date&&a.Period==period)??throw new InvalidOperationException("確定した授業が見つかりません。");
    public static void Correct(SchoolData data,string date,int period,bool held,string note)
    {
        var actual=Find(data,date,period);actual.Held=held;actual.Note=note;
    }
    // The timetable may have changed since confirmation, so callers show the returned lesson first.
    public static Lesson? Withdraw(SchoolData data,string date,int period,DateTime now)
    {
        data.Actuals.Remove(Find(data,date,period));
        return LessonEngine.Day(data,SchoolData.ParseDate(date),now).Lessons.SingleOrDefault(l=>l.Period==period);
    }
}
