namespace KomuDesk.Core;
// Prepare only. Caller must durably archive the old data before activating the new year.
public static class YearTransition
{
    public static SchoolData Next(SchoolData source,DateTime from,DateTime to)
    {
        source.Validate();from=from.Date;to=to.Date;
        if(from<=SchoolData.ParseDate(source.YearTo)||to<from||(to-from).TotalDays>730)throw new InvalidDataException("現在の年度より後の、重複しない期間を指定してください。");
        var next=source.Clone();next.YearFrom=SchoolData.Iso(from);next.YearTo=SchoolData.Iso(to);
        next.Terms.Clear();next.Academic=null;next.Actuals.Clear();next.Days.Clear();next.Changes.Clear();
        next.Timetables.Clear();next.Timetables.Add(new Timetable{From=next.YearFrom,To=next.YearTo,Name="通常"});
        // Keep master IDs, general events/tasks, bell profiles, rule definitions and preferences.
        // Never promote or copy roster, attendance, exam records or prior timetable slots.
        next.Validate();return next;
    }
}
