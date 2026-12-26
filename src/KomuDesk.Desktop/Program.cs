using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;

internal static class Program
{
    private static void CheckRetention()
    {
        // Only disposable CI fixture directories; no existing user settings or versions.
        var root=Path.Combine(Path.GetTempPath(),"komu-retention-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string Name(int n,char id)=>$"v0.1.{n}-preview-"+new string(id,32);
            string Fixture(string name,bool manifest=false,bool extra=false)
            {
                var dir=Path.Combine(root,name);Directory.CreateDirectory(dir);
                foreach(string file in new[]{"KOMU-DESK.exe","KOMU-DESK.dll","KOMU-DESK.runtimeconfig.json"})
                    File.Copy(Path.Combine(AppContext.BaseDirectory,file),Path.Combine(dir,file));
                if(manifest)UpdateRetention.RecordPackage(dir);
                if(extra)File.WriteAllText(Path.Combine(dir,"user-data.txt"),"fictional");
                return dir;
            }
            int current=UpdateInstall.Current.Build;var active=Fixture(Name(current+2,'a'));var keep=Fixture(Name(current+1,'b'));
            var clean=Fixture(Name(current,'c'),true);var legacy=Fixture(Name(current,'d'));
            var protect=Fixture(Name(current,'e'),true,true);var unknown=Fixture("manual");
            var newer=Fixture(Name(current+3,'f'));
            File.WriteAllText(Path.Combine(root,"active.txt"),Path.GetFileName(active));
            var outside=Path.Combine(root,"data.json");File.WriteAllText(outside,"fictional school data");
            if(UpdateRetention.Clean(root,active,new Version(0,1,current+2),-1)!=0||!Directory.Exists(clean))throw new Exception("retention OFF");
            int removed=UpdateRetention.Clean(root,active,new Version(0,1,current+2),1);
            if(removed!=2||Directory.Exists(clean)||Directory.Exists(legacy)||!Directory.Exists(keep)||!Directory.Exists(protect)||!Directory.Exists(unknown)||!Directory.Exists(newer)||!Directory.Exists(active)||File.ReadAllText(outside)!="fictional school data")throw new Exception("retention fixture");
        }
        finally{Directory.Delete(root,true);}
    }
    private static int VerifyReleasePackage(string[] args)
    {
        // Explicit offline diagnostic. No user store, network, pointer, or update folder access.
        try
        {
            if(args.Length!=5||Path.GetFileName(args[1])!=UpdatePackage.AssetName)throw new InvalidDataException("package arguments");
            var version=UpdatePackage.ParseTag(args[3])??throw new InvalidDataException("package tag");
            var expected=UpdatePackage.ParseChecksum(File.ReadAllText(args[2]));
            if(new FileInfo(args[1]).Length>200_000_000)throw new InvalidDataException("package too large");
            UpdatePackage.Verify(args[1],expected);UpdatePackage.Extract(args[1],args[4]);
            var info=System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(args[4],"KOMU-DESK.dll")).Version;
            if(info==null||info.Major!=version.Major||info.Minor!=version.Minor||info.Build!=version.Build||version!=UpdateInstall.Current)throw new InvalidDataException("package version");
            return 0;
        }
        catch{return 1;}
    }
    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Length>0&&args[0]=="--verify-update-package")return ValidationProfile.Isolated||ValidationProfile.WriteBuild?1:VerifyReleasePackage(args);
        bool smoke=args.Contains("--smoke");
        if(ValidationProfile.WriteBuild&&!ValidationProfile.Isolated&&!smoke){MessageBox.Show("このビルドは合成検査専用です。","KOMU DESK");return 2;}
        if(ValidationProfile.Isolated)
        {
            ValidationProfile.CheckIsolation();
            if(!smoke&&MessageBox.Show("検収専用の別プロファイルで起動します。普段の校務データを読み込みません。\n所有する専用の空カレンダー「KOMU DESK 検収用」を作成し、架空予定だけを入力してください。\n通常版のOAuthクライアント設定だけ再利用する場合があります。端末の利用許可を確認してください。","M20 検収専用",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes)return 2;
        }
        const string testOption="--test-profile=";
        if(!smoke&&args.FirstOrDefault(a=>a.StartsWith(testOption,StringComparison.Ordinal)) is string test)
            try{ValidationProfile.UseTestProfile(test[testOption.Length..]);}catch{MessageBox.Show("試験プロファイルの場所を確認してください。普段のデータとは別のフォルダーを絶対パスで指定します。","KOMU DESK");return 2;}
        bool ordinary=!ValidationProfile.Isolated&&!ValidationProfile.TestProfile;
        bool updating=args.Length>0&&args[0]=="--update-wait";
        try{if(ordinary){if(updating)UpdateInstall.WaitForOld(args);else if(UpdateInstall.Redirect(args))return 0;}}catch{MessageBox.Show("更新版の起動に失敗しました。旧版を起動してください。","KOMU DESK");return 1;}
        var instance=smoke?@"Local\KomuDesk.Smoke":ValidationProfile.TestProfile?@"Local\KomuDesk.TestProfile":ValidationProfile.Isolated?@"Local\KomuDesk.M20Validation":@"Local\KomuDesk.Desktop";
        using var mutex = new Mutex(true, instance, out bool first);
        if (!first) { if(!smoke&&SecondStart.Signal(instance))return 0; if(!smoke)MessageBox.Show("KOMU DESK は既に起動しています。", "KOMU DESK"); return 1; }
        using var shown=smoke?null:SecondStart.Listen(instance);
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            if(!smoke)
            {
                var guard=new FaultGuard(message=>MessageBox.Show(message,"KOMU DESK"),()=>app.Shutdown(1),()=>DateTime.UtcNow);
                app.DispatcherUnhandledException+=(_,e)=>{e.Handled=true;guard.Handle(e.Exception);};
            }
            DeskWindow.InstallFormStyles(app);
            bool demo = smoke || args.Contains("--demo");
            var location = Path.Combine(ValidationProfile.AppRoot,"data.json");
            var store = new LocalStore(location);
            // Dialogs before the main window must not end the application when they close.
            app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            var data = demo ? DemoData.Create(DateTime.Today) : StartupRecovery.Load(store,DateTime.Now);
            if(data==null)return 1;
            app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            var window=new DeskWindow(store,data,demo);
            if(smoke&&args.FirstOrDefault(a=>a.StartsWith("--at=",StringComparison.Ordinal)) is string at){var time=DateTime.Today.Add(SchoolData.ParseTime(at[5..]));window.Clock=()=>time;window.RefreshClock();}
            if(smoke&&args.Contains("--mini"))window.ToggleMini();
            if(smoke&&args.Contains("--menu-preview")){window.Width=600;window.Height=780;window.Content=window.BuildSettingsContent(_=>{},()=>{});}
            if(smoke&&args.Contains("--tray-preview")){window.CheckTrayResources();window.Width=530;window.Height=780;window.Content=window.BuildTraySettings(()=>{});}
            if(smoke&&args.Contains("--retention-test"))CheckRetention();
            if(smoke&&args.Contains("--recovery-test"))window.CheckRecovery();
            if(smoke&&args.Contains("--roster-test"))window.CheckRosterVault();
            if(smoke&&args.Contains("--attendance-preview")){window.CheckAttendanceVault();window.Width=1040;window.Height=720;window.Content=window.AttendancePreview();}
            if(smoke&&args.Contains("--exam-preview")){window.Width=1040;window.Height=720;window.Content=window.ExamPreview();}
            var pageArg=args.FirstOrDefault(a=>a.StartsWith("--page=",StringComparison.Ordinal));
            if(smoke&&pageArg!=null){window.Width=args.Contains("--narrow")?720:1040;window.Height=args.Contains("--narrow")?520:720;window.CheckUiGlyphs();var mode=args.FirstOrDefault(a=>a.StartsWith("--mode=",StringComparison.Ordinal));if(mode!=null)window.SetAgendaModeForSmoke(mode[7..]);window.Content=window.BuildManagementContent(pageArg[7..]);}
            if(smoke&&args.Contains("--event-form")){window.Width=470;window.Height=570;window.Content=window.BuildFormForSmoke(false);}
            if(smoke&&args.Contains("--task-form")){window.Width=470;window.Height=520;window.Content=window.BuildFormForSmoke(true);}
            if(smoke)
            {
                app.DispatcherUnhandledException+=(_,e)=>{WriteSmokeFailure(args,e.Exception);e.Handled=true;app.Shutdown(1);};
                window.Loaded+=(_,_)=>window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>
                {
                    try
                    {
                        window.UpdateLayout();
                        if(args.Contains("--ui3-interaction"))window.CheckUi3Interactions();
                        if(args.Contains("--form-interaction"))window.CheckFormInteractions();
                        if(args.Contains("--local-sync-test"))window.CheckLocalGoogleSyncUi();
                        if(args.Contains("--picker-interaction"))window.CheckCalendarPicker();
                        if(args.Contains("--search-interaction"))window.CheckGlobalSearch();
                        if(args.Contains("--ledger-interaction"))window.CheckLedgerAndWidget();
                        if(args.Contains("--update-interaction"))window.CheckInlineUpdatePage();
                        if(args.Contains("--desk-interaction")){window.CheckDeskReview();window.CheckDirectEditing(Array.IndexOf(args,"--smoke")+1<args.Length?args[Array.IndexOf(args,"--smoke")+1]:null);window.CheckLifetime(Array.IndexOf(args,"--smoke")+1<args.Length?args[Array.IndexOf(args,"--smoke")+1]:null);}
                        var picture=Array.IndexOf(args,"--smoke")+1<args.Length?args[Array.IndexOf(args,"--smoke")+1]:null;
                        if(args.Contains("--swap-interaction"))window.CheckSwapUi(picture);
                        if(args.Contains("--input-interaction"))window.CheckInputAndRoom(picture);
                        if(args.Contains("--m9-interaction"))window.CheckM9Visuals();
                        if(args.Contains("--m10-interaction"))window.CheckM10PracticalUi();
                        if(args.Contains("--m13-interaction"))window.CheckFocusUi(Array.IndexOf(args,"--smoke")+1<args.Length?args[Array.IndexOf(args,"--smoke")+1]:null);
                        if(args.Contains("--attendance-preview"))window.CheckAttendanceInteractions();
                        if(args.Contains("--exam-preview"))window.CheckExamInteractions();
                        if(args.Contains("--setup-interaction"))window.CheckSchoolSetupInteractions();
                        if(args.Contains("--master-interaction"))window.CheckSchoolMasterUi();
                        if(args.Contains("--academic-interaction"))window.CheckAcademicUi();
                        if(args.Contains("--generic-roster-test"))window.CheckGenericRosterUi();
                        if(!window.IsLoaded||window.ActualWidth<200||window.ActualHeight<150)throw new InvalidOperationException();
                        int i=Array.IndexOf(args,"--smoke");
                        if(i+1<args.Length)
                        {
                            var content=(FrameworkElement)window;
                            int width=(int)Math.Ceiling(content.ActualWidth),height=(int)Math.Ceiling(content.ActualHeight);
                            if(width<1||height<1)throw new InvalidOperationException();
                            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(content);
                            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            using var file=File.Create(args[i+1]);encoder.Save(file);
                        }
                        app.Shutdown(0);
                    }
                    catch(Exception ex){WriteSmokeFailure(args,ex);app.Shutdown(1);}
                }));
            }
            if(!demo&&ordinary)window.ContentRendered+=(_,_)=>{try{if(args.Contains("--no-update-redirect"))UpdateInstall.ClearPointer();else UpdateInstall.Activate();}catch{}};
            app.SessionEnding+=(_,e)=>{if(!window.EndSession())e.Cancel=true;};
            var listener=shown==null?null:ThreadPool.RegisterWaitForSingleObject(shown,(_,_)=>window.Dispatcher.BeginInvoke(window.BringFront),null,Timeout.Infinite,false);
            int result=app.Run(window);listener?.Unregister(null);
            if(!demo&&ordinary&&result==0&&window.SavedOnClose&&window.PendingUpdate==null&&!args.Contains("--no-update-redirect"))
            {
                try{UpdateRetention.Clean(UpdateInstall.Root,AppContext.BaseDirectory,UpdateInstall.Current,window.KeepPrevious);}catch{}
            }
            if(ordinary&&window.PendingUpdate!=null)UpdateInstall.Launch(window.PendingUpdate,Environment.ProcessId);
            return result;
        }
        catch (Exception ex)
        {
            if(smoke)WriteSmokeFailure(args,ex);else MessageBox.Show("起動できませんでした。データは上書きしていません。アプリを閉じ、再起動しても改善しない場合は保存データの状態を確認してください。", "KOMU DESK");
            return 1;
        }
    }
    private static void WriteSmokeFailure(string[] args,Exception ex)
    {
        try{int i=Array.IndexOf(args,"--smoke");if(i>=0&&i+1<args.Length)File.WriteAllText(args[i+1]+".error.txt",ex.ToString());}catch{}
    }
}
