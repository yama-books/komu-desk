using System.Text;

namespace KomuDesk.Core;

// S1a: pure preview. No mutation, persistence, network, or automatic application.
// Inputs use the school's local calendar dates. Google normalization/selection is a caller responsibility.
public sealed record AcademicEvent(string Source, string SourceId, string EventId, string Revision, string Date, string Title);
public sealed record AcademicTitleRule(string Title, string Kind);
public sealed record AcademicCandidate(string Date, string Kind, AcademicEvent[] Sources);
public sealed record AcademicSourceDiff(string Kind,string ApprovedDate,string CurrentDate,string Status);
public sealed record AcademicBoundary(string Date, string Kind, AcademicEvent[] Sources);
public sealed record AcademicExamWindow(string Id, AcademicBoundary Start, AcademicBoundary? End, string ProfileId);
public sealed record AcademicTermPlan(AcademicBoundary? Start, AcademicExamWindow? Final, AcademicExamWindow[] Midterms);
public sealed record AcademicDay(string Date, string State, string Reason, string? ExamId = null, string? ProfileId = null);
public sealed record AcademicPreview(AcademicDay[] Days, string[] Issues);

public static class AcademicRules
{
    public static IReadOnlyList<AcademicTitleRule> DefaultTitles => new AcademicTitleRule[] {
        new("授業開始","first-start"), new("始業式","term-start"),
        new("期末考査開始","final-start"), new("期末考査終了","final-end"),
        new("中間考査開始","mid-start"), new("中間考査終了","mid-end")
    };
    public static string NormalizeTitle(string s) => string.Concat(s.Normalize(NormalizationForm.FormKC).Where(c=>!char.IsWhiteSpace(c)));
    public static string? MatchKind(string title,IEnumerable<AcademicTitleRule> rules)
    {
        var normalized=NormalizeTitle(title);
        var exact=rules.FirstOrDefault(r=>NormalizeTitle(r.Title)==normalized);
        if(exact!=null)return exact.Kind;
        const string prefix=@"(?:第?[123一二三]学期)?";
        if(System.Text.RegularExpressions.Regex.IsMatch(normalized,"^"+prefix+@"期末考査(?:開始|第?[1一]日(?:目)?)$"))return "final-start";
        if(System.Text.RegularExpressions.Regex.IsMatch(normalized,"^"+prefix+@"期末考査(?:終了|最終日)$"))return "final-end";
        if(System.Text.RegularExpressions.Regex.IsMatch(normalized,"^"+prefix+@"始業式$"))return "term-start";
        return null;
    }
    private static void Need(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    private static bool Known(string k) => DefaultTitles.Any(t=>t.Kind==k);
    public static AcademicTitleRule[] ParseTitles(string text)
    {
        if(text.Length>20000)throw new InvalidDataException("行事名規則が長すぎます。");
        var rules=text.Replace("\r\n","\n").Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(l=>!string.IsNullOrWhiteSpace(l)).Select(l=>{
            var c=l.Split('\t');Need(c.Length==2,"行事名と種類をタブで区切ってください。");
            return new AcademicTitleRule(c[0].Trim(),c[1].Trim());
        }).ToArray();
        ValidateTitles(rules);return rules;
    }
    public static void ValidateTitles(IReadOnlyList<AcademicTitleRule> rules)
    {
        Need(rules.Count is >0 and <=100&&rules.All(r=>NormalizeTitle(r.Title)!=""&&Known(r.Kind)),"行事名規則を確認してください。");
        Need(rules.Select(r=>NormalizeTitle(r.Title)).Distinct().Count()==rules.Count,"行事名規則が重複しています。");
    }
    public static AcademicSourceDiff[] CompareSources(IEnumerable<AcademicBoundary> approved,IEnumerable<AcademicCandidate> current,Func<AcademicEvent,bool> covered)
    {
        var candidates=current.ToArray();var output=new List<AcademicSourceDiff>();
        foreach(var b in approved)foreach(var old in b.Sources)
        {
            if(!covered(old)){output.Add(new(b.Kind,b.Date,"","未取得・対象外"));continue;}
            var matches=candidates.Where(c=>c.Sources.Any(s=>s.Source==old.Source&&s.SourceId==old.SourceId&&s.EventId==old.EventId)).ToArray();
            if(matches.Length==0){output.Add(new(b.Kind,b.Date,"","候補なし・削除または名称変更の可能性"));continue;}
            if(matches.Length!=1){output.Add(new(b.Kind,b.Date,"","複数候補・要確認"));continue;}
            var m=matches[0];var same=m.Sources.Any(s=>s.Source==old.Source&&s.SourceId==old.SourceId&&s.EventId==old.EventId&&s.Revision==old.Revision);
            if(m.Date!=b.Date||m.Kind!=b.Kind||!same)output.Add(new(b.Kind,b.Date,m.Date,"変更候補"));
        }
        return output.Distinct().ToArray();
    }
    public static AcademicCandidate[] Candidates(SchoolData data, IEnumerable<AcademicEvent> events,
        IReadOnlySet<string> selectedGoogle, IEnumerable<AcademicTitleRule>? rules=null)
    {
        var from=SchoolData.ParseDate(data.YearFrom);var to=SchoolData.ParseDate(data.YearTo);
        var names=(rules??DefaultTitles).ToArray();
        ValidateTitles(names);
        return events.Where(e=>e.Source=="local"||e.Source=="google"&&selectedGoogle.Contains(e.SourceId))
            .Select(e=>(Event:e,Kind:MatchKind(e.Title,names)))
            .Where(x=>!string.IsNullOrWhiteSpace(x.Event.EventId)&&x.Kind!=null)
            .Where(x=>{var date=SchoolData.ParseDate(x.Event.Date);return date>=from&&date<=to;})
            .GroupBy(x=>(x.Event.Date,Kind:x.Kind!))
            .OrderBy(g=>g.Key.Date,StringComparer.Ordinal).ThenBy(g=>g.Key.Kind,StringComparer.Ordinal)
            .Select(g=>new AcademicCandidate(g.Key.Date,g.Key.Kind,g.Select(x=>x.Event).Distinct().ToArray())).ToArray();
    }
    public static string EventDate(string start,string end,bool allDay,string kind,TimeZoneInfo zone)
    {
        bool ending=kind is "final-end" or "mid-end";
        DateTime first,last;
        if(allDay){first=SchoolData.ParseDate(start);last=SchoolData.ParseDate(end).AddDays(-1);}
        else
        {
            var a=DateTimeOffset.Parse(start,System.Globalization.CultureInfo.InvariantCulture);
            var z=DateTimeOffset.Parse(end,System.Globalization.CultureInfo.InvariantCulture);
            Need(z>a,"予定の開始・終了が不正です。");
            first=TimeZoneInfo.ConvertTime(a,zone).Date;
            last=TimeZoneInfo.ConvertTime(z.AddTicks(-1),zone).Date;
        }
        Need(last>=first,"予定の期間が不正です。");
        return SchoolData.Iso(ending?last:first);
    }
    public static AcademicBoundary Confirm(AcademicCandidate candidate) =>
        new(candidate.Date,candidate.Kind,candidate.Sources.ToArray());

    // The caller supplies ordered term plans for the current academic year, with only explicitly
    // approved boundaries. Missing dates never manufacture a holiday. Midterms are separate windows.
    // This intentionally does not write DayChange rows or call LessonEngine.
    public static AcademicPreview Preview(SchoolData data,IReadOnlyList<AcademicTermPlan> terms,bool resumeNextDay=false)
    {
        var from=SchoolData.ParseDate(data.YearFrom);var to=SchoolData.ParseDate(data.YearTo);
        Need(from<=to&&(to-from).TotalDays<=730,"年度範囲を確認してください。");
        var days=new Dictionary<DateTime,AcademicDay>();
        var issues=new List<string>();
        for(var d=from;d<=to;d=d.AddDays(1))days[d]=new(SchoolData.Iso(d),"unresolved","境界未確定・従来計画を維持");
        if(terms.Count==0)return new(days.Values.ToArray(),new[]{"学期境界を設定してください。"});
        DateTime? Boundary(AcademicBoundary? b,string kind)
        {
            if(b==null)return null;
            Need(b.Kind==kind,"境界の種類を確認してください。");
            var date=SchoolData.ParseDate(b.Date);
            Need(date>=from&&date<=to,"年度外の境界です。");
            Need(b.Sources.All(s=>s.Date==b.Date),"境界と出所の日付が一致しません。");
            return date;
        }
        var starts=terms.Select((t,i)=>Boundary(t.Start,i==0?"first-start":"term-start")).ToArray();
        var windows=new HashSet<string>();
        var allWindows=new List<(DateTime A,DateTime Z)>();
        (DateTime A,DateTime? Z) Window(AcademicExamWindow w,bool final)
        {
            Need(!string.IsNullOrWhiteSpace(w.Id)&&windows.Add(w.Id),"考査回IDが重複しています。");
            Need(data.BellProfiles.Any(p=>p.Id==w.ProfileId&&p.ExamOnly),"考査時程を選択してください。");
            var a=Boundary(w.Start,final?"final-start":"mid-start")!.Value;
            var z=Boundary(w.End,final?"final-end":"mid-end");
            Need(z==null||a<=z,"考査開始・終了の順序が不正です。");
            if(z!=null)allWindows.Add((a,z.Value));
            return(a,z);
        }
        void Fill(DateTime a,DateTime z,string state,string reason,AcademicExamWindow? w=null)
        {
            for(var d=a;d<=z;d=d.AddDays(1))
            {
                if(!days.ContainsKey(d))continue;
                days[d]=new(SchoolData.Iso(d),state,reason,w?.Id,w?.ProfileId);
            }
        }
        if(starts[0] is DateTime first)Fill(from,first.AddDays(-1),"closed","第1学期授業開始前");
        DateTime? priorStart=null;
        for(int i=0;i<terms.Count;i++)
        {
            var t=terms[i];var start=starts[i];
            var next=i+1<terms.Count?starts[i+1]:null;
            var later=starts.Skip(i+1).FirstOrDefault(x=>x.HasValue);
            var earlier=starts.Take(i).LastOrDefault(x=>x.HasValue);
            if(start!=null)
            {
                Need(priorStart==null||start>priorStart,"学期開始の順序が不正です。");
                priorStart=start;
            }
            if(start!=null&&next!=null)Need(start<next,"学期開始の順序が不正です。");
            var resumed=start?.AddDays(i>0&&resumeNextDay?1:0);
            (DateTime A,DateTime? Z)? final=t.Final==null?null:Window(t.Final,true);
            if(final is {} f)
            {
                Need(start==null||f.A>start&&f.A>=resumed,"授業開始と期末考査の順序が不正です。");
                Need(earlier==null||f.A>earlier,"前学期との順序が不正です。");
                Need(later==null||f.A<later&&(!f.Z.HasValue||f.Z.Value<later.Value),"期末考査と後続学期が重複しています。");
                Need(next==null||f.A<next&&(!f.Z.HasValue||f.Z.Value<next.Value),"期末考査と次学期が重複しています。");
            }
            if(start==null||final==null||final.Value.Z==null)
                issues.Add($"学期 {i+1}：授業開始または期末考査の境界が未確定");
            if(resumed!=null&&final is {} known)
                Fill(resumed.Value,known.A.AddDays(-1),"normal","確認済み授業実施期間");
            // Only a complete, ordered term window authorizes exam and closure.
            if(resumed!=null&&final is {} complete&&complete.Z is DateTime finish)
            {
                Fill(complete.A,finish,"exam","確認済み期末考査",t.Final);
                if(i==terms.Count-1)Fill(finish.AddDays(1),to,"closed","最終期末考査終了後");
                else if(next is DateTime n)Fill(finish.AddDays(1),n.AddDays(resumeNextDay?0:-1),"closed","次学期授業開始前");
                else issues.Add($"学期 {i+1}：次学期開始未確定。休止範囲は推測しません。");
            }
            foreach(var mid in t.Midterms)
            {
                var m=Window(mid,false);
                Need(start==null||m.A>start&&m.A>=resumed,"中間考査が学期開始前です。");
                Need(earlier==null||m.A>earlier,"中間考査と前学期の順序が不正です。");
                Need(later==null||m.A<later&&(!m.Z.HasValue||m.Z.Value<later.Value),"中間考査が後続学期に重複しています。");
                Need(final==null||m.A<final.Value.A&&(m.Z==null||m.Z.Value<final.Value.A),"中間考査と期末考査が重複しています。");
                Need(next==null||m.A<next&&(m.Z==null||m.Z.Value<next.Value),"中間考査が次学期に重複しています。");
                if(m.Z==null||resumed==null){issues.Add($"学期 {i+1}：中間考査境界未確定");continue;}
                Fill(m.A,m.Z.Value,"exam","確認済み中間考査",mid);
            }
        }
        var ordered=allWindows.OrderBy(w=>w.A).ToArray();
        for(int i=1;i<ordered.Length;i++)Need(ordered[i].A>ordered[i-1].Z,"考査期間が重複しています。");
        return new(days.OrderBy(k=>k.Key).Select(k=>k.Value).ToArray(),issues.Distinct().ToArray());
    }
}
