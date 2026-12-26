using System.Text.Json;

namespace KomuDesk.Core;

// Blocked explains why a period of the same class cannot be used. Cautions leave the decision to the person.
public sealed record SwapOption(string Kind,StaffTeacher Partner,DateTime FromDate,int FromPeriod,DateTime? ToDate,int ToPeriod,string Label,string Blocked,IReadOnlyList<string> Cautions);
public sealed record SwapCount(string Title,int MeBefore,int MeAfter,int PartnerBefore,int PartnerAfter);
public sealed record SwapPlan(SchoolData Data,StaffBook Book,LessonSwap Swap,IReadOnlyList<SwapCount> Counts,bool InTimetable);
// One reading of both timetables. Make a new one after any change.
public sealed class SwapBoard
{
    private readonly SchoolData data;private readonly StaffBook book;private readonly DateTime now;private readonly LessonDays own,calendar;private readonly bool configured;
    private readonly Dictionary<DateTime,HashSet<int>> open=new();private readonly Dictionary<DateTime,DayResult> mine=new();
    public StaffTeacher Me{get;}
    public SwapBoard(SchoolData data,StaffBook book,DateTime now)
    {
        this.data=data;this.book=book;this.now=now;Me=book.Me??throw new InvalidDataException("自分の名前を選んでください。");
        own=new(data,now);configured=data.Timetables.Any(t=>t.Slots.Count>0);
        // A made-up lesson in every period shows, by the ordinary rules, which periods take place on a date.
        var every=data.Clone();every.Changes.Clear();every.Actuals.Clear();
        var probe=new TeachingGroup{ClassId=data.Groups.FirstOrDefault()?.ClassId??"",SubjectId=data.Groups.FirstOrDefault()?.SubjectId??""};every.Groups.Add(probe);
        every.Timetables=new(){new Timetable{From=data.YearFrom,To=data.YearTo,Slots=Enumerable.Range(0,7).SelectMany(d=>data.Bells.Select(b=>new Slot{Day=d,Period=b.Number,GroupId=probe.Id})).ToList()}};
        calendar=new(every,now);
    }
    private static bool Active(Lesson? l)=>l?.State is "estimated" or "remaining" or "confirmed";
    private bool InYear(DateTime date)=>date>=SchoolData.ParseDate(data.YearFrom)&&date<=SchoolData.ParseDate(data.YearTo);
    public bool Open(DateTime date,int period)
    {
        if(!InYear(date))return false;
        if(!open.TryGetValue(date,out var periods))open[date]=periods=calendar.Day(date).Lessons.Where(Active).Select(l=>l.Period).ToHashSet();
        return periods.Contains(period);
    }
    public Lesson? MyLesson(DateTime date,int period)
    {
        if(!InYear(date))return null;
        if(!mine.TryGetValue(date,out var day))mine[date]=day=own.Day(date);
        return day.Lessons.FirstOrDefault(l=>l.Period==period);
    }
    public int Weekday(DateTime date)=>data.Days.Find(x=>x.Date==SchoolData.Iso(date))?.Weekday??(int)date.DayOfWeek;
    // Whether anyone has a lesson that day, so an unused Saturday or Sunday takes no room.
    public bool Taught(DateTime date){int day=Weekday(date);return data.Bells.Any(b=>Open(date,b.Number)&&book.Teachers.Any(t=>t.Slots.Any(s=>s.Day==day&&s.Period==b.Number&&s.Kind!="off")));}
    // What the teacher does in that period after the registered exchanges. Null is free.
    public StaffSlot? At(StaffTeacher teacher,DateTime date,int period)
    {
        if(!Open(date,period))return null;
        int day=Weekday(date);var slot=teacher.Slots.Find(s=>s.Day==day&&s.Period==period);var iso=SchoolData.Iso(date);
        foreach(var s in book.Swaps)
        {
            bool from=s.FromDate==iso&&s.FromPeriod==period,to=s.Kind=="swap"&&s.ToDate==iso&&s.ToPeriod==period;if(!from&&!to)continue;
            if(teacher.Id==Me.Id)slot=to?Taught(s.Label):null;else if(teacher.Id==s.PartnerId)slot=from?Taught(s.Label):null;
        }
        return slot;
        StaffSlot Taught(string label)=>new(){Day=day,Period=period,Label=label};
    }
    public string? WhyNotMovable(DateTime date,int period)
    {
        if(At(Me,date,period) is not {Kind:"lesson"})return "この時間に自分の授業はありません。";
        var lesson=MyLesson(date,period);
        return lesson?.State=="confirmed"?"実施を記録した授業は動かせません。":lesson!=null&&!Active(lesson)?"この授業は休講になっています。":null;
    }
    private string Busy(StaffTeacher t,DateTime date,int period)
    {
        var who=t.Id==Me.Id?"自分":t.Name+"先生";var when=date.ToString("M/d",System.Globalization.CultureInfo.InvariantCulture)+"の"+period+"限";
        if(At(t,date,period) is {} slot)return slot.Kind switch{"off"=>who+"は"+when+"に授業を入れられません。","duty"=>who+"は"+when+"に「"+slot.Label+"」があります。",_=>who+"は"+when+"に"+slot.Label+"の授業があります。"};
        return t.Id==Me.Id&&Active(MyLesson(date,period))?"自分は"+when+"に授業があります。":"";
    }
    private IReadOnlyList<string> Cautions(StaffTeacher partner,DateTime from,int period,DateTime? to,int toPeriod,string label)
    {
        var list=new List<string>();int day=Weekday(from);
        if(!partner.Slots.Any(s=>s.Day==day&&s.Kind!="off"))list.Add(partner.Name+"先生は"+"日月火水木金土"[day]+"曜に授業がありません。出勤日か確かめてください。");
        bool Shared(DateTime d,int p)=>book.Teachers.Any(t=>t.Id!=Me.Id&&t.Id!=partner.Id&&At(t,d,p) is {Kind:"lesson"} s&&ClassLabel.Same(s.Label,label));
        if(Shared(from,period)||to is DateTime d&&Shared(d,toPeriod))list.Add("同じ時間に"+label+"を担当する先生がほかにもいます。");
        if(configured&&!Active(MyLesson(from,period)))list.Add("自分の時間割にこの授業がないため、交換の記録だけを残します。");
        if(partner.Note!="")list.Add("備考："+partner.Note);
        return list;
    }
    // Every period in which another teacher has the same class.
    public SwapOption[] Swaps(DateTime from,int period,DateTime start,int days=7)
    {
        if(WhyNotMovable(from,period)!=null)return Array.Empty<SwapOption>();
        var label=At(Me,from,period)!.Label;var result=new List<SwapOption>();
        for(int i=0;i<days;i++)foreach(int p in data.Bells.Select(b=>b.Number).Order())
        {
            var date=start.Date.AddDays(i);if(date==from.Date&&p==period||!Open(date,p))continue;
            foreach(var t in book.Teachers.Where(t=>t.Id!=Me.Id))
            {
                if(At(t,date,p) is not {Kind:"lesson"} slot||!ClassLabel.Same(slot.Label,label))continue;
                var blocked=Busy(Me,date,p);if(blocked=="")blocked=Busy(t,from,period);
                result.Add(new("swap",t,from.Date,period,date,p,label,blocked,Cautions(t,from,period,date,p,label)));
            }
        }
        return result.ToArray();
    }
    // Teachers who are free in that period: the same subject, then those who know the class, then the lightest day.
    public SwapOption[] Covers(DateTime from,int period)
    {
        if(WhyNotMovable(from,period)!=null)return Array.Empty<SwapOption>();
        var label=At(Me,from,period)!.Label;
        return book.Teachers.Where(t=>t.Id!=Me.Id&&t.Slots.Any(s=>s.Kind=="lesson")&&Busy(t,from,period)=="").OrderByDescending(SameSubject).ThenByDescending(t=>Knows(t,label)).ThenBy(t=>Count(t,from,from))
            .Select(t=>new SwapOption("cover",t,from.Date,period,null,0,label,"",Cautions(t,from,period,null,0,label))).ToArray();
    }
    public bool SameSubject(StaffTeacher t)=>t.Subject!=""&&t.Subject==Me.Subject;
    public static bool Knows(StaffTeacher t,string label)=>t.Slots.Any(s=>s.Kind=="lesson"&&ClassLabel.Same(s.Label,label));
    public DateTime? NextWeekWithSwap(DateTime from,int period,DateTime after,int weeks=8)
    {
        for(int i=0;i<weeks;i++){var start=after.Date.AddDays(7*i);if(Swaps(from,period,start).Any(o=>o.Blocked==""))return start;}
        return null;
    }
    // My lessons come from the own timetable where there is one, so other changes to it are counted too.
    public int Count(StaffTeacher t,DateTime from,DateTime to,string? label=null)
    {
        int n=0;
        for(var date=from.Date;date<=to.Date;date=date.AddDays(1))foreach(int p in data.Bells.Select(b=>b.Number))
        {
            var slot=At(t,date,p);bool lesson=slot?.Kind=="lesson";
            if(t.Id==Me.Id&&configured){var l=MyLesson(date,p);if(l!=null)lesson=Active(l)&&LessonEngine.CountsLesson(data,l);}
            if(lesson&&(label==null||slot!=null&&ClassLabel.Same(slot.Label,label)))n++;
        }
        return n;
    }
    public const string SwapReason="授業交換",CoverReason="代講";
    public SwapPlan Plan(SwapOption o)
    {
        if(WhyNotMovable(o.FromDate,o.FromPeriod) is string why)throw new InvalidOperationException(why);
        var blocked=Busy(o.Partner,o.FromDate,o.FromPeriod);if(blocked==""&&o.ToDate is DateTime target)blocked=Busy(Me,target,o.ToPeriod);
        if(blocked!="")throw new InvalidOperationException(blocked);
        var draft=data.Clone();var next=book.Clone();var lesson=MyLesson(o.FromDate,o.FromPeriod);bool applied=Active(lesson);
        var swap=new LessonSwap{Kind=o.Kind,PartnerId=o.Partner.Id,PartnerName=o.Partner.Name,MyName=Me.Name,Label=o.Label,FromDate=SchoolData.Iso(o.FromDate),FromPeriod=o.FromPeriod,ToDate=o.ToDate is DateTime d?SchoolData.Iso(d):"",ToPeriod=o.ToPeriod,GroupId=applied?lesson!.GroupId:""};
        if(applied)
        {
            LessonChange? Replace(LessonChange change)
            {
                if(draft.Actuals.Any(a=>a.Date==change.Date&&a.Period==change.Period))throw new InvalidOperationException("実施を記録した時限は変えられません。");
                var old=draft.Changes.Find(c=>c.Date==change.Date&&c.Period==change.Period);if(old!=null)draft.Changes.Remove(old);draft.Changes.Add(change);return old;
            }
            var reason=o.Kind=="swap"?SwapReason:CoverReason;
            swap.FromBefore=Replace(new(){Date=swap.FromDate,Period=swap.FromPeriod,Action="cancel",Reason=reason});
            if(o.Kind=="swap")swap.ToBefore=Replace(new(){Date=swap.ToDate,Period=swap.ToPeriod,Action="replace",GroupId=swap.GroupId,Kind="normal",Reason=reason});
        }
        next.Swaps.Add(swap);var after=new SwapBoard(draft,next,now);var counts=new List<SwapCount>();
        void Add(string title,DateTime a,DateTime b,string? label=null)
        {
            if(counts.All(c=>c.Title!=title))counts.Add(new(title,Count(Me,a,b,label),after.Count(Me,a,b,label),Count(o.Partner,a,b,label),after.Count(o.Partner,a,b,label)));
        }
        var dates=new[]{o.FromDate,o.ToDate??o.FromDate}.Distinct().Order().ToArray();string Short(DateTime x)=>x.ToString("M/d",System.Globalization.CultureInfo.InvariantCulture);
        foreach(var x in dates)Add(Short(x),x,x);
        foreach(var x in dates.Select(Agenda.WeekStart).Distinct())Add(Short(x)+"の週",x,x.AddDays(6));
        var term=data.Terms.Find(t=>string.CompareOrdinal(t.From,swap.FromDate)<=0&&string.CompareOrdinal(t.To,swap.FromDate)>=0);
        Add((term?.Name??"年度")+"の"+o.Label,SchoolData.ParseDate(term?.From??data.YearFrom),SchoolData.ParseDate(term?.To??data.YearTo),o.Label);
        return new(draft,next,swap,counts,applied);
    }
    // Puts both periods back as they were. Refused once something else has changed them.
    public static (SchoolData Data,StaffBook Book) Undo(SchoolData data,StaffBook book,string id)
    {
        int index=book.Swaps.FindIndex(s=>s.Id==id);if(index<0)throw new InvalidOperationException("交換の記録が見つかりません。");
        var swap=book.Swaps[index];(string,int)[] Slots(LessonSwap s)=>s.Kind=="swap"?new[]{(s.FromDate,s.FromPeriod),(s.ToDate,s.ToPeriod)}:new[]{(s.FromDate,s.FromPeriod)};
        if(book.Swaps.Skip(index+1).Any(s=>Slots(s).Intersect(Slots(swap)).Any()))throw new InvalidOperationException("同じ時限を使った新しい交換があります。先に新しいほうを取り消してください。");
        var draft=data.Clone();var next=book.Clone();next.Swaps.RemoveAt(index);
        if(swap.GroupId!="")
        {
            void Restore(string date,int period,string action,LessonChange? before)
            {
                if(draft.Actuals.Any(a=>a.Date==date&&a.Period==period))throw new InvalidOperationException("実施を記録したあとは取り消せません。先に授業の記録を取り消してください。");
                var current=draft.Changes.Find(c=>c.Date==date&&c.Period==period);
                if(current==null||current.Action!=action||current.Reason!=(swap.Kind=="swap"?SwapReason:CoverReason)||action=="replace"&&current.GroupId!=swap.GroupId)throw new InvalidOperationException("この時限は、交換のあとで別の変更をしています。「1日だけ変更」で確かめてください。");
                draft.Changes.Remove(current);if(before!=null)draft.Changes.Add(before);
            }
            Restore(swap.FromDate,swap.FromPeriod,"cancel",swap.FromBefore);if(swap.Kind=="swap")Restore(swap.ToDate,swap.ToPeriod,"replace",swap.ToBefore);
        }
        return (draft,next);
    }
    public static ReportTable Slip(IEnumerable<LessonSwap> swaps)
    {
        object?[] Row(string date,int period,string label,string before,string after)=>new object?[]{date,"日月火水木金土"[(int)SchoolData.ParseDate(date).DayOfWeek].ToString(),period,label,before,after};
        return new("時間割変更",new[]{"日付","曜","時限","組","もとの担当","変更後の担当"},swaps.SelectMany(s=>s.Kind=="swap"?new[]{Row(s.FromDate,s.FromPeriod,s.Label,s.MyName,s.PartnerName),Row(s.ToDate,s.ToPeriod,s.Label,s.PartnerName,s.MyName)}:new[]{Row(s.FromDate,s.FromPeriod,s.Label,s.MyName,s.PartnerName)}).OrderBy(r=>r[0]).ThenBy(r=>r[2]).ToArray());
    }
    public static string Message(LessonSwap s)
    {
        string When(string date,int period)=>SchoolData.ParseDate(date).ToString("M月d日（ddd）",System.Globalization.CultureInfo.GetCultureInfo("ja-JP"))+period+"限";
        return s.Kind=="swap"?$"授業の交換をお願いします。\n{When(s.FromDate,s.FromPeriod)} {s.Label}：{s.MyName} → {s.PartnerName}\n{When(s.ToDate,s.ToPeriod)} {s.Label}：{s.PartnerName} → {s.MyName}":$"授業の代わりをお願いします。\n{When(s.FromDate,s.FromPeriod)} {s.Label}：{s.MyName} → {s.PartnerName}";
    }
}
