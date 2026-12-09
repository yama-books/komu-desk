using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace KomuDesk.Desktop;

// Windows user-local storage. This ACL is not isolation from other processes running as the same user.
internal static class PrivateVaultLocation
{
    internal static string AppRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOMU DESK");
    private static SecurityIdentifier User()
    {
        using var identity=WindowsIdentity.GetCurrent();
        return identity.User??throw new InvalidDataException("現在のWindowsユーザーを確認できません。");
    }
    private static SecurityIdentifier SystemSid()=>new(WellKnownSidType.LocalSystemSid,null);
    internal static void VerifyDirectory(string path)
    {
        var info=new DirectoryInfo(path);
        if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("個人データの保存先がリンクです。");
        var acl=info.GetAccessControl(AccessControlSections.Access);
        var user=User();var system=SystemSid();
        var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
        if(!acl.AreAccessRulesProtected||rules.Any(r=>r.IdentityReference!=user&&r.IdentityReference!=system)||!rules.Any(r=>r.IdentityReference==user&&r.AccessControlType==AccessControlType.Allow&&(r.FileSystemRights&FileSystemRights.FullControl)==FileSystemRights.FullControl))
            throw new InvalidDataException("個人データの保存先のアクセス権を確認できません。");
    }
    private static void CheckFile(string path)
    {
        if(Directory.Exists(path)||File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("個人データの保存先が不正です。");
    }
    internal static string Resolve(string root,string name,Action<string> validate)
    {
        if(name is not ("roster.bin" or "attendance.bin" or "exam-attendance.bin" or "local-google-sync.bin"))throw new InvalidDataException("個人データの種類が不正です。");
        string dir=Path.Combine(root,"PrivateData");Directory.CreateDirectory(root);
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("個人データの保存先がリンクです。");
        var info=Directory.CreateDirectory(dir);
        if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("個人データの保存先がリンクです。");
        var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
        foreach(var sid in new[]{User(),SystemSid()})acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        info.SetAccessControl(acl);VerifyDirectory(dir);
        string target=Path.Combine(dir,name),old=Path.Combine(root,name);CheckFile(target);CheckFile(old);CheckFile(target+".previous");
        if(File.Exists(target)||!File.Exists(old))return target;
        // Copy encrypted bytes only. Preserve old trial file; never overwrite a new vault.
        validate(old);
        var temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var input=new FileStream(old,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){input.CopyTo(output);output.Flush(true);}
            validate(temp);File.Move(temp,target);return target;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
