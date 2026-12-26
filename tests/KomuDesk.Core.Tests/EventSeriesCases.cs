using KomuDesk.Core;

// Fictional data only.
internal static class EventSeriesCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("PASS "+title);passed++;}
        void Refuse(Action action,string title){try{action();}catch(ArgumentException){Check(true,title);return;}throw new Exception(title);}
        string Join(IReadOnlyList<DateTime> dates)=>string.Join(",",dates.Select(d=>d.ToString("MMdd")));
        var friday=new DateTime(2026,4,10);
        Check(Join(EventSeries.Dates(friday,friday,""))=="0410","single entry");
        Check(Join(EventSeries.Dates(friday,friday.AddDays(3),"day"))=="0410,0411,0412,0413","every day includes the last day");
        Check(Join(EventSeries.Dates(friday,friday.AddDays(4),"weekday"))=="0410,0413,0414","weekdays skip the weekend");
        Check(Join(EventSeries.Dates(friday.AddDays(1),friday.AddDays(3),"weekday"))=="0413","weekdays may start on a weekend");
        Check(Join(EventSeries.Dates(friday,friday.AddDays(20),"week"))=="0410,0417,0424","weekly stops before the last day");
        Check(Join(EventSeries.Dates(friday,friday.AddDays(28),"two-weeks"))=="0410,0424,0508","every other week");
        Check(Join(EventSeries.Dates(new DateTime(2026,12,25),new DateTime(2027,1,8),"week"))=="1225,0101,0108","across the new year");
        Check(EventSeries.Dates(friday,friday.AddDays(EventSeries.Limit-1),"day").Count==EventSeries.Limit,"limit allowed");
        Refuse(()=>EventSeries.Dates(friday,friday.AddDays(EventSeries.Limit),"day"),"over the limit refused");
        Refuse(()=>EventSeries.Dates(friday,friday.AddDays(-1),"week"),"backward range refused");
        Refuse(()=>EventSeries.Dates(friday.AddDays(1),friday.AddDays(2),"weekday"),"empty range refused");
        Refuse(()=>EventSeries.Dates(friday,friday,"month"),"unknown rule refused");
        var d=SchoolData.Empty(friday);var now=new DateTimeOffset(2026,4,10,9,0,0,TimeSpan.FromHours(9));
        foreach(var date in EventSeries.Dates(friday,friday.AddDays(14),"week")){var e=new LocalEvent{Title="架空定例",Date=SchoolData.Iso(date),Time="16:00"};EventTiming.Register(e,now,TimeZoneInfo.Utc);d.Events.Add(e);}
        var other=new LocalEvent{Title="架空定例",Date=SchoolData.Iso(friday)};EventTiming.Register(other,now.AddSeconds(1),TimeZoneInfo.Utc);d.Events.Add(other);
        var old=new LocalEvent{Title="架空定例",Date=SchoolData.Iso(friday)};d.Events.Add(old);d.Validate();
        Check(EventSeries.Members(d,d.Events[1]).Count==3,"entries made together");
        Check(EventSeries.Members(d,other).Count==1&&EventSeries.Members(d,old).Count==1,"other entries stay out");
        d.Events[2].Title="架空定例（変更）";Check(EventSeries.Members(d,d.Events[0]).Count==2,"renamed entry left the set");
        Check(d.Events.Select(e=>e.Id).Distinct().Count()==d.Events.Count,"independent ids");
        return passed;
    }
}
