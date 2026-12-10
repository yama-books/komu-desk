using KomuDesk.Core;
using System.Text.Json;
internal static class EventTimingCases
{
    public static int Run()
    {
        int passed=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        var zone=TimeZoneInfo.CreateCustomTimeZone("fixture-JST",TimeSpan.FromHours(9),"fixture","fixture");
        var now=new DateTimeOffset(2026,12,10,9,0,0,TimeSpan.FromHours(9));
        var e=new LocalEvent{Title="PRIVATE_TITLE_CANARY",Memo="PRIVATE_MEMO_CANARY",Date="2026-12-10",Time="10:00"};
        EventTiming.Register(e,now,zone);
        Check(e.CreatedAtUtc==now.ToUniversalTime()&&e.InitialPlannedStartAtUtc==now.AddHours(1).ToUniversalTime(),"registration and planned UTC");
        var before=JsonSerializer.Deserialize<LocalEvent>(JsonSerializer.Serialize(e))!;
        e.Time="11:00";EventTiming.Register(e,now.AddMinutes(30),zone);
        Check(EventTiming.RecordScheduleChange(before,e,now.AddMinutes(30),zone)&&!EventTiming.RecordScheduleChange(e,e,now,zone),"explicit schedule change only");
        Check(e.ScheduleChanges.Count==1&&e.ScheduleChanges[0].PreviousStartUtc==now.AddHours(1)&&e.ScheduleChanges[0].CurrentStartUtc==now.AddHours(2),"schedule change previous and current preserved");
        Check(e.CreatedAtUtc==now&&e.InitialPlannedStartAtUtc==now.AddHours(1),"registration and initial plan immutable");
        Check(EventTiming.MarkStarted(e,now.AddHours(2.5),zone)&&!EventTiming.MarkStarted(e,now.AddHours(3),zone),"actual start explicit and stable");
        Check(!EventTiming.MarkCompleted(e,now.AddHours(2))&&EventTiming.MarkCompleted(e,now.AddHours(3.5))&&!EventTiming.MarkCompleted(e,now.AddHours(4)),"completion explicit, ordered and stable");
        Check(!EventTiming.MarkCompleted(new LocalEvent(),now),"completion requires actual start");
        var legacy=new LocalEvent{Title="legacy",Date=e.Date,Time="08:00"};
        var allDay=new LocalEvent{Title="all day",Date=e.Date};EventTiming.Register(allDay,now,zone);
        Check(allDay.InitialPlannedStartAtUtc==null&&legacy.CreatedAtUtc==null,"all-day and historical unknown");
        string json=JsonSerializer.Serialize(EventTiming.Export(new[]{e,legacy,allDay},now,zone));using var doc=JsonDocument.Parse(json);
        var records=doc.RootElement.GetProperty("records");var record=records[0];
        Check(records.GetArrayLength()==2&&!json.Contains("PRIVATE_"),"timing export excludes unrecorded history and content");
        Check(record.GetProperty("initial_planning_lead_ms").GetInt64()==3600000&&record.GetProperty("current_planning_lead_ms").GetInt64()==7200000&&record.GetProperty("actual_start_lead_ms").GetInt64()==9000000&&record.GetProperty("start_delay_ms").GetInt64()==1800000,"initial current actual timing distinct");
        Check(record.GetProperty("elapsed_start_to_completion_ms").GetInt64()==3600000&&record.GetProperty("start_delay_at_start_ms").GetInt64()==1800000&&record.GetProperty("observed_schedule_change_count").GetInt32()==1,"additive timing export fields");
        Check(record.GetProperty("schedule_changes").GetArrayLength()==1&&doc.RootElement.GetProperty("schema_version").GetInt32()==1,"v1 additive compatibility");
        var copy=JsonSerializer.Deserialize<LocalEvent>(JsonSerializer.Serialize(e))!;
        Check(copy.CreatedAtUtc==e.CreatedAtUtc&&copy.ActualStartAtUtc==e.ActualStartAtUtc&&copy.ActualCompletedAtUtc==e.ActualCompletedAtUtc&&copy.ScheduleChanges.Count==1,"timing local JSON roundtrip");
        var prior=JsonSerializer.Deserialize<LocalEvent>(JsonSerializer.Serialize(e))!;
        e.Time="12:00";
        Check(EventTiming.RecordScheduleChange(prior,e,now.AddHours(4),zone)&&e.PlannedStartWhenStartedUtc==now.AddHours(2)&&e.ScheduleChanges.Count==2,"later schedule edit preserves planned start at actual start");
        Check(JsonSerializer.Deserialize<LocalEvent>("{\"Title\":\"legacy\"}")!.ScheduleChanges.Count==0,"old local record defaults to empty observed history");
        return passed;
    }
}
