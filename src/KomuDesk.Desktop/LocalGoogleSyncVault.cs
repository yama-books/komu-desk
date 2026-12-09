using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using KomuDesk.Calendar;
namespace KomuDesk.Desktop;

internal sealed record LocalGoogleLink(string CalendarId,string EventId,int Minutes,bool Enabled,string Status,EditableGoogleEvent? Last);
internal sealed class LocalGoogleSyncState
{
    public string DefaultCalendar {get;set;}="";
    public int DefaultMinutes {get;set;}=60;
    public bool DefaultEnabled {get;set;}
    public Dictionary<string,LocalGoogleLink> Links {get;set;}=new();
    public LocalGoogleSyncState Copy()=>new(){DefaultCalendar=DefaultCalendar,DefaultMinutes=DefaultMinutes,DefaultEnabled=DefaultEnabled,Links=new(Links)};
}
internal static class LocalGoogleSyncVault
{
    private static readonly Lazy<string> Location=new(()=>PrivateVaultLocation.Resolve(PrivateVaultLocation.AppRoot,"local-google-sync.bin",p=>{_=Load(p);}));
    private static readonly byte[] Entropy=System.Text.Encoding.UTF8.GetBytes("KOMU DESK local Google sync v1");
    internal static LocalGoogleSyncState Load()=>Load(Location.Value);
    private static LocalGoogleSyncState Load(string path)
    {
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>20_000_000)throw new InvalidDataException("同期情報が大きすぎます。");
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy,DataProtectionScope.CurrentUser);
        try{return JsonSerializer.Deserialize<LocalGoogleSyncState>(plain)??throw new InvalidDataException("同期情報を読み込めません。");}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static void Save(LocalGoogleSyncState state)
    {
        var path=Location.Value;if(File.Exists(path))_=Load(path);
        var plain=JsonSerializer.SerializeToUtf8Bytes(state);
        try
        {
            var cipher=ProtectedData.Protect(plain,Entropy,DataProtectionScope.CurrentUser);
            if(cipher.Length>20_000_000)throw new InvalidDataException("同期情報が大きすぎます。");
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(cipher);stream.Flush(true);}
                if(File.Exists(path))File.Replace(tmp,path,path+".previous",true);else File.Move(tmp,path);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}
