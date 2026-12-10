using System.Diagnostics;
using KomuDesk.Core;
using KomuDesk.Desktop;

if(!OperatingSystem.IsWindows()||Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||args.Length!=3||args[0]!="--isolated-ci")throw new InvalidOperationException("Hosted Windows CI only.");
var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOMU DESK");
if(Directory.Exists(home))throw new InvalidOperationException("Refuse to use any existing application data.");
Process? app=null;
try
{
    Directory.CreateDirectory(home);
    // Use a fictional, valid first-run dataset with one local task.
    var store=new LocalStore(Path.Combine(home,"data.json"));
    var data=SchoolData.Empty(DateTime.Today);
    data.Tasks.Add(new Todo{Title="CI fictional task"});
    var fixture=new LocalEvent{Title="CI fictional local event",Date=SchoolData.Iso(DateTime.Today),Time="09:30"};
    EventTiming.Register(fixture,DateTimeOffset.Now,TimeZoneInfo.Local);
    data.Events.Add(fixture);
    store.Save(data);
    using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(8));
    if(UpdateInstall.Current!=new Version(0,1,36))throw new Exception("Unexpected source version");
    var zip=Path.GetFullPath(args[1]);var sha=UpdatePackage.ParseChecksum(File.ReadAllText(args[2]));
    if(Path.GetFileName(zip)!=UpdatePackage.AssetName)throw new Exception("Unexpected package name");
    UpdatePackage.Verify(zip,sha);
    var staged=Path.Combine(UpdateInstall.Root,"v0.1.37-preview-"+Guid.NewGuid().ToString("N"));
    UpdatePackage.Extract(zip,staged,ct.Token);
    var version=System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(staged,"KOMU-DESK.dll")).Version;
    if(version!=new Version(0,1,37,0)||!UpdateInstall.IsManaged(staged,out var managedVersion)||managedVersion!=new Version(0,1,37))throw new Exception("Invalid staged candidate");
    using(var probe=Process.Start(new ProcessStartInfo(Path.Combine(staged,"KOMU-DESK.exe")){UseShellExecute=false,WorkingDirectory=staged,ArgumentList={"--smoke"}})??throw new Exception("Cannot preflight"))
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try{await probe.WaitForExitAsync(limit.Token);}catch{if(!probe.HasExited)probe.Kill();throw;}
        if(probe.ExitCode!=0)throw new Exception("Candidate preflight failed");
    }
    UpdateRetention.RecordPackage(staged);
    Console.WriteLine("PASS v0.1.36 package validation, extraction, v0.1.37 fictional WPF preflight");
    var pointer=Path.Combine(UpdateInstall.Root,"active.txt");
    if(File.Exists(pointer))throw new Exception("Preflight unexpectedly activated");
    // Simulate a still-running old process and release it by writing a signal.
    var signal=Path.Combine(home,"old-exit.txt");
    using var old=Process.Start(new ProcessStartInfo("powershell.exe"){UseShellExecute=false,CreateNoWindow=true,ArgumentList={"-NoProfile","-Command",$"while (!(Test-Path -LiteralPath '{signal.Replace("'","''")}')) {{ Start-Sleep -Milliseconds 100 }}"}})??throw new Exception("Cannot start old process");
    try
    {
        var start=new ProcessStartInfo(Path.Combine(staged,"KOMU-DESK.exe")){UseShellExecute=false,WorkingDirectory=staged,ArgumentList={"--update-wait",old.Id.ToString()}};
        app=Process.Start(start)??throw new Exception("Cannot start new process");
        await Task.Delay(1500,ct.Token);
        if(File.Exists(pointer)||app.HasExited)throw new Exception("Activated before old process exited");
        File.WriteAllText(signal,"exit");
        await old.WaitForExitAsync(ct.Token);
        var deadline=DateTime.UtcNow.AddSeconds(30);
        while(!File.Exists(pointer)&&DateTime.UtcNow<deadline&&!app.HasExited)await Task.Delay(200,ct.Token);
        if(!File.Exists(pointer)||File.ReadAllText(pointer)!=Path.GetFileName(staged)||app.HasExited)throw new Exception("New version activation failed");
        if((store.Load(DateTime.Today).Tasks.Single().Title!="CI fictional task"||store.Load(DateTime.Today).Events.Single().Title!="CI fictional local event"))throw new Exception("Local data changed");
        Console.WriteLine("PASS old-process wait, actual WPF activation, local task preservation");
        deadline=DateTime.UtcNow.AddSeconds(10);
        while(app.MainWindowHandle==IntPtr.Zero&&DateTime.UtcNow<deadline){await Task.Delay(200,ct.Token);app.Refresh();}
        if(!app.CloseMainWindow())throw new Exception("Cannot close new application normally");
        using var closeTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));await app.WaitForExitAsync(closeTimeout.Token);
        if(app.ExitCode!=0||(store.Load(DateTime.Today).Tasks.Single().Title!="CI fictional task"||store.Load(DateTime.Today).Events.Single().Title!="CI fictional local event"))throw new Exception("Updated application did not close safely");
        var after=store.Load(DateTime.Today).Events.Single();
        if(after.Id!=fixture.Id||after.CreatedAtUtc!=fixture.CreatedAtUtc||after.InitialPlannedStartAtUtc!=fixture.InitialPlannedStartAtUtc)throw new Exception("Existing timing metadata changed");
        using(var parsed=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(home,"data.json"))))
        {
            var row=parsed.RootElement.GetProperty("Events")[0];
            if(row.GetProperty("ScheduleChanges").GetArrayLength()!=0||row.GetProperty("ActualCompletedAtUtc").ValueKind!=System.Text.Json.JsonValueKind.Null)throw new Exception("Legacy timing defaults invalid");
        }
        Console.WriteLine("PASS updated application normal shutdown and additive legacy timing defaults");
        UpdateInstall.ClearPointer();
        if(File.Exists(pointer))throw new Exception("Rollback pointer remains");
        Console.WriteLine("PASS clear active pointer; staged version remains");
    }
    finally{if(!old.HasExited)old.Kill();}
}
finally
{
    if(app!=null){if(!app.HasExited){app.Kill();await app.WaitForExitAsync();}app.Dispose();}
    if(Directory.Exists(home))Directory.Delete(home,true);
}
