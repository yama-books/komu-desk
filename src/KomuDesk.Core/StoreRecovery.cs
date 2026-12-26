using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KomuDesk.Core;

public sealed record RecoveryCandidate(string Path,string Kind,DateTime SavedAt,SchoolData Data);

// Local copies of the ordinary school store only. Rosters, attendance and credentials live elsewhere.
public static class StoreRecovery
{
    public const int KeepDays=7;
    private const long MaxBytes=20_000_000;
    private static readonly Regex DailyName=new(@"\Adata-[0-9]{8}\.json\z",RegexOptions.CultureInvariant);
    private static string Stamp(DateTime now)=>now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N")[..6];
    public static string HistoryDirectory(string path)=>Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,"history");

    // A store written by a newer release is healthy. Offering an older copy would discard valid work.
    public static bool IsNewerFormat(string path)
    {
        try
        {
            if(!File.Exists(path)||new FileInfo(path).Length>MaxBytes)return false;
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            return json.RootElement.ValueKind==JsonValueKind.Object&&json.RootElement.TryGetProperty("Schema",out var schema)&&schema.TryGetInt32(out var value)&&value>SchoolData.LatestSchema;
        }
        catch(Exception e) when(e is JsonException or IOException or UnauthorizedAccessException){return false;}
    }

    // Keep the state before the first change of each day. Never delete a file this method did not name.
    public static bool SnapshotDaily(string path,DateTime now)
    {
        try
        {
            if(!File.Exists(path))return false;
            var dir=HistoryDirectory(path);
            var target=Path.Combine(dir,"data-"+now.ToString("yyyyMMdd",CultureInfo.InvariantCulture)+".json");
            if(File.Exists(target)||!TryRead(path,now,out _))return false;
            Directory.CreateDirectory(dir);
            var temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.Copy(path,temp);File.Move(temp,target);}
            finally{if(File.Exists(temp))File.Delete(temp);}
            foreach(var old in Directory.GetFiles(dir,"data-*.json").Where(f=>DailyName.IsMatch(Path.GetFileName(f))).OrderByDescending(Path.GetFileName,StringComparer.Ordinal).Skip(KeepDays))File.Delete(old);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }

    // Unlike ".previous", this copy is not replaced by the next ordinary save.
    public static string? PreserveBeforeRestore(string path,DateTime now)
    {
        if(!File.Exists(path))return null;
        var target=path+".before-restore-"+Stamp(now);
        File.Copy(path,target);
        return target;
    }

    // Starting anew writes over ".previous" at the second save, so the old copy gets a name of its own first.
    public static string? PreservePrevious(string path,DateTime now)
    {
        if(!File.Exists(path+".previous"))return null;
        var target=path+".before-restore-"+Stamp(now);File.Copy(path+".previous",target);return target;
    }

    public static IReadOnlyList<RecoveryCandidate> Candidates(string path,DateTime now)
    {
        path=Path.GetFullPath(path);
        var dir=Path.GetDirectoryName(path)!;
        var files=new List<(string Path,string Kind)>{(path+".previous","直前の保存")};
        if(Directory.Exists(dir))files.AddRange(Directory.GetFiles(dir,Path.GetFileName(path)+".before-restore-*").Select(f=>(f,"復元前の保全")));
        var history=HistoryDirectory(path);
        if(Directory.Exists(history))files.AddRange(Directory.GetFiles(history,"data-*.json").Where(f=>DailyName.IsMatch(Path.GetFileName(f))).Select(f=>(f,"日ごとの控え")));
        var result=new List<RecoveryCandidate>();
        foreach(var (file,kind) in files)
            if(TryRead(file,now,out var data))result.Add(new(file,kind,File.GetLastWriteTime(file),data!));
        return result.OrderByDescending(c=>c.SavedAt).ToArray();
    }

    // The unreadable bytes are kept beside the store before the chosen copy becomes current.
    public static string? Recover(string path,RecoveryCandidate candidate,DateTime now)
    {
        path=Path.GetFullPath(path);
        if(StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(candidate.Path),path))throw new InvalidOperationException("稼働データとは別の控えを選んでください。");
        if(!TryRead(candidate.Path,now,out _))throw new InvalidDataException("選択した控えを読み込めません。");
        string? kept=null;
        if(File.Exists(path)){kept=path+".unreadable-"+Stamp(now);File.Copy(path,kept);}
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.Copy(candidate.Path,temp);
            if(!TryRead(temp,now,out _))throw new InvalidDataException("控えの読み戻しに失敗しました。");
            File.Move(temp,path,true);
            return kept;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    private static bool TryRead(string path,DateTime now,out SchoolData? data)
    {
        data=null;
        try{if(!File.Exists(path))return false;data=new LocalStore(path).Load(now);return true;}
        catch(Exception){return false;}
    }
}
