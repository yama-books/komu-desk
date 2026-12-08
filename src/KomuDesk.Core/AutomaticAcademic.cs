namespace KomuDesk.Core;
public static class AutomaticAcademic
{
    public const string Prefix="自動判定：";
    public static bool IsAutomatic(AcademicDay day)=>day.Reason.StartsWith(Prefix,StringComparison.Ordinal);
    public static bool HideCancelled(Lesson l)=>l.State=="cancelled"&&l.AutomaticSuppression;
    public static AcademicPreview? Combine(SchoolData data,AcademicPreview? approved)
    {
        if(!data.AutoAcademicEnabled||!data.AutoAcademicContextReady)return approved;
        var local=data.Events.Select(e=>new AcademicEvent("local","local",e.Id,"",e.Date,e.Title));
        var candidates=AcademicRules.Candidates(data,local.Concat(data.AutoGoogleEvents),data.AutoGoogleSelected,data.Academic?.TitleRules);
        var markers=candidates.Where(c=>c.Kind is "final-start" or "final-end" or "term-start" or "first-start").GroupBy(c=>c.Date).ToDictionary(g=>g.Key,g=>g.Select(c=>c.Kind).ToHashSet());
        if(!markers.Values.Any(k=>k.Contains("final-start")))return approved;
        var from=SchoolData.ParseDate(data.YearFrom);var to=SchoolData.ParseDate(data.YearTo);
        var prior=approved?.Days.ToDictionary(d=>d.Date)??new Dictionary<string,AcademicDay>();
        var days=new List<AcademicDay>();var issues=new List<string>(approved?.Issues??Array.Empty<string>());
        bool stopped=false,ended=false;DateTime? resume=null;string startDate="";
        for(var date=from;date<=to;date=date.AddDays(1))
        {
            var iso=SchoolData.Iso(date);
            if(resume is DateTime r&&date>=r){stopped=false;ended=false;resume=null;}
            if(markers.TryGetValue(iso,out var kinds))
            {
                if(kinds.Contains("final-start"))
                {
                    stopped=true;ended=false;resume=null;startDate=iso;
                    if(kinds.Contains("term-start")||kinds.Contains("first-start"))issues.Add(iso+"：考査開始と授業再開が競合。休止を優先します。");
                }
                else if(stopped&&(kinds.Contains("term-start")||kinds.Contains("first-start")))
                {
                    bool nextDay=kinds.Contains("term-start")&&(data.Academic?.ResumeNextDay??data.AutoAcademicResumeNextDay);
                    if(kinds.Contains("final-end"))
                    {
                        resume=date.AddDays(1);ended=false;
                        issues.Add(iso+"：考査終了と授業再開が同日。考査終了日を含めて休止します。");
                    }
                    else if(nextDay){resume=date.AddDays(1);ended=true;}else{stopped=false;ended=false;resume=null;}
                }
            }
            prior.TryGetValue(iso,out var confirmed);
            if(confirmed!=null&&confirmed.State!="unresolved")days.Add(confirmed);
            else if(stopped&&!data.AutoProtectedDates.Contains(iso))
                days.Add(new(iso,ended?"closed":"exam",Prefix+(ended?"期末考査終了後・授業休止":"期末考査開始後・通常授業なし")+"（開始 "+startDate+"）"));
            else if(confirmed!=null)days.Add(confirmed);
            if(stopped&&kinds!=null&&kinds.Contains("final-end"))ended=true;
        }
        if(stopped)issues.Add("期末考査開始後の授業再開が未確認です。次の始業式・授業開始まで休止扱い（年度内）。");
        return new(days.ToArray(),issues.Distinct().ToArray());
    }
}
