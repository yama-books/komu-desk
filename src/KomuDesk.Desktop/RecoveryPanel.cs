using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private void GuardYearBoundary(SchoolData candidate)
    {
        if(candidate.YearFrom==data.YearFrom&&candidate.YearTo==data.YearTo)return;
        if(data.Actuals.Count>0||ReadRoster().Any(x=>x.Year==data.YearFrom||x.Year==candidate.YearFrom)||ReadAttendance().Any(x=>x.Key.Year==data.YearFrom||x.Key.Year==candidate.YearFrom)||ReadExams().Any(x=>x.Year==data.YearFrom||x.Year==candidate.YearFrom))
            throw new InvalidDataException("記録のある年度は「新年度を開始」から切り替えてください。通常の設定・JSON復元では変更できません。");
    }
    private void DisplayOptions()
    {
        var w=Dialog("表示設定",400,270);var p=new StackPanel{Margin=new Thickness(12)};
        var free=new CheckBox{Content="空き時間を表示",IsChecked=data.Display.ShowFree};
        var topmost=new CheckBox{Content="常に手前に表示",IsChecked=data.Display.Topmost};
        Add(p,Text("ウィジェット",20,true),free,topmost,Primary("save","保存",()=>{var d=data.Clone();d.Display.ShowFree=free.IsChecked==true;d.Display.Topmost=topmost.IsChecked==true;if(Commit(d)){Topmost=d.Display.Topmost;w.Close();}}));w.Content=PageScroll(p);w.ShowDialog();
    }
    private void NextYear()
    {
        if(demo){MessageBox.Show(management??this,"年度切替は通常起動時のみ利用できます。");return;}
        if(updateBusy||localGoogleBusy||privateRosterOpen)return;
        if(!ConfirmCalendarDraftClose())return;
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try
        {
            var w=Dialog("新年度を開始",610,650);var flow=new GuidedFlow("新年度を開始","旧年度は保全し、自動進級は行いません。",("新年度の期間を指定","現在の年度と重ならない期間を選びます。"),("引き継ぐ内容を確認","新年度で維持するものと新規設定するものを確認します。"),("保全して開始","旧年度を保全した後、新年度に切り替えます。"));var p=new StackPanel();
            var start=SchoolData.ParseDate(data.YearTo).AddDays(1);var from=new DatePicker{SelectedDate=start};var to=new DatePicker{SelectedDate=start.AddYears(1).AddDays(-1)};
            var note=Text("",12,false,Muted);
            Add(p,Text("現在の年度 "+data.YearFrom+" ～ "+data.YearTo,14,true));
            Field(p,"新年度開始",from);Field(p,"新年度終了",to);flow.Put(flow.First,p);
            var summary=Text("",14,true);flow.Put(flow.Second,summary,Text("維持：学年・組・科目・担当授業・時程・一般予定・タスク",13),Text("新規設定：時間割・学期・授業実績",13),Text("旧年度に保持：名列・出欠・考査記録。自動進級はしません。",13,false,Muted));
            var apply=ImportAction("旧年度を保全して開始",()=>{
                try{
                    if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime b)throw new InvalidDataException();
                    var next=YearTransition.Next(data,a,b);
                    // Validate all vaults first and avoid entering a year with pre-existing records.
                    var roster=ReadRoster();var attendance=ReadAttendance();var exams=ReadExams();
                    if(roster.Any(x=>x.Year==next.YearFrom)||attendance.Any(x=>x.Key.Year==next.YearFrom)||exams.Any(x=>x.Year==next.YearFrom)){note.Text="指定年度の記録が既に存在します。上書き防止のため中止しました。";return;}
                    if(MessageBox.Show(w,"新年度の時間割・学期を空にして開始します。旧年度記録は保全します。よろしいですか？","年度切替",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    var dir=Path.GetDirectoryName(RosterVault.PathName)!;PrivateVaultLocation.VerifyDirectory(dir);
                    PrivateRecovery.Archive(data,dir);
                    // Explicit year migration only. Old year is archived before the single ordinary-store replacement.
                    store.Save(next);data=next;RefreshAutomaticAcademicContext();countFrom=countTo=null;lessonGroupFilter="";rosterClassFilter="";day=agendaDate=a.Date;agendaFrom=a.Date;agendaTo=a.Date.AddDays(30);Render();w.Close();
                }catch{note.Text="年度切替を完了できませんでした。元年度の記録を確認してください。作成済みの保全ファイルは残します。";}
            });var actions=new WrapPanel();Add(actions,apply,ImportAction("取消",w.Close,false));flow.Put(flow.Third,actions,note);
            void Preview(){try{if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime b)throw new InvalidDataException();var next=YearTransition.Next(data,a,b);summary.Text=next.YearFrom+" ～ "+next.YearTo;apply.IsEnabled=true;flow.Stage(2);}catch{summary.Text="現在の年度より後の期間を指定してください。";apply.IsEnabled=false;flow.Stage(1);}note.Text="";}
            from.SelectedDateChanged+=(_,_)=>Preview();to.SelectedDateChanged+=(_,_)=>Preview();Preview();w.Content=flow.View();w.ShowDialog();
        }finally{privateRosterOpen=previous;}
    }
    private void YearHistory()
    {
        if(updateBusy||localGoogleBusy||privateRosterOpen)return;
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try
        {
            var w=Dialog("過年度の記録",960,730);var p=new DockPanel{Margin=new Thickness(12)};var top=new StackPanel();
            Add(top,Text("過年度の記録（閲覧専用）",20,true),Text("旧年度の実績・名列・記録済み出欠を確認します。修正や正式な欠席換算は行いません。考査は考査管理で確認できます。",12,false,Muted));
            var files=demo?Array.Empty<string>():Directory.GetFiles(Path.GetDirectoryName(RosterVault.PathName)!,"year-*.bin").OrderByDescending(x=>x).ToArray();
            var picker=new ComboBox{ItemsSource=files.Select(Path.GetFileName).ToArray(),SelectedIndex=files.Length>0?0:-1};
            var summary=Text("",12,false,Muted);Add(top,picker,summary);DockPanel.SetDock(top,Dock.Top);p.Children.Add(top);
            DataGrid Make(params (string Header,string Key)[] cols){var g=Table();g.IsReadOnly=true;g.ClipboardCopyMode=DataGridClipboardCopyMode.None;g.EnableRowVirtualization=true;foreach(var (h,k) in cols)g.Columns.Add(Col(h,k));return g;}
            var actual=Make(("日付","Date"),("時限","Period"),("担当授業","Group"),("実施","Held"),("メモ","Note"));
            var rosterGrid=Make(("学年・組","Class"),("番号","Number"),("氏名","Name"),("在籍開始","From"),("在籍終了","To"));
            var attendance=Make(("日付","Date"),("時限","Period"),("担当授業","Group"),("番号","Number"),("氏名","Name"),("状態","Status"));
            var tabs=new TabControl();tabs.Items.Add(new TabItem{Header="授業実績",Content=actual});tabs.Items.Add(new TabItem{Header="生徒名列",Content=rosterGrid});tabs.Items.Add(new TabItem{Header="出欠記録",Content=attendance});
            void Load()
            {
                actual.ItemsSource=rosterGrid.ItemsSource=attendance.ItemsSource=null;
                try{
                    if(picker.SelectedIndex<0){summary.Text="保全済みの年度はありません。";return;}
                    var d=PrivateRecovery.ReadYear(files[picker.SelectedIndex]);var roster=ReadRoster().Where(x=>x.Year==d.YearFrom).ToArray();var byId=roster.ToDictionary(x=>x.Id);
                    string ClassName(string id){var c=d.Classes.Find(x=>x.Id==id);return c==null?"未登録組":(d.Grades.Find(x=>x.Id==c.GradeId)?.Name??"")+" "+c.Name;}
                    actual.ItemsSource=d.Actuals.OrderBy(x=>x.Date).ThenBy(x=>x.Period).Select(x=>new{x.Date,x.Period,Group=d.GroupName(x.GroupId),Held=x.Held?"実施":"未実施",x.Note}).ToArray();
                    rosterGrid.ItemsSource=roster.OrderBy(x=>ClassName(x.ClassId)).ThenBy(x=>x.Number).Select(x=>new{Class=ClassName(x.ClassId),x.Number,x.Name,From=x.EnrolledFrom??x.Year,To=x.EnrolledTo??""}).ToArray();
                    var records=ReadAttendance().Where(x=>x.Key.Year==d.YearFrom).OrderBy(x=>x.Key.Date).ThenBy(x=>x.Key.Period).ThenBy(x=>x.Key.GroupId).ToArray();
                    var labels=new[]{"出席","欠席","特殊欠席","遅刻","早退"};
                    attendance.ItemsSource=records.SelectMany(x=>x.Entries.Select(e=>new{Date=x.Key.Date,Period=x.Key.Period,Group=d.GroupName(x.Key.GroupId),Number=byId.TryGetValue(e.StudentId,out var student)?student.Number:0,Name=student?.Name??"名列参照不可",Status=labels[e.Code]})).ToArray();
                    summary.Text=d.YearFrom+" ～ "+d.YearTo+" · 確定実績 "+d.Actuals.Count+"件 / 名列 "+roster.Length+"件 / 出欠実施単位 "+records.Length+"件";
                }catch{actual.ItemsSource=rosterGrid.ItemsSource=attendance.ItemsSource=null;summary.Text="保全ファイルまたは個人データを読み込めません。";}
            }
            picker.SelectionChanged+=(_,_)=>Load();Load();p.Children.Add(tabs);w.Content=p;w.ShowDialog();
                }catch{MessageBox.Show(management??this,"過年度の記録を読み込めません。既存記録は変更していません。");}finally{privateRosterOpen=previous;}
    }
    private void PrivateDataRecovery()
    {
        if(demo){MessageBox.Show(management??this,"通常起動時に利用できます。");return;}
        if(updateBusy||localGoogleBusy||privateRosterOpen)return;
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try
        {
            var w=Dialog("暗号化データの保全・復元",560,510);var p=new StackPanel{Margin=new Thickness(12)};
            var type=new ComboBox{ItemsSource=new[]{"生徒名列","授業出欠","考査出欠"},SelectedIndex=0};
            var note=Text("",12,false,Muted);Action? showResult=null;
            string Target()=>type.SelectedIndex switch{0=>RosterVault.PathName,1=>AttendanceVault.PathName,_=>ExamVault.PathName};
            void Validate(string path,bool cross)
            {
                switch(type.SelectedIndex)
                {
                    case 0:
                        var roster=RosterVault.Load(path);
                        if(cross){var ids=roster.Select(x=>x.Id).ToHashSet();if(ReadAttendance().Any(s=>s.Entries.Any(e=>!ids.Contains(e.StudentId))||s.ConfirmedStudentIds?.Any(id=>!ids.Contains(id))==true))throw new InvalidDataException("既存出欠と名列の対応が失われます。");}
                        break;
                    case 1:
                        var records=AttendanceVault.Load(path);
                        if(cross){var ids=ReadRoster().Select(x=>x.Id).ToHashSet();if(records.Any(s=>s.Entries.Any(e=>!ids.Contains(e.StudentId))||s.ConfirmedStudentIds?.Any(id=>!ids.Contains(id))==true))throw new InvalidDataException("対応する名列が不足しています。");}
                        break;
                    default:_=ExamVault.Load(path);break;
                }
            }
            void BackupPrivate()
            {
                try{var target=Target();if(!File.Exists(target)){note.Text="保存済みデータがありません。";return;}
                    var dlg=new SaveFileDialog{Filter="暗号化保全ファイル (*.bin)|*.bin",FileName=Path.GetFileNameWithoutExtension(target)+"-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".bin",OverwritePrompt=false};
                    if(dlg.ShowDialog(w)!=true)return;PrivateRecovery.CheckExternal(dlg.FileName,PrivateVaultLocation.AppRoot);
                    PrivateRecovery.Backup(target,dlg.FileName,path=>Validate(path,false));note.Text="暗号化したまま保全し、読み戻しを確認しました。";showResult?.Invoke();
                }catch{note.Text="保全に失敗しました。元ファイルは変更していません。";showResult?.Invoke();}
            }
            void RestorePrivate(bool previousFile)
            {
                try{
                    var target=Target();string source;
                    if(previousFile){source=target+".previous";if(!File.Exists(source)){note.Text="直前の保存版がありません。";return;}}
                    else{var dlg=new OpenFileDialog{Filter="暗号化保全ファイル (*.bin)|*.bin",CheckFileExists=true,Multiselect=false};if(dlg.ShowDialog(w)!=true)return;source=dlg.FileName;PrivateRecovery.CheckExternal(source,PrivateVaultLocation.AppRoot);}
                    Validate(PrivateRecovery.LocalFile(source),true);
                    if(MessageBox.Show(w,"選択した種類の全年度記録を置き換えます。現在の暗号化ファイルは別名で保全します。他の種類のデータは変更しません。よろしいですか？","復元確認",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    PrivateRecovery.Restore(source,target,path=>Validate(path,true));RefreshAutomaticAcademicContext();note.Text="復元しました。元のファイルは別名で保持しています。";showResult?.Invoke();
                }catch{note.Text="復元できません。同じWindowsユーザーで作成した正常なファイルと、名列・出欠の対応を確認してください。";showResult?.Invoke();}
            }
            var flow=new GuidedFlow("暗号化データの保全・復元","同じWindowsユーザーでの復旧専用です。通常のJSONには含まれず、PC間移行には対応しません。",("対象を選ぶ","生徒名列・授業出欠・考査出欠を1種類ずつ操作します。"),("保全または復元を選ぶ","保全は元を変更しません。復元は選択した種類の全年度記録を置き換えます。"),("結果を確認する","復元は整合性検査と最終確認の後に実行します。"));
            flow.Put(flow.First,type);var alternatives=new StackPanel();Add(alternatives,Text("保全する",14,true),ImportAction("暗号化バックアップ",BackupPrivate),Text("同期フォルダへの保存は避けてください。",12,false,Muted),Rule(),Text("復元する",14,true),ImportAction("バックアップから復元",()=>RestorePrivate(false),false),ImportAction("直前の保存版から復元",()=>RestorePrivate(true),false));flow.Put(flow.Second,alternatives);flow.Put(flow.Third,note);note.Text="操作結果はここに表示されます。";flow.Stage(2);showResult=()=>flow.Stage(3);type.SelectionChanged+=(_,_)=>{flow.Stage(2);note.Text="操作結果はここに表示されます。";};w.Content=flow.View();w.ShowDialog();
        }finally{privateRosterOpen=previous;}
    }
    internal void CheckRecovery()
    {
        if(!demo)throw new InvalidOperationException();
        var dir=Path.Combine(Path.GetTempPath(),"komu-recovery-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            var old=data.Clone();var archive=PrivateRecovery.Archive(old,dir);
            if(System.Text.Json.JsonSerializer.Serialize(PrivateRecovery.ReadYear(archive))!=System.Text.Json.JsonSerializer.Serialize(old))throw new Exception("year archive readback");
            var path=Path.Combine(dir,"exam-attendance.bin");var backup=Path.Combine(dir,"backup.bin");
            ExamVault.Save(path,new());PrivateRecovery.Backup(path,backup,p=>{_=ExamVault.Load(p);});
            var bytes=new byte[]{1,2,3};File.WriteAllBytes(path,bytes);
            var preserved=PrivateRecovery.Restore(backup,path,p=>{_=ExamVault.Load(p);});
            if(preserved==null||!File.ReadAllBytes(preserved).SequenceEqual(bytes)||ExamVault.Load(path).Count!=0)throw new Exception("recovery preserved corrupt bytes");
            File.WriteAllBytes(backup,bytes);var before=File.ReadAllBytes(path);bool rejected=false;
            try{PrivateRecovery.Restore(backup,path,p=>{_=ExamVault.Load(p);});}catch{rejected=true;}
            if(!rejected||!File.ReadAllBytes(path).SequenceEqual(before))throw new Exception("invalid recovery changed target");
        }finally{Directory.Delete(dir,true);}
    }
}
