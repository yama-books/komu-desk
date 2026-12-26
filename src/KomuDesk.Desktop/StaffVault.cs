using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
// Colleagues' names and timetables: encrypted for this Windows user, apart from the ordinary data and its backups.
internal static class StaffVault
{
    private static readonly Lazy<string> Location=new(()=>PrivateVaultLocation.Resolve(PrivateVaultLocation.AppRoot,"staff-timetable.bin",p=>{_=Load(p);}));
    internal static string PathName=>Location.Value;
    private const int MaxBytes=64_000_000;
    private static readonly byte[] Entropy=System.Text.Encoding.UTF8.GetBytes("KOMU DESK staff timetable v1");
    internal static StaffBook? Load(string path)
    {
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>MaxBytes)throw new InvalidDataException("時間割表のファイルが大きすぎます。");
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy,DataProtectionScope.CurrentUser);
        try{var book=JsonSerializer.Deserialize<StaffBook>(plain)??throw new InvalidDataException("時間割表の読み込みに失敗しました。");book.Validate();return book;}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static void Save(string path,StaffBook book)
    {
        book.Validate();
        // Never replace an unreadable file.
        if(File.Exists(path))Load(path);
        var plain=JsonSerializer.SerializeToUtf8Bytes(book);
        try
        {
            var cipher=ProtectedData.Protect(plain,Entropy,DataProtectionScope.CurrentUser);
            if(cipher.Length>MaxBytes)throw new InvalidDataException("時間割表のファイルが大きすぎます。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(cipher);stream.Flush(true);}
                if(JsonSerializer.Serialize(Load(tmp))!=JsonSerializer.Serialize(book))throw new InvalidDataException("時間割表の保存の照合に失敗しました。");
                if(File.Exists(path))File.Replace(tmp,path,path+".previous",true);else File.Move(tmp,path);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}
