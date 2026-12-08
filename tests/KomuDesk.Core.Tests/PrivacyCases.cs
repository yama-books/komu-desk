using System.Text.RegularExpressions;
using KomuDesk.Core;

internal static class PrivacyCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool b,string name){if(!b)throw new Exception(name);Console.WriteLine("PASS "+name);passed++;}
        var root=new DirectoryInfo(Directory.GetCurrentDirectory());
        while(root!=null&&!File.Exists(Path.Combine(root.FullName,"src","KomuDesk.Calendar","KomuDesk.Calendar.csproj")))root=root.Parent;
        if(root==null)throw new InvalidOperationException("source audit requires repository");
        var src=Path.Combine(root.FullName,"src");
        var calendar=Path.Combine(src,"KomuDesk.Calendar");
        var project=File.ReadAllText(Path.Combine(calendar,"KomuDesk.Calendar.csproj"));
        Check(!project.Contains("ProjectReference"),"privacy calendar assembly has no Core/Desktop reference");
        var restricted=new Regex(@"\b(RosterStudent|AttendanceSession|RosterVault|AttendanceVault|ExamVault|ExamSession|ExamAttendance|PrivateVaultLocation|SchoolData|GenericRoster)\b");
        Check(Directory.EnumerateFiles(calendar,"*.cs",SearchOption.TopDirectoryOnly).All(p=>!restricted.IsMatch(File.ReadAllText(p))),"privacy calendar client no private types");
        Check(!restricted.IsMatch(File.ReadAllText(Path.Combine(src,"KomuDesk.Desktop","UpdateClient.cs"))),"privacy update client no private types");
        var network=new Regex(@"\b(HttpClient|HttpWebRequest|WebClient|TcpClient|TcpListener|Socket|WebRequest)\b");
        foreach(var file in new[]{"GenericRoster.cs","RosterImport.cs","RosterCommit.cs","Attendance.cs","ExamAttendance.cs"})
            Check(!network.IsMatch(File.ReadAllText(Path.Combine(src,"KomuDesk.Core",file))),"privacy no network API in "+file);
        var school=SchoolData.Empty(new DateTime(2026,4,1));SchoolSetup.Register(school,"架空学年","架空科目",new[]{"A"});
        var pupil=new RosterStudent(Guid.NewGuid().ToString("N"),school.YearFrom,school.Classes[0].Id,1,"PRIVATE_NAME_CANARY","","","PRIVATE_ID_CANARY",Extra:new(){{"PRIVATE_KEY_CANARY","PRIVATE_VALUE_CANARY"}});
        RosterImport.Validate(new[]{pupil});
        var dir=Path.Combine(Path.GetTempPath(),"private-audit-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            var store=new LocalStore(Path.Combine(dir,"data.json"));store.Save(school);string backup=Path.Combine(dir,"backup.json");store.Backup(school,backup);
            Check(Directory.GetFiles(dir).All(p=>!File.ReadAllText(p).Contains("PRIVATE_")),"privacy private canary absent from normal store and backup");
        }
        finally{Directory.Delete(dir,true);}
        var desktop=Path.Combine(src,"KomuDesk.Desktop");
        var gate=File.ReadAllText(Path.Combine(desktop,"GoogleOwnedEditPanel.cs"));
        Check(gate.Contains("#if KOMU_DESK_GOOGLE_EDIT_VALIDATION")&&gate.Contains("#else")&&gate.Contains("return false;"),"privacy live editing default gate present");
        return passed;
    }
}
