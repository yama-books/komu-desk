using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal static class RosterVault
{
    private sealed record RosterDocument(int Schema,List<RosterStudent> Students);
    private static readonly Lazy<string> Location=new(()=>PrivateVaultLocation.Resolve(PrivateVaultLocation.AppRoot,"roster.bin",p=>{_=Load(p);}));
    internal static string PathName=>Location.Value;
    internal static List<RosterStudent> Load(string path)
    {
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>16_000_000)throw new InvalidDataException("名列ファイルが大きすぎます。");
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try
        {
            using var json=JsonDocument.Parse(plain);
            List<RosterStudent>? rows;
            if(json.RootElement.ValueKind==JsonValueKind.Array)rows=JsonSerializer.Deserialize<List<RosterStudent>>(plain);
            else
            {
                var doc=JsonSerializer.Deserialize<RosterDocument>(plain);
                if(doc?.Schema is not (2 or 3))throw new InvalidDataException("対応していない名列形式です。");
                rows=doc.Students;
            }
            if(rows==null)throw new InvalidDataException("名列の読み込みに失敗しました。");
            RosterImport.Validate(rows);return rows;
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static void Save(string path,List<RosterStudent> rows)
    {
        RosterImport.Validate(rows);if(File.Exists(path))Load(path);
        var plain=JsonSerializer.SerializeToUtf8Bytes(new RosterDocument(3,rows));
        try
        {
            var encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);if(encrypted.Length>16_000_000)throw new InvalidDataException("名列ファイルが大きすぎます。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(encrypted);stream.Flush(true);}
                var readback=Load(temp);if(JsonSerializer.Serialize(readback)!=JsonSerializer.Serialize(rows))throw new InvalidDataException("暗号化保存の照合に失敗しました。");
                if(File.Exists(path))File.Replace(temp,path,path+".previous",true);else File.Move(temp,path);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}
