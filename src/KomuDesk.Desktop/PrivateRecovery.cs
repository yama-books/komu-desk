using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal static class PrivateRecovery
{
    private static readonly byte[] Entropy=System.Text.Encoding.UTF8.GetBytes("KOMU DESK year archive v1");
    private const int MaxArchive=64_000_000;
    internal static string LocalFile(string path)
    {
        var full=Path.GetFullPath(path);
        if(new DriveInfo(Path.GetPathRoot(full)!).DriveType!=DriveType.Fixed)throw new InvalidDataException("固定ローカルドライブを選んでください。");
        if(Directory.Exists(full)||File.Exists(full)&&(File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("ファイルのリンクは使用できません。");
        for(var d=new DirectoryInfo(Path.GetDirectoryName(full)!);d!=null;d=d.Parent)if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("保存先のリンク・フォルダを確認してください。");
        return full;
    }
    static bool Same(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(a),Path.GetFullPath(b));
    internal static void CheckExternal(string path,string appRoot)
    {
        var full=LocalFile(path);var root=Path.GetFullPath(appRoot).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(full.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("アプリの稼働フォルダ以外を指定してください。");
    }
    static byte[] Read(string path)
    {
        path=LocalFile(path);using var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(s.Length<=0||s.Length>MaxArchive)throw new InvalidDataException("ファイルのサイズを確認してください。");
        var bytes=new byte[(int)s.Length];s.ReadExactly(bytes);return bytes;
    }
    static void WriteNew(string path,byte[] bytes)
    {
        path=LocalFile(path);using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);stream.Write(bytes);stream.Flush(true);
    }
    internal static void Backup(string source,string dest,Action<string> validate)
    {
        if(Same(source,dest))throw new InvalidDataException();
        var bytes=Read(source);validate(source);
        var temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{WriteNew(temp,bytes);validate(temp);if(!Read(temp).SequenceEqual(bytes))throw new InvalidDataException();File.Move(temp,LocalFile(dest));}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    // Restore only one vault per operation. Current raw bytes are kept even if corrupt.
    // No claim of a multi-file transaction. Cross-reference checks are the caller's responsibility.
    internal static string? Restore(string source,string target,Action<string> validate)
    {
        if(Same(source,target)||!File.Exists(source))throw new InvalidDataException();
        var bytes=Read(source);var temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        string? preserved=null;
        try
        {
            WriteNew(temp,bytes);validate(temp);if(!Read(temp).SequenceEqual(bytes))throw new InvalidDataException();
            LocalFile(target);
            if(File.Exists(target))
            {
                preserved=target+".before-restore-"+Guid.NewGuid().ToString("N");
                var old=Read(target);WriteNew(preserved,old);if(!Read(preserved).SequenceEqual(old))throw new InvalidDataException();
                File.Replace(temp,target,null,true);
            }
            else File.Move(temp,target);
            return preserved;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string Archive(SchoolData old,string dir)
    {
        old.Validate();var path=Path.Combine(dir,"year-"+old.YearFrom+"-"+Guid.NewGuid().ToString("N")+".bin");
        var plain=JsonSerializer.SerializeToUtf8Bytes(old);
        try{
            var cipher=ProtectedData.Protect(plain,Entropy,DataProtectionScope.CurrentUser);if(cipher.Length>MaxArchive)throw new InvalidDataException();
            var temp=path+".tmp";
            try{WriteNew(temp,cipher);var readback=ReadYear(temp);if(JsonSerializer.Serialize(readback)!=JsonSerializer.Serialize(old))throw new InvalidDataException();File.Move(temp,path);return path;}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static SchoolData ReadYear(string path)
    {
        var plain=ProtectedData.Unprotect(Read(path),Entropy,DataProtectionScope.CurrentUser);
        try{var data=JsonSerializer.Deserialize<SchoolData>(plain)??throw new InvalidDataException();data.Validate();return data;}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}
