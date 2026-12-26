using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private List<ExamSession> demoExams=new();
    private sealed record ExamChoice(string Id,string Label);
    private sealed record ExamRow(int Number,string Name,string Status,string Output);
    private List<ExamSession> ReadExams()=>demo?demoExams.ToList():ExamVault.Load(ExamVault.PathName);
    private void SaveExams(List<ExamSession> next){ExamAttendance.Validate(next);if(demo)demoExams=next;else ExamVault.Save(ExamVault.PathName,next);}
    private void OpenExamAttendance()
    {
        if(updateBusy||localGoogleBusy){MessageBox.Show(Front(),"通信終了後に考査出欠を開いてください。");return;}
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try{var w=Dialog("考査出欠",1100,760,false);w.Content=BuildExamAttendance(w,ReadExams(),ReadRoster());w.ShowDialog();}
        catch{MessageBox.Show(Front(),"考査出欠を開けません。既存記録は上書きしていません。");}
        finally{privateRosterOpen=previous;}
    }
    private FrameworkElement BuildExamAttendance(Window owner,List<ExamSession> saved,List<RosterStudent> roster)
    {
        var root=new DockPanel{Margin=new Thickness(12)};var top=new StackPanel();var footer=new StackPanel();
        var sessions=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=320};
        AutomationProperties.SetName(sessions,"考査実施単位");
        var search=new TextBox{MinHeight=32,MinWidth=240,MaxWidth=500,HorizontalAlignment=HorizontalAlignment.Left};
        AutomationProperties.SetName(search,"考査欠席者検索");
        var candidates=new ListBox{MaxHeight=115,DisplayMemberPath="Label",Visibility=Visibility.Collapsed};
        AutomationProperties.SetName(candidates,"考査検索候補");
        var summary=Text("",13,true);var note=Text("",12,false,Muted);
        var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Single;grid.ClipboardCopyMode=DataGridClipboardCopyMode.None;grid.EnableRowVirtualization=true;
        AutomationProperties.SetName(grid,"考査名列表");
        foreach(var (h,k) in new[]{("番号","Number"),("氏名","Name"),("状態","Status"),("欠席欄","Output")})grid.Columns.Add(Col(h,k));
        ExamSession? current=null,undo=null;ExamSeat[] matches=Array.Empty<ExamSeat>();bool refreshing=false,composing=false;
        string Label(ExamSession s)=>s.Date+" "+s.Period+"限 · "+s.Title+" · "+s.Grade+" "+s.ClassName+" "+s.Subject;
        void List(string? id)
        {
            refreshing=true;try{sessions.ItemsSource=saved.OrderByDescending(s=>s.Date).ThenBy(s=>s.Period).Select(s=>new ExamChoice(s.Id,Label(s))).ToArray();sessions.SelectedValue=id;}finally{refreshing=false;}
            current=saved.SingleOrDefault(s=>s.Id==id);undo=null;search.Clear();Refresh();
        }
        static string Status(ExamSeat x)=>x.Status switch{ExamStatus.Unknown=>"未確認",ExamStatus.Present=>"出席",ExamStatus.Absent=>"欠席",ExamStatus.Vacant=>"欠番",_=>"対象外・"+x.Reason};
        void Find()
        {
            matches=current==null?Array.Empty<ExamSeat>():ExamAttendance.Search(current,search.Text);
            candidates.ItemsSource=matches.Select(x=>new ExamChoice(x.Number.ToString(),x.Number+"番  "+x.Name+"  "+Status(x))).ToArray();
            candidates.SelectedIndex=-1;candidates.Visibility=matches.Length>0?Visibility.Visible:Visibility.Collapsed;
        }
        Button? confirm=null,export=null;
        void Refresh()
        {
            var rows=current?.Seats??Array.Empty<ExamSeat>();
            grid.ItemsSource=rows.OrderBy(x=>x.Number).Select(x=>new ExamRow(x.Number,x.Name,Status(x),x.Status==ExamStatus.Unknown?"?":x.Status==ExamStatus.Present?"":"1")).ToArray();
            summary.Text=current==null?"考査を作成または選択してください。":(current.Confirmed?"確認済み":"未確定")+$" · 出席 {rows.Count(x=>x.Status==ExamStatus.Present)} / 欠席 {rows.Count(x=>x.Status==ExamStatus.Absent)} / 欠番・対象外 {rows.Count(x=>x.Status is ExamStatus.Vacant or ExamStatus.Exempt)} / 未確認 {rows.Count(x=>x.Status==ExamStatus.Unknown)}";
            search.IsEnabled=current!=null;if(confirm!=null)confirm.IsEnabled=current!=null&&!current.Confirmed;if(export!=null)export.IsEnabled=current?.Confirmed==true;Find();
        }
        bool Persist(ExamSession next,bool remember=true)
        {
            try{var list=saved.Where(x=>x.Id!=next.Id).Append(next).ToList();SaveExams(list);if(remember)undo=current;saved=list;current=next;Refresh();note.Text="保存しました。";return true;}
            catch{note.Text="保存できません。確定済みの記録は変更していません。";return false;}
        }
        void Change(Func<ExamSession,ExamSession> action)
        {
            if(current==null)return;try{Persist(action(current));}catch{note.Text="対象の番号・状態を確認してください。";}
        }
        void Create()
        {
            var w=Dialog("考査を登録",490,520);w.Owner=owner;var p=new StackPanel{Margin=new Thickness(12)};
            var title=new TextBox{Text="期末考査"};var date=new DatePicker{SelectedDate=DateTime.Today};var period=new ComboBox{ItemsSource=Enumerable.Range(1,20).ToArray(),SelectedItem=2};
            var group=new ComboBox{ItemsSource=GroupChoices(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=ValidLessonGroup()};
            Field(p,"考査名",title);Field(p,"実施日",date);Field(p,"時限",period);Field(p,"担当授業（クラス・科目）",group);
            Add(p,Text("当日の在籍名列を固定します。未登録番号を自動で欠番にせず、名列の不足は登録前に確認してください。",12,false,Muted));
            var error=Text("",12,false,Muted);
            var done=ProtectFields(w);
            void Register(){
                try{
                    if(date.SelectedDate is not DateTime d||period.SelectedItem is not int n||group.SelectedValue is not string gid)throw new InvalidDataException();
                    if(saved.Any(s=>s.Year==data.YearFrom&&s.Date==SchoolData.Iso(d)&&s.Period==n&&s.GroupId==gid)){error.Text="同じ日・時限・担当授業の考査が既にあります。";return;}
                    var next=ExamAttendance.Create(data,roster,title.Text,d,n,gid);
                    if(MessageBox.Show(w,$"{next.Grade} {next.ClassName} {next.Subject} · 在籍名列 {next.Seats.Length}件を固定します。名列の不足がないことを確認しましたか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    if(Persist(next)){List(next.Id);done();}else error.Text="保存できません。";
                }catch{error.Text="考査の対象・年度・名列を確認してください。";}
            }
            SubmitOnEnter(p,Register,title);Add(p,Primary("add","名列を確認して登録",Register),error);w.Content=PageScroll(p);w.ShowDialog();
        }
        void Register()
        {
            if(current==null||composing)return;
            var x=candidates.SelectedIndex>=0&&candidates.SelectedIndex<matches.Length?matches[candidates.SelectedIndex]:matches.Length==1?matches[0]:null;
            if(x==null){note.Text="候補を一人選択してください。";return;}
            try{var next=ExamAttendance.MarkAbsent(current,x.Number);if(ReferenceEquals(next,current)){note.Text="欠席登録済みです。";search.Clear();search.Focus();return;}if(Persist(next)){search.Clear();search.Focus();}}
            catch{note.Text="欠番・対象外は変更しません。状態を修正してください。";}
        }
        void Undo(){if(undo==null||current==null||undo.Id!=current.Id)return;var before=undo;if(Persist(before,false)){undo=null;note.Text="直前の変更を取り消しました。";}}
        void StatusEdit()
        {
            if(current==null||grid.SelectedItem is not ExamRow row)return;
            var x=current.Seats.Single(s=>s.Number==row.Number);
            if(x.Status==ExamStatus.Vacant){if(MessageBox.Show(owner,"明示登録した欠番を取り消しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)Change(s=>ExamAttendance.RemoveVacant(s,x.Number));return;}
            var w=Dialog("状態を修正",380,370);w.Owner=owner;var p=new StackPanel{Margin=new Thickness(12)};
            var state=new ComboBox{ItemsSource=new[]{"未確認","出席","欠席","対象外（留学等）"},SelectedIndex=(int)x.Status};var reason=new TextBox{Text=x.Reason};var error=Text("",12,false,Muted);
            Add(p,Text(x.Number+"番 "+x.Name,16,true));Field(p,"状態",state);Field(p,"対象外の理由",reason);
            var done=ProtectFields(w);void Save(){try{if(current!=null&&Persist(ExamAttendance.Set(current,x.Number,(ExamStatus)state.SelectedIndex,reason.Text)))done();else error.Text="保存できません。";}catch{error.Text="対象外には理由が必要です。";}}
            SubmitOnEnter(p,Save,state);Add(p,Primary("save","保存",Save),error);w.Content=PageScroll(p);w.ShowDialog();
        }
        void Vacant()
        {
            if(current==null)return;var w=Dialog("欠番を追加",350,260);w.Owner=owner;var p=new StackPanel{Margin=new Thickness(12)};var number=new TextBox();var error=Text("",12,false,Muted);
            Field(p,"確認済みの欠番番号",number);void Save(){try{if(Agenda.ReadNumber(number.Text) is not int n||current==null)throw new InvalidDataException();if(Persist(ExamAttendance.AddVacant(current,n)))w.Close();else error.Text="保存できません。";}catch{error.Text="未使用の出席番号を指定してください。";}}
            SubmitOnEnter(p,Save,number);Add(p,Primary("add","欠番を登録",Save),error);w.Content=PageScroll(p);w.ShowDialog();
        }
        void Confirm()
        {
            if(current==null)return;var count=current.Seats.Count(x=>x.Status==ExamStatus.Unknown);
            if(MessageBox.Show(owner,$"未確認 {count}人を出席として確定します。欠番・留学等の対象外と名列範囲を確認しましたか？","考査出欠確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)Change(ExamAttendance.Confirm);
        }
        void Reuse()
        {
            if(current==null||current.Confirmed)return;
            var sources=saved.Where(x=>x.Id!=current.Id&&x.Confirmed&&x.Year==current.Year&&x.Grade==current.Grade&&x.ClassName==current.ClassName&&x.Seats.Any(z=>z.Status is ExamStatus.Exempt or ExamStatus.Vacant)).OrderByDescending(x=>x.Date).ToArray();
            var w=Dialog("欠番・対象外の引継ぎ",580,520,false);w.Owner=owner;var flow=new GuidedFlow("欠番・対象外の引継ぎ","欠席は引き継ぎません。",("参照する考査を選ぶ","同じ年度・学年・クラスの確認済み考査を選択します。"),("変更内容を確認","今回も該当する欠番・対象外か確認してください。"),("確認して引き継ぐ","番号・生徒ID・入力済み状態の競合がある場合は変更しません。"));
            var source=new ComboBox{ItemsSource=sources.Select(x=>new ExamChoice(x.Id,Label(x))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=sources.Length>0?0:-1};var error=Text("",12,false,Muted);
            flow.Put(flow.First,source);var preview=Text("",13,true);flow.Put(flow.Second,preview);
            var apply=ImportAction("確認して引き継ぐ",()=>{try{if(current==null||source.SelectedValue is not string id)throw new InvalidDataException();var next=ExamAttendance.ReuseExceptions(current,sources.Single(x=>x.Id==id));if(MessageBox.Show(w,"選択した考査の欠番・対象外を引き継ぎますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes&&Persist(next))w.Close();}catch{error.Text="欠番・対象外が現在の名列と一致しません。変更していません。";}});
            void Preview(){try{if(current==null||source.SelectedValue is not string id)throw new InvalidDataException();var next=ExamAttendance.ReuseExceptions(current,sources.Single(x=>x.Id==id));var changed=next.Seats.Where(s=>s.Status is ExamStatus.Vacant or ExamStatus.Exempt).Where(s=>!current.Seats.Any(t=>t.Number==s.Number&&t.Status==s.Status&&t.Reason==s.Reason)).ToArray();preview.Text=changed.Length==0?"新たに引き継ぐ項目はありません。":string.Join("\n",changed.Select(s=>s.Number+"番："+(s.Status==ExamStatus.Vacant?"欠番":"対象外")));apply.IsEnabled=changed.Length>0;flow.Stage(2);}catch{preview.Text="参照先または現在の名列を確認してください。競合時は変更しません。";apply.IsEnabled=false;flow.Stage(1);}error.Text="";}
            var actions=new WrapPanel();Add(actions,apply,ImportAction("キャンセル",w.Close,false));flow.Put(flow.Third,actions,error);source.SelectionChanged+=(_,_)=>Preview();Preview();w.Content=flow.View();w.ShowDialog();
        }
        void RenameOrDiscard()
        {
            if(current==null)return;
            var w=Dialog("考査情報の修正",480,320);w.Owner=owner;var p=new StackPanel{Margin=new Thickness(12)};var title=new TextBox{Text=current.Title};var error=Text("",12,false,Muted);
            Field(p,"考査名",title);Add(p,Text("日付・時限・担当授業の修正は、まだ一切入力していない考査に限り、登録を取り消して作り直します。記録済み考査は削除しません。",12,false,Muted));
            var discard=Tool("trash","未入力考査の登録取消",()=>{
                try{if(current==null||!ExamAttendance.CanDiscard(current))return;if(MessageBox.Show(w,"未入力の考査を取り消しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;var list=saved.Where(x=>x.Id!=current.Id).ToList();SaveExams(list);saved=list;List(saved.OrderByDescending(x=>x.Date).FirstOrDefault()?.Id);w.Close();}catch{error.Text="取り消しに失敗しました。";}
            });discard.IsEnabled=ExamAttendance.CanDiscard(current);
            var done=ProtectFields(w);void Save(){try{if(current!=null&&Persist(ExamAttendance.Rename(current,title.Text))){List(current.Id);done();}}catch{error.Text="考査名を確認してください。";}}
            SubmitOnEnter(p,Save,title);Add(p,Primary("save","考査名を保存",Save),discard,error);w.Content=PageScroll(p);w.ShowDialog();
        }
        void Export()
        {
            if(current?.Confirmed!=true)return;var selected=current;
            var w=Dialog("採点ナビ向け名列出力（仮形式）",650,620,false);w.Owner=owner;var flow=new GuidedFlow("採点ナビ向け名列出力（仮形式）","正式な採点ナビ取込仕様は未照合です。",("出力対象を選ぶ","確認済みのクラスを選び、年・組の表記を指定します。"),("出力内容を確認する","出力する件数と項目を確認します。"),("保存またはコピー","許可されたローカル保存先、または採点ナビへの貼り付けを選びます。"));var p=new StackPanel();
            var eligible=saved.Where(x=>x.Confirmed&&x.Year==selected.Year&&x.Date==selected.Date&&x.Period==selected.Period&&x.Title==selected.Title&&x.Subject==selected.Subject&&x.Grade==selected.Grade).OrderBy(x=>x.ClassName).ToArray();
            var options=new List<(ExamSession Session,CheckBox Use,TextBox Grade,TextBox Class)>();
            Add(p,Text("同じ実施日・時限・考査名・科目・学年のクラスをまとめられます。",12,false,Muted));
            foreach(var item in eligible)
            {
                var use=new CheckBox{Content=item.ClassName,IsChecked=item.Id==selected.Id,MinWidth=110};var grade=new TextBox{Text=item.Grade,MinWidth=110};var cls=new TextBox{Text=item.ClassName,MinWidth=90};
                var row=new WrapPanel();Add(row,use,Text("年"),grade,Text("組"),cls);p.Children.Add(row);options.Add((item,use,grade,cls));
            }
            flow.Put(flow.First,p);var review=Text("",14,true);flow.Put(flow.Second,review,Text("年・組・番号・氏名・欠席。欠席／欠番／対象外は1、出席は空欄です。",12,false,Muted),Text("氏名を含む非暗号化Excelです。同期フォルダへの保存は避けてください。",12,false,Muted));
            var error=Text("",12,false,Muted);
            ReportTable Output()=>ExamAttendance.BatchExport(options.Where(x=>x.Use.IsChecked==true).Select(x=>(x.Session,x.Grade.Text,x.Class.Text)).ToArray());
            var saveOutput=ImportAction("Excelに保存",()=>{
                try{
                    var table=Output();var dlg=new SaveFileDialog{Filter="Excel (*.xlsx)|*.xlsx",FileName="exam-roster-"+selected.Date+".xlsx",OverwritePrompt=false};
                    if(dlg.ShowDialog(w)!=true)return;PrivateRecovery.CheckExternal(dlg.FileName,PrivateVaultLocation.AppRoot);LessonReports.WriteXlsx(dlg.FileName,new[]{table});note.Text="Excelを保存しました。";w.Close();
                }catch{error.Text="対象・年組の重複・新規ローカルxlsx保存先を確認してください。";}
            });var copyOutput=ImportAction("貼り付け用にコピー",()=>{
                try{
                    var value=ExamAttendance.ToTsv(Output());
                    if(MessageBox.Show(w,"氏名をOSのクリップボードへコピーします。クリップボード履歴・端末間同期が無効であることを確認し、許可された採点ナビだけに貼り付けてください。続けますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    Clipboard.SetText(value);note.Text="コピーしました。貼り付け後にクリップボードを消去してください。";w.Close();
                }catch{error.Text="対象・年組表記・クリップボードを確認してください。数式として扱われる文字列はコピーできません。";}
            },false);
            void Review(){try{var table=Output();review.Text=options.Count(x=>x.Use.IsChecked==true)+"クラス / "+table.Rows.Count+"行";saveOutput.IsEnabled=copyOutput.IsEnabled=table.Rows.Count>0;flow.Stage(2);}catch{review.Text="対象・年組表記を確認してください。";saveOutput.IsEnabled=copyOutput.IsEnabled=false;flow.Stage(1);}}
            foreach(var option in options){option.Use.Click+=(_,_)=>Review();option.Grade.TextChanged+=(_,_)=>Review();option.Class.TextChanged+=(_,_)=>Review();}
            var outputActions=new WrapPanel();Add(outputActions,saveOutput,copyOutput,ImportAction("閉じる",w.Close,false));flow.Put(flow.Third,outputActions,error);Review();w.Content=flow.View();w.ShowDialog();
        }
        sessions.SelectionChanged+=(_,_)=>{if(!refreshing){current=saved.SingleOrDefault(s=>s.Id==(sessions.SelectedValue as string));undo=null;search.Clear();Refresh();}};
        TextCompositionManager.AddPreviewTextInputStartHandler(search,(_,_)=>composing=true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(search,(_,_)=>composing=true);
        TextCompositionManager.AddPreviewTextInputHandler(search,(_,_)=>composing=false);
        search.LostKeyboardFocus+=(_,_)=>composing=false;search.TextChanged+=(_,_)=>Find();
        candidates.PreviewMouseLeftButtonUp+=(_,_)=>search.Focus();
        search.PreviewKeyDown+=(_,e)=>{
            if(composing||e.Key==Key.ImeProcessed||e.Key==Key.DeadCharProcessed||e.Key==Key.System||Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key==Key.Enter){Register();e.Handled=true;}
            else if(e.Key==Key.Escape){search.Clear();e.Handled=true;}
            else if(e.Key is Key.Up or Key.Down&&matches.Length>0){candidates.SelectedIndex=Math.Clamp(candidates.SelectedIndex+(e.Key==Key.Down?1:-1),0,matches.Length-1);candidates.ScrollIntoView(candidates.SelectedItem);e.Handled=true;}
        };
        root.PreviewKeyDown+=(_,e)=>{if(composing||Keyboard.Modifiers!=ModifierKeys.Control)return;if(e.Key==Key.Z){Undo();e.Handled=true;}else if(e.Key==Key.F){search.Focus();e.Handled=true;}};
        var bar=new WrapPanel();Add(bar,sessions,Tool("add","考査を登録",Create));
        var searchBar=new WrapPanel();Add(searchBar,search,Tool("check","欠席を登録",Register));
        Add(top,Text("考査出欠",24,true),bar,summary,Text("欠席者検索（漢字・かな・番号／↑↓で選択、Enterで登録）",12,false,Muted),searchBar,candidates);
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        confirm=Primary("check","出欠確認完了",Confirm);export=Tool("spreadsheet","採点ナビ向けExcel出力",Export);
        var actions=new WrapPanel();Add(actions,confirm,export,Tool("edit","状態を修正",StatusEdit),Btn("元に戻す",Undo),Tool("close","閉じる",owner.Close));
        var details=new WrapPanel();Add(details,Tool("add","欠番を追加",Vacant),Tool("spreadsheet","欠番・対象外を引き継ぐ",Reuse),Tool("edit","考査情報を修正",RenameOrDiscard));
        Add(footer,note,actions,new Expander{Header="詳細・欠番",Content=details});DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(grid);
        List(saved.OrderByDescending(s=>s.Date).FirstOrDefault()?.Id);return root;
    }
    internal FrameworkElement ExamPreview()
    {
        if(!demo)throw new InvalidOperationException();var g=data.Groups.First();
        var roster=new List<RosterStudent>{new(Guid.NewGuid().ToString("N"),data.YearFrom,g.ClassId,1,"架空 花","カクウ","ハナ",""),new(Guid.NewGuid().ToString("N"),data.YearFrom,g.ClassId,2,"架空 葵","カクウ","アオイ","")};
        var s=ExamAttendance.Create(data,roster,"架空考査",SchoolData.ParseDate(data.YearFrom),2,g.Id);
        s=ExamAttendance.AddVacant(s,3);demoExams=new(){s};return BuildExamAttendance(this,demoExams,roster);
    }
    internal void CheckExamInteractions()
    {
        if(!demo)throw new InvalidOperationException();
        IEnumerable<DependencyObject> Walk(DependencyObject n){yield return n;for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)foreach(var c in Walk(VisualTreeHelper.GetChild(n,i)))yield return c;}
        T Find<T>(string name)where T:FrameworkElement=>Walk(this).OfType<T>().Single(x=>AutomationProperties.GetName(x)==name);
        var q=Find<TextBox>("考査欠席者検索");var c=Find<ListBox>("考査検索候補");
        void Press(Key k){q.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(q)!,Environment.TickCount,k){RoutedEvent=Keyboard.PreviewKeyDownEvent});UpdateLayout();}
        q.Text="かくう";Press(Key.Enter);if(demoExams[0].Seats.Any(x=>x.Status==ExamStatus.Absent)||c.Items.Count!=2)throw new Exception("exam ambiguous search");
        q.Text="かくはな";Press(Key.Enter);if(demoExams[0].Seats[0].Status!=ExamStatus.Absent||q.Text!="")throw new Exception("exam enter absence");
        q.Text="架空花";Press(Key.Enter);if(demoExams[0].Seats[0].Status!=ExamStatus.Absent)throw new Exception("exam repeat absence");
        Find<Button>("元に戻す").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(demoExams[0].Seats[0].Status!=ExamStatus.Unknown)throw new Exception("exam undo");
        var dir=Path.Combine(Path.GetTempPath(),"komu-exam-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{var path=Path.Combine(dir,"exam-attendance.bin");ExamVault.Save(path,demoExams);if(ExamVault.Load(path).Single().Seats.Length!=3||System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("架空"))throw new Exception("exam vault");ExamVault.Save(path,demoExams);if(!File.Exists(path+".previous"))throw new Exception("exam previous");File.WriteAllBytes(path,new byte[]{1,2,3});bool failed=false;try{ExamVault.Save(path,demoExams);}catch{failed=true;}if(!failed||!File.ReadAllBytes(path).SequenceEqual(new byte[]{1,2,3}))throw new Exception("exam corrupt protection");}
        finally{Directory.Delete(dir,true);}
    }
}
