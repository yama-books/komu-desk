using System.Globalization;

namespace KomuDesk.Core;

// Blocked explains why a period of the same class cannot be used. Cautions leave the decision to the person.
public sealed record SwapOption(string Kind,IReadOnlyList<StaffTeacher> Partners,IReadOnlyList<SwapMove> Moves,string Label,DateTime FromDate,int FromPeriod,DateTime? ToDate,int ToPeriod,string Blocked,IReadOnlyList<string> Cautions){public StaffTeacher Partner=>Partners[0];}
// Lessons before and after, in the order of SwapPlan.People: me first.
public sealed record SwapCount(string Title,IReadOnlyList<int> Before,IReadOnlyList<int> After);
public sealed record SwapPlan(SchoolData Data,StaffBook Book,LessonSwap Swap,IReadOnlyList<StaffTeacher> People,IReadOnlyList<SwapCount> Counts,bool InTimetable);
// One reading of both timetables. Make a new one after any change.
public sealed class SwapBoard
{
    private sealed record DayInfo(int Weekday,HashSet<int> Open,HashSet<int> Over,ILookup<int,(string Id,StaffSlot? Slot)> Moved,DayResult? Mine);
    private sealed record Entry(StaffTeacher Teacher,DateTime Date,int Period,string Label,string Key);
    private readonly SchoolData data;private readonly StaffBook book;private readonly DateTime now;private readonly LessonDays own,calendar;private readonly bool configured;private readonly int[] periods;
    private readonly Dictionary<DateTime,DayInfo> days=new();private readonly Dictionary<string,Dictionary<(int,int),StaffSlot>> tables;private readonly HashSet<string> away;
    public StaffTeacher Me{get;}
    public SwapBoard(SchoolData data,StaffBook book,DateTime now)
    {
        this.data=data;this.book=book;this.now=now;Me=book.Me??throw new InvalidDataException("自分の名前を選んでください。");
        own=new(data,now);configured=data.Timetables.Any(t=>t.Slots.Count>0);periods=data.Bells.Select(b=>b.Number).Order().ToArray();away=book.Away.ToHashSet();
        tables=book.Teachers.ToDictionary(t=>t.Id,t=>t.Slots.ToDictionary(s=>(s.Day,s.Period)));
        // A made-up lesson in every period shows, by the ordinary rules, which periods take place on a date.
        var every=data.Clone();every.Changes.Clear();every.Actuals.Clear();
        var probe=new TeachingGroup{ClassId=data.Groups.FirstOrDefault()?.ClassId??"",SubjectId=data.Groups.FirstOrDefault()?.SubjectId??""};every.Groups.Add(probe);
        every.Timetables=new(){new Timetable{From=data.YearFrom,To=data.YearTo,Slots=Enumerable.Range(0,7).SelectMany(d=>data.Bells.Select(b=>new Slot{Day=d,Period=b.Number,GroupId=probe.Id})).ToList()}};
        calendar=new(every,now);
    }
    private static bool Active(Lesson? l)=>l?.State is "estimated" or "remaining" or "confirmed";
    private DayInfo Info(DateTime date)
    {
        if(days.TryGetValue(date,out var info))return info;
        var iso=SchoolData.Iso(date);int weekday=data.Days.Find(x=>x.Date==iso)?.Weekday??(int)date.DayOfWeek;bool inYear=date>=SchoolData.ParseDate(data.YearFrom)&&date<=SchoolData.ParseDate(data.YearTo);
        // Giving comes before receiving, so one period can do both.
        var moved=book.Swaps.SelectMany(s=>s.Moves.Where(m=>m.Date==iso).Select(m=>(m.Period,(m.FromId,(StaffSlot?)null))).Concat(s.Moves.Where(m=>m.Date==iso).Select(m=>(m.Period,(m.ToId,(StaffSlot?)new StaffSlot{Day=weekday,Period=m.Period,Label=m.Label})))));
        var held=inYear?calendar.Day(date).Lessons.Where(l=>Active(l)&&l.Kind!="exam").ToArray():Array.Empty<Lesson>();
        return days[date]=new(weekday,held.Select(l=>l.Period).ToHashSet(),held.Where(l=>l.State!="remaining").Select(l=>l.Period).ToHashSet(),moved.ToLookup(x=>x.Item1,x=>x.Item2),inYear?own.Day(date):null);
    }
    public bool Open(DateTime date,int period)=>Info(date).Open.Contains(period);
    public Lesson? MyLesson(DateTime date,int period)=>Info(date).Mine?.Lessons.FirstOrDefault(l=>l.Period==period);
    public int Weekday(DateTime date)=>Info(date).Weekday;
    public bool IsAway(DateTime date)=>away.Contains(SchoolData.Iso(date));
    // Whether anyone has a lesson that day, so an unused Saturday or Sunday takes no room.
    public bool Taught(DateTime date){int day=Weekday(date);return periods.Any(p=>Open(date,p)&&tables.Values.Any(t=>t.TryGetValue((day,p),out var s)&&s.Kind!="off"));}
    // What the teacher does in that period after the registered exchanges. Null is free.
    public StaffSlot? At(StaffTeacher teacher,DateTime date,int period)
    {
        var info=Info(date);if(!info.Open.Contains(period))return null;
        var slot=tables[teacher.Id].GetValueOrDefault((info.Weekday,period));foreach(var (id,changed) in info.Moved[period])if(id==teacher.Id)slot=changed;
        return slot;
    }
    public string? WhyNotMovable(DateTime date,int period)
    {
        if(At(Me,date,period) is not {Kind:"lesson"})return "この時間に自分の授業はありません。";
        var lesson=MyLesson(date,period);
        return lesson?.State=="confirmed"?"実施を記録した授業は動かせません。":lesson!=null&&!Active(lesson)?"この授業は休講になっています。":null;
    }
    private bool Free(StaffTeacher t,DateTime date,int period)=>Open(date,period)&&At(t,date,period)==null&&(t.Id!=Me.Id||!IsAway(date)&&!Active(MyLesson(date,period)));
    private string Busy(StaffTeacher t,DateTime date,int period)
    {
        if(Free(t,date,period))return "";
        var who=t.Id==Me.Id?"自分":t.Name+"先生";var when=date.ToString("M/d",CultureInfo.InvariantCulture)+"の"+period+"限";
        if(t.Id==Me.Id&&IsAway(date))return "自分は"+date.ToString("M/d",CultureInfo.InvariantCulture)+"に不在です。";
        return At(t,date,period) switch{{Kind:"off"}=>who+"は"+when+"に授業を入れられません。",{Kind:"duty"} s=>who+"は"+when+"に「"+s.Label+"」があります。",{} s=>who+"は"+when+"に"+s.Label+"の授業があります。",_=>who+"は"+when+"に授業を入れられません。"};
    }
    private bool Works(StaffTeacher t,int day)=>t.Slots.Any(s=>s.Day==day&&s.Kind!="off");
    private IReadOnlyList<string> Cautions(IReadOnlyList<SwapMove> moves,IReadOnlyList<StaffTeacher> partners,DateTime from,int period)
    {
        var list=new List<string>();var ids=partners.Select(t=>t.Id).Append(Me.Id).ToHashSet();
        foreach(var m in moves.Where(m=>m.ToId!=Me.Id))
        {
            var t=partners.First(x=>x.Id==m.ToId);var date=SchoolData.ParseDate(m.Date);int day=Weekday(date);
            if(!Works(t,day))list.Add(t.Name+"先生は"+"日月火水木金土"[day]+"曜に授業がありません。出勤日か確かめてください。");
        }
        foreach(var m in moves)if(book.Teachers.Any(t=>!ids.Contains(t.Id)&&At(t,SchoolData.ParseDate(m.Date),m.Period) is {Kind:"lesson"} s&&ClassLabel.Same(s.Label,m.Label)))list.Add("同じ時間に"+m.Label+"を担当する先生がほかにもいます。");
        if(configured&&!Active(MyLesson(from,period)))list.Add("自分の時間割にこの授業がないため、交換の記録だけを残します。");
        foreach(var t in partners.Where(t=>t.Note!=""))list.Add((partners.Count>1?t.Name+"先生の備考：":"備考：")+t.Note);
        return list.Distinct().ToArray();
    }
    private static SwapMove Move(DateTime date,int period,string label,StaffTeacher from,StaffTeacher to)=>new(){Date=SchoolData.Iso(date),Period=period,Label=label,FromId=from.Id,FromName=from.Name,ToId=to.Id,ToName=to.Name};
    // Lessons of the others that can still be moved. A lesson ahead is never exchanged for one already over.
    private IEnumerable<Entry> Lessons(DateTime from,int period,DateTime start,int length)
    {
        bool ahead=!Info(from).Over.Contains(period);
        for(int i=0;i<length;i++)
        {
            var date=start.Date.AddDays(i);if(ahead&&date<now.Date)continue;
            foreach(int p in periods)if(Open(date,p)&&!(ahead&&Info(date).Over.Contains(p)))foreach(var t in book.Teachers)if(t.Id!=Me.Id&&At(t,date,p) is {Kind:"lesson"} s)yield return new(t,date,p,s.Label,ClassLabel.Key(s.Label));
        }
    }
    // Lessons on my days away that nobody has taken yet.
    public (DateTime Date,int Period,string Label)[] Uncovered()=>book.Away.Select(SchoolData.ParseDate).Where(d=>d>=now.Date).Order().SelectMany(d=>periods.Where(p=>!Info(d).Over.Contains(p)&&WhyNotMovable(d,p)==null).Select(p=>(d,p,At(Me,d,p)!.Label))).ToArray();
    // The weeks worth searching: around the lesson, never before today for a lesson that is still ahead.
    public (DateTime Start,int Length) Around(DateTime from,int weeks=3)=>(Agenda.WeekStart(from).AddDays(-7),7*(weeks+1));
    // Every period in which another teacher has the same class.
    public SwapOption[] Swaps(DateTime from,int period,DateTime start,int days=7)
    {
        if(WhyNotMovable(from,period)!=null)return Array.Empty<SwapOption>();
        var label=At(Me,from,period)!.Label;var key=ClassLabel.Key(label);var result=new List<SwapOption>();
        foreach(var e in Lessons(from,period,start,days).Where(e=>e.Key==key&&(e.Date!=from.Date||e.Period!=period)))
        {
            var blocked=Busy(Me,e.Date,e.Period);if(blocked=="")blocked=Busy(e.Teacher,from,period);
            var moves=new[]{Move(from,period,label,Me,e.Teacher),Move(e.Date,e.Period,label,e.Teacher,Me)};var people=new[]{e.Teacher};
            result.Add(new("swap",people,moves,label,from.Date,period,e.Date,e.Period,blocked,blocked==""?Cautions(moves,people,from,period):Array.Empty<string>()));
        }
        return result.ToArray();
    }
    // Teachers who are free in that period: the same subject, then those who know the class, then the lightest day.
    public SwapOption[] Covers(DateTime from,int period)
    {
        if(WhyNotMovable(from,period)!=null)return Array.Empty<SwapOption>();
        var label=At(Me,from,period)!.Label;int day=Weekday(from);
        return book.Teachers.Where(t=>t.Id!=Me.Id&&t.Slots.Any(s=>s.Kind=="lesson")&&Free(t,from,period)).OrderByDescending(t=>Works(t,day)).ThenByDescending(SameSubject).ThenByDescending(t=>Knows(t,label)).ThenBy(t=>Count(t,from,from))
            .Select(t=>{var moves=new[]{Move(from,period,label,Me,t)};return new SwapOption("cover",new[]{t},moves,label,from.Date,period,null,0,"",Cautions(moves,new[]{t},from,period));}).ToArray();
    }
    public const int TrioLimit=24;
    // Three people, for lessons that no single partner can take. In each case a plain exchange with B or C is impossible.
    public SwapOption[] Trios(DateTime from,int period,DateTime start,int days,int limit=TrioLimit)
    {
        if(WhyNotMovable(from,period)!=null)return Array.Empty<SwapOption>();
        var date=from.Date;var label=At(Me,date,period)!.Label;var key=ClassLabel.Key(label);var byClass=Lessons(date,period,start,days).ToLookup(e=>e.Key);
        var same=byClass[key].Where(e=>e.Date!=date||e.Period!=period).ToArray();var found=new List<(int Score,StaffTeacher B,StaffTeacher C,Entry Landing,SwapMove[] Moves)>();
        int Far(Entry e)=>Math.Abs((e.Date-date).Days);int Rest(StaffTeacher t,DateTime d)=>Works(t,Weekday(d))?0:14;
        foreach(var b in same)
        {
            bool meFree=Free(Me,b.Date,b.Period),bFree=Free(b.Teacher,date,period);
            if(bFree&&!meFree)
            {
                // B takes my period, C takes B's, and I take C's: all the same class.
                foreach(var c in same)if(c.Teacher.Id!=b.Teacher.Id&&(c.Date!=b.Date||c.Period!=b.Period)&&!Free(c.Teacher,date,period)&&Free(Me,c.Date,c.Period)&&Free(c.Teacher,b.Date,b.Period))
                    found.Add((Far(b)+Far(c)+Rest(b.Teacher,date)+Rest(c.Teacher,b.Date),b.Teacher,c.Teacher,c,new[]{Move(date,period,label,Me,b.Teacher),Move(b.Date,b.Period,label,b.Teacher,c.Teacher),Move(c.Date,c.Period,label,c.Teacher,Me)}));
                // I am teaching another class when B has mine. C exchanges that one with me first.
                if(!IsAway(b.Date)&&WhyNotMovable(b.Date,b.Period)==null&&At(Me,b.Date,b.Period) is {Kind:"lesson"} mine)
                    foreach(var c in byClass[ClassLabel.Key(mine.Label)])if(c.Teacher.Id!=b.Teacher.Id&&(c.Date!=date||c.Period!=period)&&Free(c.Teacher,b.Date,b.Period)&&Free(Me,c.Date,c.Period))
                        found.Add((1+Far(b)+Far(c)+Rest(b.Teacher,date)+Rest(c.Teacher,b.Date),b.Teacher,c.Teacher,b,new[]{Move(date,period,label,Me,b.Teacher),Move(b.Date,b.Period,label,b.Teacher,Me),Move(b.Date,b.Period,mine.Label,Me,c.Teacher),Move(c.Date,c.Period,mine.Label,c.Teacher,Me)}));
            }
            else if(meFree&&!bFree&&At(b.Teacher,date,period) is {Kind:"lesson"} other&&!ClassLabel.Same(other.Label,label))
            {
                // B is teaching another class in my period. C exchanges that one with B first.
                foreach(var c in byClass[ClassLabel.Key(other.Label)])if(c.Teacher.Id!=b.Teacher.Id&&(c.Date!=date||c.Period!=period)&&Free(c.Teacher,date,period)&&(Free(b.Teacher,c.Date,c.Period)||c.Date==b.Date&&c.Period==b.Period))
                    found.Add((1+Far(b)+Far(c)+Rest(c.Teacher,date)+Rest(b.Teacher,c.Date),b.Teacher,c.Teacher,b,new[]{Move(date,period,label,Me,b.Teacher),Move(b.Date,b.Period,label,b.Teacher,Me),Move(date,period,other.Label,b.Teacher,c.Teacher),Move(c.Date,c.Period,other.Label,c.Teacher,b.Teacher)}));
            }
        }
        // The nearest way for the same people, whoever comes first.
        return found.OrderBy(x=>x.Score).DistinctBy(x=>string.CompareOrdinal(x.B.Id,x.C.Id)<0?(x.B.Id,x.C.Id):(x.C.Id,x.B.Id)).Take(limit).Select(x=>{var people=new[]{x.B,x.C};return new SwapOption("trio",people,x.Moves,label,date,period,x.Landing.Date,x.Landing.Period,"",Cautions(x.Moves,people,date,period));}).ToArray();
    }
    public bool SameSubject(StaffTeacher t)=>t.Subject!=""&&t.Subject==Me.Subject;
    public static bool Knows(StaffTeacher t,string label)=>t.Slots.Any(s=>s.Kind=="lesson"&&ClassLabel.Same(s.Label,label));
    // My lessons come from the own timetable where there is one, so other changes to it are counted too.
    public int Count(StaffTeacher t,DateTime from,DateTime to,string? label=null)
    {
        int n=0;
        for(var date=from.Date;date<=to.Date;date=date.AddDays(1))foreach(int p in periods)
        {
            var slot=At(t,date,p);bool lesson=slot?.Kind=="lesson";
            if(t.Id==Me.Id&&configured){var l=MyLesson(date,p);if(l!=null)lesson=Active(l)&&LessonEngine.CountsLesson(data,l);}
            if(lesson&&(label==null||slot!=null&&ClassLabel.Same(slot.Label,label)))n++;
        }
        return n;
    }
    public const string SwapReason="授業交換",CoverReason="代講";
    private static string Reason(string kind)=>kind=="cover"?CoverReason:SwapReason;
    public SwapPlan Plan(SwapOption o)
    {
        // Checked again as a whole: everyone gives a lesson they have and is free, or becomes free, where they receive one.
        foreach(var m in o.Moves)
        {
            var date=SchoolData.ParseDate(m.Date);var giver=book.Teachers.Single(t=>t.Id==m.FromId);var taker=book.Teachers.Single(t=>t.Id==m.ToId);
            if(m.FromId==Me.Id&&WhyNotMovable(date,m.Period) is string why)throw new InvalidOperationException(why);
            if(At(giver,date,m.Period) is not {Kind:"lesson"} s||!ClassLabel.Same(s.Label,m.Label))throw new InvalidOperationException("授業が変わっています。もう一度選んでください。");
            if(!o.Moves.Any(x=>x.FromId==m.ToId&&x.Date==m.Date&&x.Period==m.Period)&&Busy(taker,date,m.Period) is {Length:>0} busy)throw new InvalidOperationException(busy);
        }
        var draft=data.Clone();var next=book.Clone();var swap=new LessonSwap{Kind=o.Kind,Label=o.Label,Moves=o.Moves.ToList()};
        var given=o.Moves.Where(m=>m.FromId==Me.Id).ToArray();Lesson? Mine(SwapMove m)=>MyLesson(SchoolData.ParseDate(m.Date),m.Period);bool applied=given.All(m=>Active(Mine(m)));
        if(applied)
        {
            void Replace(string date,int period,string group)
            {
                if(draft.Actuals.Any(a=>a.Date==date&&a.Period==period))throw new InvalidOperationException("実施を記録した時限は変えられません。");
                var old=draft.Changes.Find(c=>c.Date==date&&c.Period==period);if(old!=null)draft.Changes.Remove(old);
                draft.Changes.Add(new(){Date=date,Period=period,Action=group==""?"cancel":"replace",GroupId=group,Kind="normal",Reason=Reason(o.Kind)});swap.Changes.Add(new(){Date=date,Period=period,GroupId=group,Before=old});
            }
            var taken=o.Moves.Where(m=>m.ToId==Me.Id).ToArray();
            foreach(var m in given.Where(m=>!taken.Any(x=>x.Date==m.Date&&x.Period==m.Period)))Replace(m.Date,m.Period,"");
            foreach(var m in taken)Replace(m.Date,m.Period,Mine(given.First(x=>ClassLabel.Same(x.Label,m.Label)))!.GroupId);
        }
        next.Swaps.Add(swap);var after=new SwapBoard(draft,next,now);var people=o.Partners.Prepend(Me).ToArray();var counts=new List<SwapCount>();
        void Add(string title,DateTime a,DateTime b,string? label=null){if(counts.All(c=>c.Title!=title))counts.Add(new(title,people.Select(t=>Count(t,a,b,label)).ToArray(),people.Select(t=>after.Count(t,a,b,label)).ToArray()));}
        var dates=o.Moves.Select(m=>SchoolData.ParseDate(m.Date)).Distinct().Order().ToArray();string Short(DateTime x)=>x.ToString("M/d",CultureInfo.InvariantCulture);
        foreach(var x in dates)Add(Short(x),x,x);
        foreach(var x in dates.Select(Agenda.WeekStart).Distinct())Add(Short(x)+"の週",x,x.AddDays(6));
        var iso=SchoolData.Iso(o.FromDate);var term=data.Terms.Find(t=>string.CompareOrdinal(t.From,iso)<=0&&string.CompareOrdinal(t.To,iso)>=0);
        Add((term?.Name??"年度")+"の"+o.Label,SchoolData.ParseDate(term?.From??data.YearFrom),SchoolData.ParseDate(term?.To??data.YearTo),o.Label);
        return new(draft,next,swap,people,counts,applied);
    }
    // Puts the periods back as they were. Refused once something else has changed them.
    public static (SchoolData Data,StaffBook Book) Undo(SchoolData data,StaffBook book,string id)
    {
        int index=book.Swaps.FindIndex(s=>s.Id==id);if(index<0)throw new InvalidOperationException("交換の記録が見つかりません。");
        var swap=book.Swaps[index];if(book.Swaps.Skip(index+1).Any(s=>s.Moves.Any(m=>swap.Moves.Any(x=>x.Date==m.Date&&x.Period==m.Period&&new[]{x.FromId,x.ToId}.Intersect(new[]{m.FromId,m.ToId}).Any()))))throw new InvalidOperationException("同じ時限を使った新しい交換があります。先に新しいほうを取り消してください。");
        var draft=data.Clone();var next=book.Clone();next.Swaps.RemoveAt(index);
        foreach(var c in swap.Changes)
        {
            if(draft.Actuals.Any(a=>a.Date==c.Date&&a.Period==c.Period))throw new InvalidOperationException("実施を記録したあとは取り消せません。先に授業の記録を取り消してください。");
            var current=draft.Changes.Find(x=>x.Date==c.Date&&x.Period==c.Period);
            if(current==null||current.Action!=(c.GroupId==""?"cancel":"replace")||current.Reason!=Reason(swap.Kind)||current.GroupId!=c.GroupId)throw new InvalidOperationException("この時限は、交換のあとで別の変更をしています。「1日だけ変更」で確かめてください。");
            draft.Changes.Remove(current);if(c.Before!=null)draft.Changes.Add(c.Before);
        }
        return (draft,next);
    }
    public static IEnumerable<SwapMove> InOrder(IEnumerable<SwapMove> moves)=>moves.OrderBy(m=>m.Date,StringComparer.Ordinal).ThenBy(m=>m.Period);
    public static ReportTable Slip(IEnumerable<LessonSwap> swaps)=>new("時間割変更",new[]{"日付","曜","時限","組","もとの担当","変更後の担当"},
        InOrder(swaps.SelectMany(s=>s.Moves)).Select(m=>new object?[]{m.Date,"日月火水木金土"[(int)SchoolData.ParseDate(m.Date).DayOfWeek].ToString(),m.Period,m.Label,m.FromName,m.ToName}).ToArray());
    public static string Message(LessonSwap s)=>(s.Kind=="cover"?"授業の代わりをお願いします。":s.Kind=="trio"?"3人での授業の交換をお願いします。":"授業の交換をお願いします。")+string.Concat(InOrder(s.Moves).Select(m=>"\n"+SchoolData.ParseDate(m.Date).ToString("M月d日（ddd）",CultureInfo.GetCultureInfo("ja-JP"))+m.Period+"限 "+m.Label+"："+m.FromName+" → "+m.ToName));
}
