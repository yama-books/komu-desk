using System.Text.Json;
using System.Text.Json.Serialization;

namespace KomuDesk.Core;

// A local work session; deadlines and actual elapsed work are deliberately independent.
public sealed class FocusStage
{
    public string Title {get;set;}="";
    public int TargetMinutes {get;set;}=15;
    public int OriginalMinutes {get;set;}=15;
    // Optional optimistic total duration, not a guaranteed bound.
    public int? FastMinutes {get;set;}
    public double ElapsedSeconds {get;set;}
    public string State {get;set;}="pending";
    public FocusStage Copy()=>new(){Title=Title,TargetMinutes=TargetMinutes,OriginalMinutes=OriginalMinutes,FastMinutes=FastMinutes,ElapsedSeconds=ElapsedSeconds,State=State};
    [JsonIgnore] public bool CanRemove=>State=="pending"&&ElapsedSeconds==0;
    public FocusStage Fresh()=>new(){Title=Title,TargetMinutes=TargetMinutes,OriginalMinutes=TargetMinutes,FastMinutes=FastMinutes};
}
public sealed class FocusSession
{
    public string Title {get;set;}="";
    public string Mode {get;set;}="elapsed";
    public DateTimeOffset Created {get;set;}=DateTimeOffset.UtcNow;
    public DateTimeOffset? Deadline {get;set;}
    public int ReserveMinutes {get;set;}
    // Fixed work + reserve budget from the initial plan, for comparable delay percentages.
    public int? DelayBasisMinutes {get;set;}
    public string TaskId {get;set;}="";
    public List<FocusStage> Stages {get;set;}=new();
    public DateTimeOffset? Archived {get;set;}
    [JsonIgnore] public FocusStage? Current=>Stages.FirstOrDefault(s=>s.State=="pending");
    [JsonIgnore] public bool AllDone=>Stages.Count>0&&Stages.All(s=>s.State=="done");
    [JsonIgnore] public bool HasDeferred=>Stages.Any(s=>s.State=="deferred");
    [JsonIgnore] public double TotalSeconds=>Stages.Sum(s=>s.ElapsedSeconds);
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(Title)||Title.Length>200||TaskId==null||TaskId.Length>200||Mode is not ("deadline" or "duration" or "reverse" or "elapsed")||Stages==null||Stages.Count<1||Stages.Count>30||ReserveMinutes<0||ReserveMinutes>240||DelayBasisMinutes is <1 or >10320)
            throw new InvalidDataException("タイマーの設定が不正です。");
        if((Mode is "deadline" or "reverse")!=Deadline.HasValue||Mode!="reverse"&&Stages.Count!=1)
            throw new InvalidDataException("終了日時または工程数が不正です。");
        foreach(var s in Stages)
        {
            if(s==null||string.IsNullOrWhiteSpace(s.Title)||s.Title.Length>200||s.TargetMinutes<0||s.TargetMinutes>1440||s.OriginalMinutes<0||s.OriginalMinutes>1440||s.FastMinutes is int fast&&(fast<1||fast>s.TargetMinutes)||!double.IsFinite(s.ElapsedSeconds)||s.ElapsedSeconds<0||s.ElapsedSeconds>31*86400||s.State is not ("pending" or "done" or "deferred")||(Mode is "duration" or "reverse")&&(s.TargetMinutes==0||s.OriginalMinutes==0))
                throw new InvalidDataException("作業名・目標時間・記録を確認してください。");
        }
        if(Stages.Sum(s=>s.TargetMinutes)>10080||Stages.Sum(s=>s.OriginalMinutes)>10080)throw new InvalidDataException("計画は合計7日以内にしてください。");
    }
    public FocusSession Copy()=>new(){Title=Title,Mode=Mode,Created=Created,Deadline=Deadline,ReserveMinutes=ReserveMinutes,DelayBasisMinutes=DelayBasisMinutes,TaskId=TaskId,Archived=Archived,Stages=Stages.Select(s=>s.Copy()).ToList()};
    // Move by identity, not title: duplicate names and accumulated work are preserved.
    public static bool MoveStage(List<FocusStage> stages,FocusStage source,FocusStage target,bool after)
    {
        int from=stages.IndexOf(source),to=stages.IndexOf(target);
        if(from<0||to<0||from==to)return false;
        int insert=to+(after?1:0)-(from<to+(after?1:0)?1:0);
        if(insert==from)return false;
        stages.RemoveAt(from);stages.Insert(insert,source);return true;
    }
    public bool SelectStage(int index)
    {
        if(Mode!="reverse"||index<0||index>=Stages.Count||Stages[index].State=="done")return false;
        var stage=Stages[index];stage.State="pending";Stages.RemoveAt(index);int first=Stages.FindIndex(s=>s.State!="done");Stages.Insert(first<0?Stages.Count:first,stage);return true;
    }
    public void FreezeDelayBasis()
    {
        if(Mode=="reverse"&&DelayBasisMinutes==null)DelayBasisMinutes=Stages.Sum(s=>s.OriginalMinutes)+ReserveMinutes;
    }
    public FocusDelay? Delay(FocusForecast forecast)
    {
        if(Mode!="reverse"||Deadline is not DateTimeOffset due||forecast.Finish is not DateTimeOffset finish)return null;
        double basis=(DelayBasisMinutes??(Stages.Sum(s=>s.OriginalMinutes)+ReserveMinutes))*60.0;
        if(basis<=0)return null;
        double seconds=(finish-due).TotalSeconds;
        return new(seconds,Math.Max(0,seconds)/basis*100,forecast.NeedsEstimate);
    }
    public FocusForecast Forecast(DateTimeOffset now)
    {
        if(Mode=="deadline")return new(Deadline,false,false);
        if(Mode=="elapsed"||AllDone)return new(null,false,false);
        // Include ongoing overruns and explicitly extended work immediately. For an
        // incomplete overrun, elapsed is evidence of at least that much work, not completion.
        double evidenceActual=0,evidenceOriginal=0;
        foreach(var stage in Stages){
            if(stage.OriginalMinutes<=0)continue;
            double original=stage.OriginalMinutes*60.0,target=stage.TargetMinutes*60.0;
            if(stage.State=="done"&&stage.ElapsedSeconds>0){evidenceActual+=stage.ElapsedSeconds;evidenceOriginal+=original;}
            else if(stage.State!="done"&&(stage.ElapsedSeconds>=original||target>original&&stage.ElapsedSeconds>0)){
                evidenceActual+=Math.Max(stage.ElapsedSeconds,target>original?target:original);evidenceOriginal+=original;
            }
        }
        double ratio=evidenceOriginal>0?evidenceActual/evidenceOriginal:1;
        double remaining=0;bool needsEstimate=false;
        foreach(var stage in Stages.Where(s=>s.State!="done")){
            double target=stage.TargetMinutes*60.0;
            // A manually revised duration is authoritative for that stage; the
            // inferred pace applies to other unchanged stages only.
            double estimated=stage.TargetMinutes!=stage.OriginalMinutes?target:target*ratio;
            if(stage.ElapsedSeconds>=Math.Min(target,estimated))needsEstimate=true;
            remaining+=Math.Max(0,estimated-stage.ElapsedSeconds);
        }
        // If an estimate is exhausted, the projected time is provisional; the
        // missing remaining work is not guessed. The caller must label this.
        return new(now.AddSeconds(remaining),evidenceOriginal>0,needsEstimate,ratio);
    }
    public FocusTimeline Timeline(DateTimeOffset now)
    {
        if(Mode!="reverse")return new(Array.Empty<FocusTimelineRow>(),null,null,false,false);
        var remaining=Stages.Where(s=>s.State=="pending").Concat(Stages.Where(s=>s.State=="deferred")).ToArray();
        if(remaining.Length==0)return new(Array.Empty<FocusTimelineRow>(),null,null,false,false);
        DateTimeOffset? cursor=now;double fastSeconds=0;bool fastKnown=true,fastExhausted=false;
        var rows=new List<FocusTimelineRow>();
        foreach(var stage in remaining){double seconds=stage.TargetMinutes*60.0-stage.ElapsedSeconds;var start=cursor;var end=seconds>0?cursor?.AddSeconds(seconds):null;
            rows.Add(new(stage,ReferenceEquals(stage,Current),start,end,seconds>0?seconds:null));cursor=end;
            if(stage.FastMinutes is not int min){fastKnown=false;continue;}
            double optimistic=min*60.0-stage.ElapsedSeconds;if(optimistic<=0){fastExhausted=true;fastKnown=false;}else fastSeconds+=optimistic;
        }
        return new(rows,cursor,fastKnown?now.AddSeconds(fastSeconds):null,remaining.Any(s=>s.State=="deferred"),fastExhausted);
    }
    public void Accrue(double seconds)
    {
        if(!double.IsFinite(seconds)||seconds<0)throw new ArgumentException("Invalid elapsed delta");
        if(Current is FocusStage s)s.ElapsedSeconds=Math.Min(31*86400,s.ElapsedSeconds+seconds);
    }
    public void Complete(){if(Current is FocusStage s)s.State="done";}
    public void Defer(){if(Current is FocusStage s)s.State="deferred";}
    public void ReturnDeferred(){foreach(var s in Stages.Where(s=>s.State=="deferred"))s.State="pending";}
    public bool CanExtend(int minutes)
    {
        if(Current is not FocusStage s||Mode is not ("duration" or "reverse")||minutes<1||minutes>1440)return false;
        int target=Math.Max(s.TargetMinutes,(int)Math.Ceiling(s.ElapsedSeconds/60))+minutes;
        return target<=1440&&Stages.Sum(x=>x.TargetMinutes)-s.TargetMinutes+target<=10080;
    }
    public bool Extend(int minutes)
    {
        if(!CanExtend(minutes)||Current is not FocusStage s)return false;
        FreezeDelayBasis();s.TargetMinutes=Math.Max(s.TargetMinutes,(int)Math.Ceiling(s.ElapsedSeconds/60))+minutes;return true;
    }
    public double StageRemaining=>Current is FocusStage s?s.TargetMinutes*60.0-s.ElapsedSeconds:0;
    public double DeadlineRemaining(DateTimeOffset now)=>Deadline.HasValue?(Deadline.Value-now).TotalSeconds:0;
    public bool HasUnestimatedWork=>Mode=="reverse"&&Stages.Any(s=>s.State!="done"&&s.ElapsedSeconds>=s.TargetMinutes*60.0);
    public bool EstimateRemaining(int minutes)
    {
        if(Current is not FocusStage s||Mode!="reverse"||minutes<1||minutes>1440)return false;
        int target=(int)Math.Ceiling(s.ElapsedSeconds/60)+minutes;
        if(target>1440||Stages.Sum(x=>x.TargetMinutes)-s.TargetMinutes+target>10080)return false;
        FreezeDelayBasis();s.TargetMinutes=target;return true;
    }
    public double RemainingWork=>Stages.Where(s=>s.State!="done").Sum(s=>Math.Max(0,s.TargetMinutes*60.0-s.ElapsedSeconds));
    public double SpareSeconds(DateTimeOffset now)=>DeadlineRemaining(now)-RemainingWork;
    public DateTimeOffset? PlannedStart=>Deadline?.AddMinutes(-Stages.Sum(s=>s.OriginalMinutes)-ReserveMinutes);
    public static string Clock(double seconds)
    {
        var magnitude=(long)Math.Min(99999999,Math.Floor(Math.Abs(seconds)));
        string value=magnitude>=3600?$"{magnitude/3600:00}:{magnitude/60%60:00}:{magnitude%60:00}":$"{magnitude/60:00}:{magnitude%60:00}";
        return seconds<0?"+"+value:value;
    }
}
public sealed record FocusTimelineRow(FocusStage Stage,bool Current,DateTimeOffset? Start,DateTimeOffset? End,double? RemainingSeconds);
public sealed record FocusTimeline(IReadOnlyList<FocusTimelineRow> Rows,DateTimeOffset? PlannedFinish,DateTimeOffset? FastFinish,bool IncludesDeferred,bool FastExhausted);
public sealed record FocusForecast(DateTimeOffset? Finish,bool BasedOnActual,bool NeedsEstimate,double PaceRatio=1);
public sealed record FocusDelay(double Seconds,double Percent,bool Provisional);
public sealed class FocusTemplate
{
    public string Name {get;set;}="";
    public int ReserveMinutes {get;set;}
    public List<FocusStage> Stages {get;set;}=new();
    public void Validate()=>new FocusSession{Title=Name,Mode="reverse",Deadline=DateTimeOffset.UtcNow,ReserveMinutes=ReserveMinutes,Stages=Stages}.Validate();
}
public sealed class FocusBook
{
    public int Schema {get;set;}=1;
    public FocusSession? Active {get;set;}
    public List<FocusTemplate> Templates {get;set;}=new();
    public List<FocusSession> History {get;set;}=new();
    public double? Left {get;set;}
    public double? Top {get;set;}
    public bool Pinned {get;set;}=true;
    public bool Compact {get;set;}
    public int? DisplayMode {get;set;}
    [JsonIgnore] public int EffectiveDisplayMode=>DisplayMode??(Compact?1:0);
    public bool CountUp {get;set;}
    public void Validate()
    {
        if(DisplayMode is <0 or >2||Schema!=1||Templates==null||History==null||Templates.Count>50||History.Count>100||Left is double x&&!double.IsFinite(x)||Top is double y&&!double.IsFinite(y))throw new InvalidDataException("タイマー保存形式が不正です。");
        Active?.Validate();if(Active?.Archived!=null)throw new InvalidDataException("実行中記録が不正です。");
        foreach(var t in Templates)t.Validate();
        foreach(var s in History){s.Validate();if(s.Archived==null)throw new InvalidDataException("作業記録が不正です。");}
    }
    public void Archive(DateTimeOffset now)
    {
        if(Active==null)return;
        Active.Archived=now;History.Insert(0,Active);Active=null;
        if(History.Count>100)History.RemoveRange(100,History.Count-100);
    }
}
public static class FocusStore
{
    private static readonly JsonSerializerOptions Options=new(){WriteIndented=true};
    public static FocusBook Load(string path)
    {
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>4_000_000)throw new InvalidDataException("タイマー記録が大きすぎます。");
        var book=JsonSerializer.Deserialize<FocusBook>(File.ReadAllText(path),Options)??throw new InvalidDataException("タイマー記録を読み込めません。");
        book.Validate();return book;
    }
    public static FocusBook? Previous(string path)
    {
        try{return File.Exists(path+".previous")?Load(path+".previous"):null;}catch(Exception){return null;}
    }
    // For a file that cannot be read. It is kept under another name; work timed since the start is added to the last good save.
    public static FocusBook Recover(string path,FocusBook current,DateTimeOffset now)
    {
        FocusBook book;
        try{book=Load(path);}
        catch(Exception e) when(e is not IOException and not UnauthorizedAccessException)
        {
            book=Previous(path)??new();
            if(File.Exists(path))File.Move(path,path+".unreadable-"+now.ToLocalTime().ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N")[..6]);
        }
        if(current.Active!=null){book.Archive(now);book.Active=current.Active;}
        book.History.InsertRange(0,current.History);if(book.History.Count>100)book.History.RemoveRange(100,book.History.Count-100);
        foreach(var made in current.Templates.Where(t=>book.Templates.All(x=>x.Name!=t.Name)))if(book.Templates.Count<50)book.Templates.Add(made);
        Save(path,book);return book;
    }
    public static void Save(string path,FocusBook book)
    {
        book.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(stream,book,Options);stream.Flush(true);}
            if(File.Exists(path))File.Replace(tmp,path,path+".previous",true);else File.Move(tmp,path);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
