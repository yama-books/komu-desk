namespace KomuDesk.Core;

// Local scheduling observations, not evidence that a planned activity actually occurred.
public static class EventTiming
{
    public static DateTimeOffset? PlannedStart(LocalEvent e,TimeZoneInfo zone)
    {
        if(Agenda.Minute(e.Time) is not int minute)return null;
        if(!DateTime.TryParseExact(e.Date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var date))return null;
        var local=DateTime.SpecifyKind(date.AddMinutes(minute),DateTimeKind.Unspecified);
        if(zone.IsInvalidTime(local)||zone.IsAmbiguousTime(local))return null;
        return new DateTimeOffset(local,zone.GetUtcOffset(local)).ToUniversalTime();
    }
    public static void Register(LocalEvent e,DateTimeOffset now,TimeZoneInfo zone)
    {
        if(e.CreatedAtUtc.HasValue)return;
        e.CreatedAtUtc=now.ToUniversalTime();
        e.InitialPlannedStartAtUtc=PlannedStart(e,zone);
        e.RegistrationTimeZone=zone.Id;
        e.RegistrationOffsetMinutes=(int)zone.GetUtcOffset(now).TotalMinutes;
    }
    public static bool MarkStarted(LocalEvent e,DateTimeOffset now)
    {
        if(e.ActualStartAtUtc.HasValue)return false;
        e.ActualStartAtUtc=now.ToUniversalTime();return true;
    }
    private static long? Difference(DateTimeOffset? from,DateTimeOffset? to)=>from.HasValue&&to.HasValue?(long)(to.Value-from.Value).TotalMilliseconds:null;
    public static object Export(IEnumerable<LocalEvent> events,DateTimeOffset exportedAt,TimeZoneInfo zone)
    {
        var rows=events.Where(e=>e.CreatedAtUtc.HasValue||e.ActualStartAtUtc.HasValue).Select(e=>{
            // Resolve subsequent scheduled time in the current local zone, keep original absolute timestamp.
            var planned=PlannedStart(e,zone);
            return new {
                source_event_id=e.Id,created_at=e.CreatedAtUtc,initial_planned_start_at=e.InitialPlannedStartAtUtc,planned_start_at=planned,actual_start_at=e.ActualStartAtUtc,
                registration_timezone=e.RegistrationTimeZone,registration_offset_minutes=e.RegistrationOffsetMinutes,current_schedule_timezone=zone.Id,
                initial_planning_lead_ms=Difference(e.CreatedAtUtc,e.InitialPlannedStartAtUtc),current_planning_lead_ms=Difference(e.CreatedAtUtc,planned),
                actual_start_lead_ms=Difference(e.CreatedAtUtc,e.ActualStartAtUtc),start_delay_ms=Difference(planned,e.ActualStartAtUtc),
                quality_flags=new[]{e.CreatedAtUtc==null?"registration_unknown":null,planned==null?"planned_start_unknown":null,e.ActualStartAtUtc==null?"actual_start_unknown":null,e.CreatedAtUtc>e.ActualStartAtUtc?"actual_before_registration":null}.Where(x=>x!=null).ToArray()
            };
        }).ToArray();
        return new {schema_version=1,source="komu-desk",kind="schedule-timing",exported_at=exportedAt.ToUniversalTime(),records=rows};
    }
}
