using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal static class AttendanceVault
{
    internal static string PathName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOMU DESK","attendance.bin");
    private const int MaxBytes=64_000_000;
    private static readonly byte[] Entropy=System.Text.Encoding.UTF8.GetBytes("KOMU DESK attendance v1");
    internal static List<AttendanceSession> Load(string path)
    {
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>MaxBytes)throw new InvalidDataException("出欠ファイルが大きすぎます。");
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy,DataProtectionScope.CurrentUser);
        try
        {
            var rows=JsonSerializer.Deserialize<List<AttendanceSession>>(plain)??throw new InvalidDataException("出欠の読み込みに失敗しました。");
            Attendance.Validate(rows);return rows;
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static void Save(string path,List<AttendanceSession> rows)
    {
        Attendance.Validate(rows);
        // Never replace an unreadable file.
        if(File.Exists(path))Load(path);
        var plain=JsonSerializer.SerializeToUtf8Bytes(rows);
        try
        {
            var cipher=ProtectedData.Protect(plain,Entropy,DataProtectionScope.CurrentUser);
            if(cipher.Length>MaxBytes)throw new InvalidDataException("出欠ファイルが大きすぎます。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {stream.Write(cipher);stream.Flush(true);}
                File.Move(tmp,path,true);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}
