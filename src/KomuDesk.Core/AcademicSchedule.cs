namespace KomuDesk.Core;

// Persist only confirmed rules and exam decisions, not hundreds of DayChange rows.
public sealed class AcademicPlan
{
    public AcademicTermPlan[] Terms {get;set;}=Array.Empty<AcademicTermPlan>();
    public bool ResumeNextDay {get;set;}
    public AcademicTitleRule[] TitleRules {get;set;}=AcademicRules.DefaultTitles.ToArray();
    public List<ExamDecision> Exams {get;set;}=new();
}
public sealed class ExamDecision
{
    public string ExamId {get;set;}="";
    public string GroupId {get;set;}="";
    public string Status {get;set;}="unset"; // unset / none / scheduled
    public string Date {get;set;}="";
    public int? Period {get;set;}
    public bool? Count {get;set;} // null = school default
}
public static class AcademicSchedule
{
    private static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    public static bool HasSettings(SchoolData d)=>d.Academic!=null||d.Days.Any(x=>x.ForceNormalLessons)||d.Actuals.Any(x=>x.EffectiveCount.HasValue);
    private static AcademicPreview? Confirmed(SchoolData d)=>d.Academic==null?null:AcademicRules.Preview(d,d.Academic.Terms,d.Academic.ResumeNextDay);
    public static AcademicPreview? Derive(SchoolData d)=>AutomaticAcademic.Combine(d,Confirmed(d));
    public static void Validate(SchoolData d)
    {
        Need(d.Days.All(x=>!x.ForceNormalLessons||!x.Closed),"「考査中も授業」と「授業なし」を同時に指定できません。");
        if(d.Academic==null)return;
        Need(d.Schema>=5,"学期自動判定の保存形式を確認してください。");
        var plan=d.Academic;
        Need(plan.Terms.Length is >=1 and <=12,"学期数を確認してください。");
        AcademicRules.ValidateTitles(plan.TitleRules);
        var preview=Confirmed(d)!;
        var windows=plan.Terms.SelectMany(t=>t.Midterms.Concat(t.Final==null?Array.Empty<AcademicExamWindow>():new[]{t.Final!})).ToDictionary(w=>w.Id);
        var days=preview.Days.ToDictionary(x=>x.Date);
        var occupied=new HashSet<(string,int)>();
        foreach(var row in plan.Exams)
        {
            Need(windows.ContainsKey(row.ExamId)&&d.Groups.Any(g=>g.Id==row.GroupId),"考査回・担当授業を確認してください。");
            Need(row.Status is "unset" or "none" or "scheduled","考査実施状態を確認してください。");
            if(row.Status!="scheduled"){Need(row.Date==""&&row.Period==null&&row.Count==null,"考査なし・未設定に日付や算入指定はできません。");continue;}
            Need(days.TryGetValue(row.Date,out var day)&&day.State=="exam"&&day.ExamId==row.ExamId,"考査期間内の日付を選択してください。");
            var profile=d.BellProfiles.Single(p=>p.Id==windows[row.ExamId].ProfileId);
            Need(row.Period.HasValue&&profile.Bells.Any(b=>b.Number==row.Period),"考査時程の時限を選択してください。");
            Need(occupied.Add((row.Date,row.Period!.Value)),"同じ日・時限に考査が重複しています。");
            var manual=d.Days.SingleOrDefault(x=>x.Date==row.Date);
            Need(manual==null||!manual.Closed&&!manual.ForceNormalLessons&&!manual.UseNormalBells&&(manual.ProfileId==""||manual.ProfileId==profile.Id)&&(!manual.MaxPeriod.HasValue||row.Period<=manual.MaxPeriod),"考査割当と日別変更が競合しています。");
            Need(!d.Changes.Any(c=>c.Date==row.Date&&c.Period==row.Period),"考査割当と個別時限変更が競合しています。");
            Need(!d.Actuals.Any(x=>x.Date==row.Date&&x.Period==row.Period&&(x.GroupId!=row.GroupId||x.Kind!="exam")),"考査の割当と実施済みの授業が競合しています。");
        }
        foreach(var group in plan.Exams.GroupBy(x=>(x.ExamId,x.GroupId)))
            Need(group.All(x=>x.Status=="scheduled")||group.Count()==1,"考査の有無と実施日が競合しています。");
    }
    public static (string ExamId,string GroupId)[] MissingDecisions(SchoolData d)
    {
        if(d.Academic==null)return Array.Empty<(string,string)>();
        var ids=d.Academic.Terms.SelectMany(t=>t.Midterms.Concat(t.Final==null?Array.Empty<AcademicExamWindow>():new[]{t.Final!})).Select(w=>w.Id);
        return (from id in ids from g in d.Groups where !d.Academic.Exams.Any(e=>e.ExamId==id&&e.GroupId==g.Id&&e.Status!="unset") select (id,g.Id)).ToArray();
    }
    public static DayResult ApplyDay(SchoolData d,DateTime date,DateTime now,DayResult legacy,AcademicPreview? preview)
    {
        var state=preview?.Days.FirstOrDefault(x=>x.Date==legacy.Date);
        if(state==null)return legacy;
        var manual=d.Days.SingleOrDefault(x=>x.Date==legacy.Date);
        if(manual?.ForceNormalLessons==true||manual?.Closed==true)
            return legacy with{AcademicState="manual",AcademicNote="日別指定を優先"};
        if(state.State=="unresolved")
            return legacy with{AcademicState=state.State,AcademicNote=state.Reason,Configured=false};
        if(state.State=="normal")return legacy with{AcademicState=state.State,AcademicNote=state.Reason};
        var actuals=d.Actuals.Where(x=>x.Date==legacy.Date).Select(x=>x.Period).ToHashSet();
        var edits=d.Changes.Where(x=>x.Date==legacy.Date).ToDictionary(x=>x.Period);
        var assignments=state.State=="exam"&&state.ExamId!=null&&d.Academic!=null?d.Academic.Exams.Where(x=>x.Status=="scheduled"&&x.Date==legacy.Date&&x.ExamId==state.ExamId).ToArray():Array.Empty<ExamDecision>();
        var assigned=assignments.Select(x=>x.Period!.Value).ToHashSet();
        var lessons=new List<Lesson>();
        foreach(var l in legacy.Lessons)
        {
            if(actuals.Contains(l.Period)){lessons.Add(l);continue;}
            if(assigned.Contains(l.Period))continue;
            if(AutomaticAcademic.IsAutomatic(state)&&(!AutomaticAcademic.AppliesTo(d,state,l)||d.AutoProtectedLessons.Contains(new(d.YearFrom,l.Date,l.Period,l.GroupId)))){lessons.Add(l);continue;}
            if(edits.TryGetValue(l.Period,out var e)&&e.Action=="replace")
            {
                if(AutomaticAcademic.IsAutomatic(state)&&(l.State is "estimated" or "remaining")){lessons.Add(l);continue;}
                // Explicit overrides are visible but conflicting derived periods are not counted.
                lessons.Add(l with{State="unresolved",Note="学期・考査期間と個別変更が競合"});continue;
            }
            lessons.Add(l with{State="cancelled",Note=state.Reason,AutomaticSuppression=true});
        }
        foreach(var row in assignments)
        {
            int n=row.Period!.Value;if(actuals.Contains(n))continue;
            var bell=d.BellProfiles.Single(p=>p.Id==state.ProfileId).Bells.Single(b=>b.Number==n);
            string status=date.Date.Add(SchoolData.ParseTime(bell.End))<=now?"estimated":"remaining";
            lessons.Add(new(legacy.Date,n,row.GroupId,bell.Start,bell.End,"exam",status,state.Reason,bell.Countable,row.Count??d.CountExams));
        }
        return new(legacy.Date,true,lessons.OrderBy(x=>x.Period).ToArray(),state.State,state.Reason);
    }
    // Approval must compare the live source against the preview. No attendance entry is modified.
    public static void GuardApproval(SchoolData old,SchoolData next,IReadOnlyList<AttendanceSession> saved,DateTime now)
    {
        Need(old.YearFrom==next.YearFrom&&old.YearTo==next.YearTo,"年度変更は別操作で行ってください。");
        var before=Derive(old);var after=Derive(next);
        foreach(var a in old.Actuals)
        {
            var n=next.Actuals.SingleOrDefault(x=>x.Date==a.Date&&x.Period==a.Period);
            Need(n!=null&&System.Text.Json.JsonSerializer.Serialize(n)==System.Text.Json.JsonSerializer.Serialize(a),"実施済みの授業は、授業の画面から変更してください。");
        }
        foreach(var s in saved.Where(s=>s.Key.Year==old.YearFrom))
        {
            var k=s.Key;var date=SchoolData.ParseDate(k.Date);
            string Signature(SchoolData d,AcademicPreview? p)
            {
                var l=LessonEngine.Day(d,date,now,p).Lessons.SingleOrDefault(x=>x.Period==k.Period&&x.GroupId==k.GroupId);
                return l==null?"missing":$"{l.Start}|{l.End}|{l.Kind}|{LessonEngine.CountsLesson(d,l)}|{l.State is "confirmed" or "estimated" or "remaining"}";
            }
            Need(Signature(old,before)==Signature(next,after),"出欠入力済みの授業に変更が及ぶため適用できません。");
        }
    }
    public static SchoolData Approve(SchoolData source,AcademicPlan plan,IReadOnlyList<AttendanceSession> saved,DateTime now)
    {
        var next=source.Clone();
        next.Academic=System.Text.Json.JsonSerializer.Deserialize<AcademicPlan>(System.Text.Json.JsonSerializer.Serialize(plan))!;
        next.Schema=Math.Max(5,next.Schema);next.Validate();GuardApproval(source,next,saved,now);
        return next;
    }
}
