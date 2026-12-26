namespace KomuDesk.Core;

public sealed record AcademicMarker(string Date,string Kind,string Scope,string? EndDate,string[]? GradeIds,AcademicEvent Event)
{
    public bool Resolved=>GradeIds==null||GradeIds.Length>0;
}
public static class AutomaticAcademic
{
    public const string Prefix="自動判定：";
    public static bool IsAutomatic(AcademicDay day)=>day.Reason.StartsWith(Prefix,StringComparison.Ordinal);
    public static bool HideCancelled(Lesson l)=>l.State=="cancelled"&&l.AutomaticSuppression;
    public static AcademicMarker[] Inspect(SchoolData data,IEnumerable<AcademicEvent>? events=null,IEnumerable<AcademicTitleRule>? rules=null)
    {
        var source=events??data.Events.Select(e=>new AcademicEvent("local","local",e.Id,"",e.Date,e.Title)).Concat(data.AutoGoogleEvents);
        var names=(rules??data.Academic?.TitleRules??AcademicRules.DefaultTitles).ToArray();
        return source.Where(e=>(e.Source=="local"||e.Source=="google"&&data.AutoGoogleSelected.Contains(e.SourceId))&&
            string.CompareOrdinal(e.Date,data.YearFrom)>=0&&string.CompareOrdinal(e.Date,data.YearTo)<=0)
            .Select(e=>(Event:e,Match:AcademicTitleParser.Parse(e.Title,names)))
            .Where(x=>x.Match!=null).Select(x=>{
                var m=x.Match!;var end=AcademicTitleParser.EndDate(m,x.Event);
                return new AcademicMarker(x.Event.Date,m.Kind,m.Scope,end!=null&&string.CompareOrdinal(end,data.YearTo)<=0?end:null,AcademicTitleParser.ResolveScope(data,m),x.Event);
            }).OrderBy(x=>x.Date,StringComparer.Ordinal).ThenBy(x=>x.Kind,StringComparer.Ordinal).ToArray();
    }
    public static bool AppliesTo(SchoolData data,AcademicDay day,Lesson lesson)
    {
        if(day.AutomaticGradeIds==null)return true;
        var group=data.Groups.Find(g=>g.Id==lesson.GroupId);
        var cls=data.Classes.Find(c=>c.Id==group?.ClassId);
        return cls!=null&&day.AutomaticGradeIds.Contains(cls.GradeId);
    }
    public static AcademicPreview? Combine(SchoolData data,AcademicPreview? approved)
    {
        if(!data.AutoAcademicEnabled||!data.AutoAcademicContextReady)return approved;
        var observed=Inspect(data);
        // A confirmed teaching-start boundary is also valid resume evidence, even when Google does not contain that event.
        var confirmedStarts=(data.Academic?.Terms??Array.Empty<AcademicTermPlan>()).Select(t=>t.Start).OfType<AcademicBoundary>()
            .Select(b=>new AcademicMarker(b.Date,b.Kind,"",null,null,new AcademicEvent("confirmed","local","confirmed:"+b.Date,"",b.Date,"確定済み授業開始")));
        var markers=observed.Concat(confirmedStarts).ToArray();
        var issues=new List<string>(approved?.Issues??Array.Empty<string>());
        foreach(var marker in observed.Where(x=>!x.Resolved))issues.Add(marker.Date+"：対象学年を照合できません。学年名・番号・別名を確認してください。");
        if(observed.Any(m=>m.GradeIds!=null)&&data.Grades.Any(g=>AcademicTitleParser.GradeOrdinal(g)==null))
            issues.Add("学年限定の予定がありますが、学年区分を照合できない登録学年があります。基本設定の学年名・番号・別名を確認してください。");
        if(!markers.Any(m=>m.Resolved&&m.Kind is "final-start" or "mid-start"))
            return approved==null?(issues.Count==0?null:new(Array.Empty<AcademicDay>(),issues.Distinct().ToArray())):approved with{Issues=issues.Distinct().ToArray()};
        var from=SchoolData.ParseDate(data.YearFrom);var to=SchoolData.ParseDate(data.YearTo);
        var prior=approved?.Days.ToDictionary(d=>d.Date)??new Dictionary<string,AcademicDay>();
        var states=new Dictionary<string,List<(string Grade,string State,string Start)>>();
        var grades=data.Grades.Select(g=>g.Id).DefaultIfEmpty("").ToArray();
        foreach(var grade in grades)
        {
            var relevant=markers.Where(m=>m.Resolved&&(m.GradeIds==null||m.GradeIds.Contains(grade))).ToArray();
            var byDate=relevant.GroupBy(m=>m.Date).ToDictionary(g=>g.Key,g=>g.ToArray());
            bool final=false,ended=false;DateTime? resume=null;string startDate="";string? finalEnd=null,midEnd=null,midStart=null;
            for(var date=from;date<=to;date=date.AddDays(1))
            {
                var iso=SchoolData.Iso(date);
                if(resume is DateTime r&&date>=r){final=false;ended=false;resume=null;finalEnd=null;}
                if(final&&finalEnd!=null&&string.CompareOrdinal(iso,finalEnd)>0)ended=true;
                if(midEnd!=null&&string.CompareOrdinal(iso,midEnd)>0){midEnd=null;midStart=null;}
                byDate.TryGetValue(iso,out var today);today??=Array.Empty<AcademicMarker>();
                bool Has(string kind)=>today.Any(m=>m.Kind==kind);
                if(Has("final-start"))
                {
                    final=true;ended=false;resume=null;startDate=iso;midEnd=null;midStart=null;
                    finalEnd=today.Where(m=>m.Kind=="final-start").Select(m=>m.EndDate).OfType<string>().OrderBy(s=>s,StringComparer.Ordinal).LastOrDefault();
                    if(Has("term-start")||Has("first-start"))issues.Add(iso+"：考査開始と授業再開が競合。休止を優先します。");
                }
                else if(final&&(Has("term-start")||Has("first-start")))
                {
                    bool nextDay=Has("term-start")&&(data.Academic?.ResumeNextDay??data.AutoAcademicResumeNextDay);
                    if(Has("final-end")||finalEnd!=null&&string.CompareOrdinal(iso,finalEnd)<=0)
                    {
                        resume=finalEnd!=null&&string.CompareOrdinal(iso,finalEnd)<=0?SchoolData.ParseDate(finalEnd).AddDays(1):date.AddDays(1);
                        ended=false;issues.Add(iso+"：考査終了と授業再開が競合。明示された考査終了日を含めて休止します。");
                    }
                    else if(nextDay){resume=date.AddDays(1);ended=true;}
                    else{final=false;ended=false;resume=null;finalEnd=null;}
                }
                if(!final&&Has("mid-start"))
                {
                    midStart=iso;
                    // Midterms are bounded: use a suffix or the next matching end before another start/term boundary.
                    var explicitEnd=today.Where(m=>m.Kind=="mid-start").Select(m=>m.EndDate).OfType<string>().OrderBy(s=>s,StringComparer.Ordinal).LastOrDefault();
                    var nextBoundary=relevant.Where(m=>string.CompareOrdinal(m.Date,iso)>0&&m.Kind is "mid-end" or "mid-start" or "final-start" or "term-start" or "first-start").OrderBy(m=>m.Date,StringComparer.Ordinal).FirstOrDefault();
                    midEnd=explicitEnd??(Has("mid-end")?iso:nextBoundary?.Kind=="mid-end"?nextBoundary.Date:iso);
                    if(explicitEnd==null&&!Has("mid-end")&&nextBoundary?.Kind!="mid-end")issues.Add(iso+"：中間考査の終わりの日が分からないため、開始日だけを授業なしにします。");
                }
                if(final||midEnd!=null)
                {
                    if(!states.TryGetValue(iso,out var list))states[iso]=list=new();
                    list.Add((grade,final&&ended?"closed":"exam",final?startDate:midStart!));
                }
                if(final&&Has("final-end"))ended=true;
                if(Has("mid-end")){midEnd=null;midStart=null;}
            }
            if(final)issues.Add("期末考査のあとの授業再開日が分からないため、次の始業式か授業開始の予定まで（なければ年度末まで）授業なしにします。");
        }
        var days=new List<AcademicDay>();
        for(var date=from;date<=to;date=date.AddDays(1))
        {
            var iso=SchoolData.Iso(date);prior.TryGetValue(iso,out var confirmed);
            // Approved actual exam assignments and explicit closures remain authoritative.
            if(confirmed!=null&&confirmed.State is "exam" or "closed"){days.Add(confirmed);continue;}
            if(states.TryGetValue(iso,out var scoped)&&!data.AutoProtectedDates.Contains(iso))
            {
                bool all=scoped.Count==grades.Length;bool exam=scoped.Any(x=>x.State=="exam");
                string reason=Prefix+(all?"":"一部学年・")+(exam?"考査期間・通常授業休止":"考査終了後・授業休止")+"（開始 "+string.Join(" / ",scoped.Select(x=>x.Start).Distinct())+"）";
                days.Add(new(iso,exam?"exam":"closed",reason){AutomaticGradeIds=all?null:scoped.Select(x=>x.Grade).ToArray()});
            }
            else if(confirmed!=null)days.Add(confirmed);
        }
        return new(days.ToArray(),issues.Distinct().ToArray());
    }
}
