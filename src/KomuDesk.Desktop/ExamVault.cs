using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal static class ExamVault
{
    private static readonly Lazy<string> Location=new(()=>PrivateVaultLocation.Resolve(PrivateVaultLocation.AppRoot,"exam-attendance.bin",p=>{_=Load(p);}));
    internal static string PathName=>Location.Value;
    private const int MaxBytes=64_000_000;
    private static readonly byte[] Entropy=System.Text.Encoding.UTF8.GetBytes("KOMU DESK exam attendance v1");
    internal static List<ExamSession> Load(string path)
    {
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>MaxBytes)throw new InvalidDataException("考査出欠ファイルが大きすぎます。");
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy,DataProtectionScope.CurrentUser);
        try
        {
            var rows=JsonSerializer.Deserialize<List<ExamSession>>(plain)??throw new InvalidDataException("考査出欠の読み込みに失敗しました。");
            ExamAttendance.Validate(rows);return rows;
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static void Save(string path,List<ExamSession> rows)
    {
        ExamAttendance.Validate(rows);
        // Never replace an unreadable file.
        if(File.Exists(path))Load(path);
        var plain=JsonSerializer.SerializeToUtf8Bytes(rows);
        try
        {
            var cipher=ProtectedData.Protect(plain,Entropy,DataProtectionScope.CurrentUser);
            if(cipher.Length>MaxBytes)throw new InvalidDataException("考査出欠ファイルが大きすぎます。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {stream.Write(cipher);stream.Flush(true);}
                var restored=Load(tmp);if(JsonSerializer.Serialize(restored)!=JsonSerializer.Serialize(rows))throw new InvalidDataException("考査出欠保存の照合に失敗しました。");
                if(File.Exists(path))File.Replace(tmp,path,path+".previous",true);else File.Move(tmp,path);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}
