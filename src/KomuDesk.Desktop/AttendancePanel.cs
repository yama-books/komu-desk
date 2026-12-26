using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Documents;
using Microsoft.Win32;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private List<AttendanceSession> demoAttendance=new();
    private Dictionary<AttendanceKey,bool>? attendanceStatusCache;
    private bool attendanceStatusError;
    private void CacheAttendanceStatus(IEnumerable<AttendanceSession> rows){attendanceStatusCache=rows.ToDictionary(s=>s.Key,s=>s.Complete);attendanceStatusError=false;data.AutoProtectedDates.Clear();data.AutoProtectedLessons=attendanceStatusCache.Keys.ToHashSet();data.AutoAcademicContextReady=true;}
    private string AttendanceStatus(Lesson lesson)
    {
        if(lesson.State is "cancelled" or "unresolved")return "";
        if(attendanceStatusCache==null&&!attendanceStatusError)
        {
            try{CacheAttendanceStatus(ReadAttendance());}catch{attendanceStatusError=true;}
        }
        if(attendanceStatusError)return "出欠要確認";
        var key=new AttendanceKey(data.YearFrom,lesson.Date,lesson.Period,lesson.GroupId);
        return attendanceStatusCache?.GetValueOrDefault(key)==true?"出欠確認済み":"出欠未確認";
    }
    private ContextMenu AttendanceMenu(Lesson lesson,Action<Action> modal)
    {
        var menu=new ContextMenu();var item=new MenuItem{Header="この授業の出欠簿を開く"};item.Click+=(_,_)=>modal(()=>OpenAttendance(lesson));menu.Items.Add(item);return menu;
    }
    private sealed record AttendanceCell(string Label,string Digit,Brush Fill);
    // A school year is about 300 lessons wide. Rebuilding that table took seconds per entry,
    // so a row stays in place and only the rows that changed are redrawn.
    private sealed class AttendanceRow(RosterStudent student,AttendanceCell[] cells,AttendanceTotals totals):System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        private AttendanceTotals sum=totals;
        public RosterStudent Student{get;}=student; public int Number=>Student.Number; public string Name=>Student.Name;
        public AttendanceCell[] Cells{get;private set;}=cells;
        public int Absent=>sum.Absent; public int Special=>sum.Special; public int Late=>sum.Late; public int Early=>sum.Early; public int Present=>sum.Present; public int Unentered=>sum.Unentered;
        public void Take(AttendanceRow next)
        {
            if(sum.Equals(next.sum)&&Cells.SequenceEqual(next.Cells))return;
            Cells=next.Cells;sum=next.sum;PropertyChanged?.Invoke(this,new(string.Empty));
        }
    }
    private static readonly AttendanceCell OutOfScope=new("対象外","",BrushOf("#F1F1F1")),NotEntered=new("未入力","",BrushOf("#F5F5F5"));
    private sealed record AttendanceCandidate(RosterStudent Student,string Label);
    private static readonly string[] AttendanceNames={"出席","欠席","特殊欠席","遅刻","早退"};
    private static readonly Brush[] AttendanceColors=new[]{"#FFFFFF","#F8DADA","#EADFF5","#FFF0C6","#DDEAF8"}.Select(BrushOf).ToArray();
    private List<AttendanceSession> ReadAttendance()=>demo?demoAttendance.ToList():AttendanceVault.Load(AttendanceVault.PathName);
    private void SaveAttendance(List<AttendanceSession> rows)
    {
        if(demo)demoAttendance=rows;else AttendanceVault.Save(AttendanceVault.PathName,rows);
        CacheAttendanceStatus(rows);
    }
    private bool GuardAttendanceSchedule(SchoolData candidate)
    {
        if(!demo&&!File.Exists(AttendanceVault.PathName))return true;
        string Fingerprint(SchoolData d)=>System.Text.Json.JsonSerializer.Serialize(new{d.YearFrom,d.YearTo,d.Grades,d.Classes,d.Groups,d.Bells,d.BellProfiles,d.WeekdayProfiles,d.Timetables,d.Days,d.Changes,d.Actuals,d.CountExams,d.Academic,d.AutoAcademicEnabled,d.AutoAcademicResumeNextDay,d.Events});
        if(Fingerprint(data)==Fingerprint(candidate))return true;
        var saved=ReadAttendance();
        if(System.Text.Json.JsonSerializer.Serialize(data.Academic)!=System.Text.Json.JsonSerializer.Serialize(candidate.Academic))
            AcademicSchedule.GuardApproval(data,candidate,saved,DateTime.Now);
        var relevant=saved.Where(s=>s.Key.Year==data.YearFrom).ToArray();
        var now=DateTime.Now;
        if(candidate.YearFrom==data.YearFrom&&relevant.Any(s=>{
            var old=data.Groups.Find(g=>g.Id==s.Key.GroupId);var next=candidate.Groups.Find(g=>g.Id==s.Key.GroupId);
            return old!=null&&(next==null||old.ClassId!=next.ClassId);
        }))
        {
            MessageBox.Show(Front(),"出欠履歴のある担当授業の削除・クラス変更はできません。");return false;
        }
        LessonDays? before=null,after=null;
        string Signature(SchoolData school,AttendanceKey k)
        {
            if(k.Year!=school.YearFrom)return "outside";
            var d=SchoolData.ParseDate(k.Date);
            if(d<SchoolData.ParseDate(school.YearFrom)||d>SchoolData.ParseDate(school.YearTo))return "outside";
            var days=ReferenceEquals(school,data)?before??=new(school,now):after??=new(school,now);var l=days.Day(d).Lessons.SingleOrDefault(x=>x.Period==k.Period&&x.GroupId==k.GroupId);
            return l==null?"missing":$"{l.Start}|{l.End}|{l.Kind}|{LessonEngine.CountsLesson(school,l)}|{l.State is "confirmed" or "estimated" or "remaining"}";
        }
        int affected=relevant.Count(s=>Signature(data,s.Key)!=Signature(candidate,s.Key));
        return affected==0||MessageBox.Show(Front(),$"出欠記録のある授業 {affected}件に時程・授業変更の影響があります。出欠記録は消去せず、変更後の履歴として保持します。適用しますか？","出欠記録との競合",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    private void OpenAttendance(Lesson? initial=null,string? groupId=null,DateTime? rangeFrom=null,DateTime? rangeTo=null)
    {
        if(updateBusy||localGoogleBusy){MessageBox.Show(Front(),"通信処理中です。終了後に出欠簿を開いてください。");return;}
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try{OpenAttendanceCore(initial,groupId,rangeFrom,rangeTo);}finally{privateRosterOpen=previous;}
    }
    private void OpenAttendanceCore(Lesson? initial,string? groupId,DateTime? rangeFrom,DateTime? rangeTo)
    {
        try
        {
            var w=Dialog("出欠簿",1180,760,false);
            var saved=ReadAttendance();CacheAttendanceStatus(saved);
            w.Content=BuildAttendanceContent(w,ReadRoster(),saved,initial,groupId,rangeFrom,rangeTo);
            w.ShowDialog();Render();refreshManagement?.Invoke();
        }
        catch{MessageBox.Show(Front(),"出欠簿を読み込めません。既存データは上書きしていません。");}
    }
    private FrameworkElement BuildAttendanceContent(Window owner,List<RosterStudent> roster,List<AttendanceSession> saved,Lesson? initial,string? initialGroup,DateTime? rangeFrom=null,DateTime? rangeTo=null)
    {
        var root=new DockPanel{Margin=new Thickness(12)};
        var top=new StackPanel();var bar=new WrapPanel();
        var group=new ComboBox{ItemsSource=GroupChoices(),DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=180};
        group.SelectedValue=initial?.GroupId??initialGroup??data.Groups.FirstOrDefault()?.Id;
        var from=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearFrom)};
        var to=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearTo)};
        var term=new ComboBox{DisplayMemberPath="Name",MinWidth=100};
        void LoadTerms(){term.ItemsSource=new[]{new SchoolTerm{Name="年度全体",From=data.YearFrom,To=data.YearTo}}.Concat(data.Terms.OrderBy(t=>t.From)).Concat(new[]{new SchoolTerm{Name="任意期間"}}).ToArray();term.SelectedIndex=0;}
        LoadTerms();
        if(rangeFrom is DateTime rf&&rangeTo is DateTime rt&&rf<=rt&&rf>=SchoolData.ParseDate(data.YearFrom)&&rt<=SchoolData.ParseDate(data.YearTo))
        {from.SelectedDate=rf;to.SelectedDate=rt;term.SelectedIndex=term.Items.Count-1;}
        var dateLabel=Text("授業を選択",15,true);
        var status=Text("未入力は出席ではありません。",12,false,Muted);
        var lessonSummary=Text("",12,false,Muted);var periodSummary=Text("",12,false,Muted);
        AutomationProperties.SetName(periodSummary,"出欠期間集計");
        var search=new TextBox{MinHeight=32,MaxWidth=520,HorizontalAlignment=HorizontalAlignment.Left,MinWidth=260};
        var candidates=new ListBox{DisplayMemberPath="Label",MaxHeight=110,MaxWidth=520,MinWidth=260,HorizontalAlignment=HorizontalAlignment.Left,Visibility=Visibility.Collapsed};
        var grid=Table();grid.IsReadOnly=true;grid.CanUserAddRows=false;grid.CanUserDeleteRows=false;grid.SelectionUnit=DataGridSelectionUnit.Cell;
        grid.SelectionMode=DataGridSelectionMode.Single;grid.CanUserReorderColumns=false;grid.CanUserSortColumns=false;grid.EnableRowVirtualization=true;grid.EnableColumnVirtualization=true;
        grid.ClipboardCopyMode=DataGridClipboardCopyMode.None;grid.RowHeight=48;
        AutomationProperties.SetName(from,"出欠表開始日");AutomationProperties.SetName(to,"出欠表終了日");AutomationProperties.SetName(term,"出欠期間");AutomationProperties.SetName(search,"出欠生徒検索");AutomationProperties.SetName(candidates,"出欠検索候補");AutomationProperties.SetName(grid,"出欠簿表");
        AttendanceColumn[] cols=Array.Empty<AttendanceColumn>();
        RosterStudent[] pupils=Array.Empty<RosterStudent>();
        AttendanceRow[] rows=Array.Empty<AttendanceRow>();
        AttendanceCandidate[] matches=Array.Empty<AttendanceCandidate>();
        int active=-1;bool composing=false,refreshing=false;
        RosterStudent? selected=null;
        AttendanceKey? pendingKey=null;string? pendingId=null;int? pendingCode=null;bool searchOrigin=false;
        List<AttendanceSession>? undo=null;
        AttendanceColumn? Current()=>active>=0&&active<cols.Length?cols[active]:null;
        string GroupId()=>group.SelectedValue as string??"";
        var sessionMap=saved.ToDictionary(s=>s.Key);
        AttendanceSession? Session(AttendanceKey key)=>sessionMap.GetValueOrDefault(key);
        void ClearPending(){pendingKey=null;pendingId=null;pendingCode=null;search.IsReadOnly=false;}
        bool NoPending()
        {
            if(pendingKey==null)return true;
            status.Text="未確定の入力があります。Enterで保存、Escで取消してください。";return false;
        }
        void FindCandidates()
        {
            var cls=data.Groups.Find(g=>g.Id==GroupId())?.ClassId??"";
            var current=Current();var session=current==null?null:Session(current.Key);
            var eligible=current==null?pupils:pupils.Where(s=>session?.ConfirmedStudentIds is {} ids?ids.Contains(s.Id)||session.Entries.Any(e=>e.StudentId==s.Id):s.ActiveOn(current.Key.Date)||session?.Entries.Any(e=>e.StudentId==s.Id)==true).ToArray();
            matches=Attendance.Search(eligible,data.YearFrom,cls,search.Text).Select(s=>new AttendanceCandidate(s,$"{s.Number}  {s.Name}  {s.SurnameKana} {s.GivenKana}")).ToArray();
            selected=null;candidates.ItemsSource=matches;candidates.SelectedIndex=-1;candidates.Visibility=matches.Length==0?Visibility.Collapsed:Visibility.Visible;
        }
        int headed=-1;
        void UpdateHeader()
        {
            for(int i=0;i<cols.Length;i++)
            {
                if(grid.Columns[i+2].Header!=null&&i!=active&&i!=headed)continue;
                var k=cols[i].Key;var d=SchoolData.ParseDate(k.Date);
                var label=new TextBlock{Text=d.ToString("M/d")+" "+new[]{"日","月","火","水","木","金","土"}[(int)d.DayOfWeek]+"\n"+k.Period+"限"+(!cols[i].Available?" 要確認":""),TextAlignment=TextAlignment.Center,Padding=new Thickness(4),Background=i==active?BrushOf("#D5D5D5"):Brushes.Transparent,Foreground=Ink};
                grid.Columns[i+2].Header=label;
            }
            headed=active;
            var current=Current();
            if(current==null){dateLabel.Text="授業日なし";lessonSummary.Text="";return;}
            var s=Session(current.Key);
            dateLabel.Text=current.Key.Date+"  "+current.Key.Period+"限"+(!current.Available?" · 変更後の履歴":"");
            int N(int code)=>s?.Entries.Count(e=>e.Code==code)??0;
            lessonSummary.Text=(s?.Complete==true?"出欠確認済み":"出欠未確認")+$"   出席 {N(0)} / 欠席 {N(1)} / 特殊 {N(2)} / 遅刻 {N(3)} / 早退 {N(4)}";
        }
        void SelectDate(int index,bool scroll=true)
        {
            if(index<0||index>=cols.Length)return;
            active=index;UpdateHeader();FindCandidates();
            if(scroll&&rows.Length>0)
            {
                var row=grid.CurrentCell.Item as AttendanceRow??rows[0];
                bool wasRefreshing=refreshing;refreshing=true;
                try{grid.CurrentCell=new DataGridCellInfo(row,grid.Columns[index+2]);grid.SelectedCells.Clear();grid.SelectedCells.Add(grid.CurrentCell);grid.ScrollIntoView(row,grid.Columns[index+2]);}
                finally{refreshing=wasRefreshing;}
            }
        }
        void RefreshRows(string? focusId=null,int? focusColumn=null)
        {
            var prior=grid.CurrentCell.Item as AttendanceRow;
            focusId??=prior?.Student.Id;focusColumn??=active>=0?active+2:null;
            refreshing=true;
            try
            {
                var fresh=pupils.Select(s=>{
                    var cells=cols.Select(c=>{
                        var session=Session(c.Key);
                        if(session?.ConfirmedStudentIds is {} ids&&!ids.Contains(s.Id))return OutOfScope;
                        var e=session?.Entries.SingleOrDefault(e=>e.StudentId==s.Id);
                        if(e==null&&!s.ActiveOn(c.Key.Date))return OutOfScope;
                        if(e==null)return NotEntered;
                        return new AttendanceCell(e.Code==0?"":AttendanceNames[e.Code],e.Code==0?"":e.Code.ToString(),AttendanceColors[e.Code]);
                    }).ToArray();
                    var t=Attendance.Totals(cols,saved,s.Id,s);
                    return new AttendanceRow(s,cells,t);
                }).ToArray();
                if(ReferenceEquals(grid.ItemsSource,rows)&&rows.Length==fresh.Length&&rows.Zip(fresh).All(x=>x.First.Student==x.Second.Student))foreach(var (row,next) in rows.Zip(fresh))row.Take(next);
                else{rows=fresh;grid.ItemsSource=rows;}
                periodSummary.Text=$"期間合計（延べ人数・現行授業のみ） 出席 {rows.Sum(r=>r.Present)} / 欠席 {rows.Sum(r=>r.Absent)} / 特殊 {rows.Sum(r=>r.Special)} / 遅刻 {rows.Sum(r=>r.Late)} / 早退 {rows.Sum(r=>r.Early)} / 未入力 {rows.Sum(r=>r.Unentered)}";
                if(focusId!=null&&focusColumn is int c&&c>=0&&c<grid.Columns.Count)
                {
                    var row=rows.FirstOrDefault(r=>r.Student.Id==focusId);
                    if(row!=null){grid.CurrentCell=new DataGridCellInfo(row,grid.Columns[c]);grid.SelectedCells.Clear();grid.SelectedCells.Add(grid.CurrentCell);grid.ScrollIntoView(row,grid.Columns[c]);}
                }
                UpdateHeader();
            }
            finally{refreshing=false;}
        }
        void Reload(AttendanceKey? preferred=null)
        {
            if(!NoPending())return;
            try
            {
                if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime b||a>b||a<SchoolData.ParseDate(data.YearFrom)||b>SchoolData.ParseDate(data.YearTo))throw new InvalidOperationException();
                var gid=GroupId();var g=data.Groups.Find(x=>x.Id==gid);
                var next=g==null?Array.Empty<AttendanceColumn>():Attendance.Columns(data,gid,a,b,DateTime.Now,saved);
                pupils=g==null?Array.Empty<RosterStudent>():roster.Where(s=>s.Year==data.YearFrom&&s.ClassId==g.ClassId).OrderBy(s=>s.Number).ThenBy(s=>s.EnrolledFrom??s.Year).ToArray();
                cols=next;active=-1;refreshing=true;
                grid.ItemsSource=null;grid.FrozenColumnCount=0;grid.Columns.Clear();
                DataGridTextColumn Fixed(string label,string binding,double width){var c=Col(label,binding);c.Width=new DataGridLength(width);return c;}
                grid.Columns.Add(Fixed("番","Number",48));grid.Columns.Add(Fixed("氏名","Name",145));
                for(int i=0;i<cols.Length;i++)
                {
                    var cellPath="Cells["+i+"]";
                    var stack=new FrameworkElementFactory(typeof(StackPanel));stack.SetValue(StackPanel.HorizontalAlignmentProperty,HorizontalAlignment.Center);stack.SetValue(StackPanel.VerticalAlignmentProperty,VerticalAlignment.Center);
                    var label=new FrameworkElementFactory(typeof(TextBlock));label.SetBinding(TextBlock.TextProperty,new Binding(cellPath+".Label"));label.SetValue(TextBlock.FontSizeProperty,10.0);label.SetValue(TextBlock.ForegroundProperty,Ink);label.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Center);
                    var digit=new FrameworkElementFactory(typeof(TextBlock));digit.SetBinding(TextBlock.TextProperty,new Binding(cellPath+".Digit"));digit.SetValue(TextBlock.FontSizeProperty,19.0);digit.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);digit.SetValue(TextBlock.ForegroundProperty,Ink);digit.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Center);
                    stack.AppendChild(label);stack.AppendChild(digit);
                    var c=new DataGridTemplateColumn{Width=new DataGridLength(68),CellTemplate=new DataTemplate{VisualTree=stack}};
                    var style=new Style(typeof(DataGridCell));style.Setters.Add(new Setter(Control.BackgroundProperty,new Binding(cellPath+".Fill")));c.CellStyle=style;grid.Columns.Add(c);
                }
                foreach(var (label,property) in new[]{("欠席","Absent"),("特殊","Special"),("遅刻","Late"),("早退","Early"),("出席","Present"),("未入力","Unentered")})grid.Columns.Add(Fixed(label,property,60));
                grid.FrozenColumnCount=2;
                int index=preferred!=null?Array.FindIndex(cols,c=>c.Key==preferred):-1;
                if(index<0)index=Array.FindIndex(cols,c=>c.Available&&string.CompareOrdinal(c.Key.Date,SchoolData.Iso(DateTime.Today))>=0);
                if(index<0&&cols.Length>0)index=cols.Length-1;
                active=index;search.Clear();FindCandidates();RefreshRows();
                if(active>=0)SelectDate(active);
                status.Text=pupils.Length==0?"対象クラスに名列がありません。上部の「名列取り込み」から登録してください。":"保存済みデータを表示しています。";
            }
            catch{
                // Never leave a stale editable table under a new invalid group or period.
                refreshing=true;cols=Array.Empty<AttendanceColumn>();pupils=Array.Empty<RosterStudent>();rows=Array.Empty<AttendanceRow>();active=-1;undo=null;
                grid.ItemsSource=null;grid.FrozenColumnCount=0;grid.Columns.Clear();search.Clear();FindCandidates();UpdateHeader();periodSummary.Text="";
                status.Text="年度・期間または出欠データを確認してください。";
            }
            finally{refreshing=false;}
        }
        void Stage(RosterStudent pupil,int? code,bool origin)
        {
            var current=Current();
            if(current==null||!current.Available){status.Text="入力可能な授業を選択してください。";return;}
            pendingKey=current.Key;pendingId=pupil.Id;pendingCode=code;searchOrigin=origin;search.IsReadOnly=true;
            status.Text=$"{pupil.Number}番 · "+(code.HasValue?AttendanceNames[code.Value]:"未入力へ戻す")+" · Enterで保存 / Escで取消";
        }
        bool Persist(List<AttendanceSession> next)
        {
            try{SaveAttendance(next);undo=saved;saved=next;sessionMap=saved.ToDictionary(s=>s.Key);return true;}
            catch{status.Text="保存に失敗しました。表示中の確定データは変更していません。";return false;}
        }
        void CommitEntry()
        {
            if(pendingKey==null||pendingId==null)return;
            try
            {
                var key=pendingKey;var id=pendingId;var origin=searchOrigin;
                var next=Attendance.Set(data,roster,saved,key,id,pendingCode,DateTimeOffset.Now);
                if(!Persist(next))return;
                ClearPending();
                var nextRow=Array.FindIndex(pupils,p=>p.Id==id)+1;
                RefreshRows(origin?id:nextRow<pupils.Length?pupils[nextRow].Id:id,active+2);
                status.Text="保存しました。";
                if(origin){search.Clear();search.Focus();}else grid.Focus();
            }
            catch{status.Text="対象の生徒・授業または出欠状態を確認してください。Escで取消できます。";}
        }
        void ConfirmAll()
        {
            if(!NoPending()||Current() is not AttendanceColumn c||!c.Available)return;
            if(MessageBox.Show(owner,"この授業の未入力生徒を出席として確定しますか？","出欠確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{if(Persist(Attendance.Confirm(data,roster,saved,c.Key,DateTimeOffset.Now))){RefreshRows();status.Text="出欠確認を保存しました。";}}
            catch{status.Text="確認できません。対象の名列・授業を確認してください。";}
        }
        void Undo()
        {
            if(!NoPending()||undo==null)return;
            try{SaveAttendance(undo);saved=undo;sessionMap=saved.ToDictionary(s=>s.Key);undo=null;RefreshRows();status.Text="直前の変更を取り消しました。";}
            catch{status.Text="取消の保存に失敗しました。";}
        }
        void Export()
        {
            if(!NoPending()||pupils.Length==0||cols.Length==0)return;
            if(MessageBox.Show(owner,"氏名・出欠を含む暗号化されていないExcelを作成します。学校で許可されたローカル保存先を選び、クラウド同期先には保存しないでください。","出欠簿出力",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try
            {
                if(NewFile(owner,"Excel (*.xlsx)|*.xlsx","attendance-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".xlsx") is not string path)return;
                LessonReports.WriteXlsx(path,new[]{AttendanceReports.Table(pupils,cols,saved)});
                status.Text="Excel帳票を保存しました。";
            }
            catch{status.Text="Excel出力に失敗しました。既存ファイルは変更していません。";}
        }
        void PrintAttendance()
        {
            if(!NoPending()||pupils.Length==0||cols.Length==0)return;
            if(MessageBox.Show(owner,"氏名・出欠を含む印刷を実行します。学校で許可されたプリンターを選んでください。","出欠簿印刷",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try
            {
                var dlg=new PrintDialog();if(dlg.ShowDialog()!=true)return;
                var document=new FlowDocument{FontFamily=FontFamily,FontSize=9,PageWidth=dlg.PrintableAreaWidth,PageHeight=dlg.PrintableAreaHeight,PagePadding=new Thickness(20),ColumnWidth=Math.Max(100,dlg.PrintableAreaWidth-40)};
                bool first=true;
                foreach(var part in cols.Chunk(6))
                {
                    var heading=new Paragraph(new Run("出欠簿 "+data.GroupName(GroupId())+" "+part.First().Key.Date+" ～ "+part.Last().Key.Date)){FontSize=15,FontWeight=FontWeights.Bold,BreakPageBefore=!first};
                    first=false;document.Blocks.Add(heading);
                    var t=AttendanceReports.Table(pupils,part,saved,false);
                    var table=new System.Windows.Documents.Table{CellSpacing=0};
                    foreach(var h in t.Headers)table.Columns.Add(new TableColumn());
                    var body=new TableRowGroup();table.RowGroups.Add(body);
                    void Row(IEnumerable<object?> values,bool head)
                    {
                        var row=new TableRow();foreach(var val in values)row.Cells.Add(new TableCell(new Paragraph(new Run(val?.ToString()??"")){Margin=new Thickness(1)}){BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.5),FontWeight=head?FontWeights.Bold:FontWeights.Normal});body.Rows.Add(row);
                    }
                    Row(t.Headers,true);foreach(var row in t.Rows)Row(row,false);document.Blocks.Add(table);
                }
                dlg.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator,"KOMU DESK 出欠簿");status.Text="印刷処理を実行しました。";
            }
            catch{status.Text="印刷に失敗しました。";}
        }
        void Paste()
        {
            if(!NoPending()||grid.CurrentCell.Item is not AttendanceRow row)return;
            int ci=(grid.CurrentCell.Column?.DisplayIndex??-1)-2;
            int ri=Array.FindIndex(pupils,p=>p.Id==row.Student.Id);
            if(ci<0||ci>=cols.Length||ri<0)return;
            AttendancePasteCell[] cells;
            try{cells=AttendanceReports.ParsePaste(System.Windows.Clipboard.GetText(),pupils.Length-ri,cols.Length-ci);}
            catch(InvalidDataException ex){status.Text=ex.Message+"変更は保存していません。";return;}
            catch(System.Runtime.InteropServices.ExternalException){status.Text="クリップボードを読めません。もう一度コピーしてください。";return;}
            try
            {
                if(cells.Length==0)return;
                var next=saved;foreach(var cell in cells)
                {
                    var target=cols[ci+cell.Column];if(!target.Available)throw new InvalidDataException();
                    next=Attendance.Set(data,roster,next,target.Key,pupils[ri+cell.Row].Id,cell.Code,DateTimeOffset.Now);
                }
                if(MessageBox.Show(owner,$"{row.Number}番・{cols[ci].Key.Date} {cols[ci].Key.Period}限を左上として、{cells.Length}セルを登録・変更します。空欄は変更しません。","貼付確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                if(Persist(next)){RefreshRows(row.Student.Id,ci+2);status.Text="一括貼付を保存しました。";}
            }
            catch{status.Text="貼付範囲・コード・在籍期間を確認してください。変更は保存していません。";}
        }
        void ConfigureTerms()
        {
            if(!NoPending())return;
            var editor=Dialog("学期設定",620,420);editor.Owner=owner;
            var draft=data.Clone();var list=new System.Collections.ObjectModel.ObservableCollection<SchoolTerm>(draft.Terms);var panel=new DockPanel{Margin=new Thickness(12)};
            var hint=Text("学校の実際の学期開始・終了日を登録してください。空欄のままでも年度全体・任意期間を使用できます。",12,false,Muted);DockPanel.SetDock(hint,Dock.Top);panel.Children.Add(hint);
            var table=Table();table.ItemsSource=list;table.CanUserAddRows=false;table.Columns.Add(Col("学期名","Name"));table.Columns.Add(Col("開始 yyyy-MM-dd","From"));table.Columns.Add(Col("終了 yyyy-MM-dd","To"));
            var buttons=new WrapPanel();Add(buttons,Btn("追加",()=>list.Add(new SchoolTerm{Name="学期"+(list.Count+1),From=data.YearFrom,To=data.YearTo})),Btn("削除",()=>{if(table.SelectedItem is SchoolTerm t)list.Remove(t);}),Btn("保存",()=>{if(!table.CommitEdit(DataGridEditingUnit.Cell,true)||!table.CommitEdit(DataGridEditingUnit.Row,true))return;draft.Terms=list.ToList();if(Commit(draft))editor.Close();}),Btn("キャンセル",editor.Close));DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);panel.Children.Add(table);editor.Content=panel;editor.ShowDialog();
            refreshing=true;try{LoadTerms();term.SelectedIndex=term.Items.Count-1;}finally{refreshing=false;}
        }
        void Move(int delta)
        {
            if(!NoPending())return;
            int n=active+delta;while(n>=0&&n<cols.Length&&!cols[n].Available)n+=delta;
            if(n>=0&&n<cols.Length)SelectDate(n);
        }
        int? Digit(Key k)=>k>=Key.D0&&k<=Key.D4?(int)k-(int)Key.D0:k>=Key.NumPad0&&k<=Key.NumPad4?(int)k-(int)Key.NumPad0:null;
        void Cancel(){ClearPending();status.Text="未確定の入力を取り消しました。";}
        TextCompositionManager.AddPreviewTextInputStartHandler(search,(_,_)=>composing=true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(search,(_,_)=>composing=true);
        TextCompositionManager.AddPreviewTextInputHandler(search,(_,_)=>composing=false);
        search.LostKeyboardFocus+=(_,_)=>composing=false;
        search.TextChanged+=(_,_)=>{if(pendingKey==null)FindCandidates();};
        candidates.SelectionChanged+=(_,_)=>selected=(candidates.SelectedItem as AttendanceCandidate)?.Student;
        candidates.PreviewMouseLeftButtonUp+=(_,_)=>search.Focus();
        search.PreviewKeyDown+=(_,e)=>{
            if(composing||e.Key==Key.ImeProcessed||e.Key==Key.DeadCharProcessed||e.Key==Key.System)return;
            if(Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key==Key.Escape){Cancel();search.Clear();e.Handled=true;return;}
            if(pendingKey!=null){if(e.Key==Key.Enter){CommitEntry();e.Handled=true;}else if(e.Key is Key.Up or Key.Down or Key.Tab)e.Handled=true;return;}
            if(e.Key is Key.Up or Key.Down&&matches.Length>0)
            {
                candidates.SelectedIndex=Math.Clamp(candidates.SelectedIndex+(e.Key==Key.Down?1:-1),0,matches.Length-1);
                candidates.ScrollIntoView(candidates.SelectedItem);e.Handled=true;return;
            }
            if(e.Key==Key.Enter)
            {
                if(selected==null&&matches.Length==1){selected=matches[0].Student;candidates.SelectedIndex=0;}
                status.Text=selected==null?"生徒を一意に選択してください。":"生徒を選択しました。0〜4を入力してください。";e.Handled=true;return;
            }
            if(Digit(e.Key) is int code)
            {
                bool numeric=search.Text.Normalize(System.Text.NormalizationForm.FormKC).Trim().All(char.IsDigit);
                var pupil=selected??(!numeric&&matches.Length==1?matches[0].Student:null);
                if(pupil!=null){Stage(pupil,code,true);e.Handled=true;}
            }
        };
        grid.CurrentCellChanged+=(_,_)=>{
            if(refreshing||pendingKey!=null)return;
            int n=(grid.CurrentCell.Column?.DisplayIndex??-1)-2;
            if(n>=0&&n<cols.Length)SelectDate(n,false);
        };
        grid.PreviewMouseDown+=(_,e)=>{if(!NoPending())e.Handled=true;};
        grid.PreviewKeyDown+=(_,e)=>{
            if(Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key==Key.Escape){Cancel();e.Handled=true;return;}
            if(e.Key==Key.Enter&&pendingKey!=null){CommitEntry();e.Handled=true;return;}
            if(pendingKey!=null){e.Handled=true;return;}
            if(grid.CurrentCell.Item is not AttendanceRow row)return;
            int n=(grid.CurrentCell.Column?.DisplayIndex??-1)-2;
            if(n<0||n>=cols.Length)return;
            if(Digit(e.Key) is int code){SelectDate(n,false);Stage(row.Student,code,false);e.Handled=true;}
            else if(e.Key==Key.Delete){SelectDate(n,false);Stage(row.Student,null,false);CommitEntry();e.Handled=true;}
        };
        root.PreviewKeyDown+=(_,e)=>{
            if(composing||e.Key==Key.ImeProcessed||Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.F){if(NoPending())search.Focus();e.Handled=true;}
            if(e.Key==Key.Z){Undo();e.Handled=true;}
            if(e.Key==Key.V&&grid.IsKeyboardFocusWithin){Paste();e.Handled=true;}
            if(e.Key==Key.Left||e.Key==Key.Right){Move(e.Key==Key.Left?-1:1);e.Handled=true;}
        };
        group.SelectionChanged+=(_,_)=>{
            if(refreshing)return;
            if(!NoPending()){refreshing=true;group.SelectedValue=pendingKey?.GroupId;refreshing=false;return;}
            Reload();
        };
        term.SelectionChanged+=(_,_)=>{
            if(refreshing||term.SelectedItem is not SchoolTerm selectedTerm||selectedTerm.From=="")return;
            if(!NoPending()){refreshing=true;term.SelectedIndex=term.Items.Count-1;refreshing=false;return;}
            from.SelectedDate=SchoolData.ParseDate(selectedTerm.From);to.SelectedDate=SchoolData.ParseDate(selectedTerm.To);Reload(Current()?.Key);
        };
        TrackDraft(owner,()=>pendingKey!=null);owner.Closing+=(_,e)=>{if(pendingKey!=null&&MessageBox.Show(owner,"未確定の入力を破棄して閉じますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)e.Cancel=true;};
        var previousButton=Btn("前の授業",()=>Move(-1));var nextButton=Btn("次の授業",()=>Move(1));
        AutomationProperties.SetName(previousButton,"出欠前の授業");AutomationProperties.SetName(nextButton,"出欠次の授業");
        Add(bar,group,Tool("classes","名列取り込み",()=>{if(!NoPending())return;GenericRosterPreview(owner);try{roster=ReadRoster();Reload(Current()?.Key);}catch{status.Text="名列を再読込できませんでした。";}}),term,from,Text("～"),to,Btn("期間を適用",()=>{if(!NoPending())return;refreshing=true;term.SelectedIndex=term.Items.Count-1;refreshing=false;Reload(Current()?.Key);}),previousButton,nextButton);
        Add(top,Text("出欠簿",23,true),bar,dateLabel,Text("生徒検索 · 漢字・かな・出席番号",12,false,Muted),search,candidates);
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var footer=new StackPanel();var buttons=new WrapPanel();var undoButton=Btn("元に戻す",Undo);AutomationProperties.SetName(undoButton,"元に戻す");Add(buttons,Primary("check","出欠確認完了",ConfirmAll),undoButton,Tool("spreadsheet","Excel出力",Export),Tool("close","閉じる",owner.Close));
        var advanced=new WrapPanel();Add(advanced,Tool("printer","印刷",PrintAttendance),Tool("calendar","学期設定",ConfigureTerms));
        Add(footer,Text("0 出席   1 欠席   2 特殊欠席   3 遅刻   4 早退  /  灰色：未入力・対象外",12,false,Muted),lessonSummary,periodSummary,status,buttons,new Expander{Header="詳細",Content=advanced});
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(grid);
        var preferred=initial==null?null:new AttendanceKey(data.YearFrom,initial.Date,initial.Period,initial.GroupId);
        Reload(preferred);
        return root;
    }
    internal FrameworkElement AttendancePreview()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var g=data.Groups.First();
        demoRoster=Enumerable.Range(1,12).Select(i=>new RosterStudent(Guid.NewGuid().ToString("N"),data.YearFrom,g.ClassId,i,"架空 生徒"+i,"カクウ","セイト","")).ToList();
        var cols=Attendance.Columns(data,g.Id,SchoolData.ParseDate(data.YearFrom),SchoolData.ParseDate(data.YearTo),DateTime.Now,demoAttendance);
        demoAttendance=Attendance.Set(data,demoRoster,demoAttendance,cols[0].Key,demoRoster[0].Id,1,DateTimeOffset.Now);
        demoAttendance=Attendance.Set(data,demoRoster,demoAttendance,cols[0].Key,demoRoster[1].Id,2,DateTimeOffset.Now);
        demoAttendance=Attendance.Confirm(data,demoRoster,demoAttendance,cols[0].Key,DateTimeOffset.Now);
        CacheAttendanceStatus(demoAttendance);
        data.Terms.Add(new SchoolTerm{Name="架空前期",From=data.YearFrom,To=SchoolData.Iso(SchoolData.ParseDate(data.YearFrom).AddMonths(6).AddDays(-1))});
        var first=cols[0].Key;var lesson=LessonEngine.Day(data,SchoolData.ParseDate(first.Date),DateTime.Now).Lessons.Single(l=>l.Period==first.Period&&l.GroupId==first.GroupId);
        return BuildAttendanceContent(this,demoRoster,demoAttendance,lesson,g.Id);
    }
    internal void CheckAttendanceInteractions()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        T Find<T>(string name) where T:FrameworkElement=>Walk(this).OfType<T>().First(x=>AutomationProperties.GetName(x)==name);
        var search=Find<TextBox>("出欠生徒検索");var candidates=Find<ListBox>("出欠検索候補");var grid=Find<DataGrid>("出欠簿表");
        var key=demoAttendance.Single().Key;var p3=demoRoster[2].Id;var p1=demoRoster[0].Id;
        int Code(string id)=>demoAttendance.Single(s=>s.Key==key).Entries.Single(e=>e.StudentId==id).Code;
        void Press(UIElement target,Key k)
        {
            var source=PresentationSource.FromVisual(target)??throw new Exception("attendance presentation source");
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,Environment.TickCount,k){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            UpdateLayout();
        }
        search.Text="架空生徒3";UpdateLayout();
        if(candidates.Items.Count!=1)throw new Exception("attendance unique search");
        Press(search,Key.D1);if(Code(p3)!=0)throw new Exception("attendance staged input saved early");
        Press(search,Key.Enter);if(Code(p3)!=1||search.Text!="")throw new Exception("attendance search commit");
        search.Text="架空生徒1";UpdateLayout();
        if(candidates.Items.Count!=4)throw new Exception("attendance ambiguous search");
        Press(search,Key.Enter);if(Code(p1)!=1)throw new Exception("attendance ambiguous selected implicitly");
        Press(search,Key.Down);Press(search,Key.D3);Press(search,Key.Enter);
        if(Code(p1)!=3)throw new Exception("attendance arrow selection");
        var row=grid.Items.Cast<AttendanceRow>().Single(x=>x.Student.Id==p3);
        grid.CurrentCell=new DataGridCellInfo(row,grid.Columns[2]);UpdateLayout();
        Press(grid,Key.NumPad4);Press(grid,Key.Enter);
        if(Code(p3)!=4)throw new Exception("attendance direct cell entry");
        int before=grid.CurrentCell.Column.DisplayIndex;
        Find<Button>("出欠次の授業").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(grid.CurrentCell.Column.DisplayIndex<=before)throw new Exception("attendance next lesson follows selected cell");
        Find<Button>("出欠前の授業").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(grid.CurrentCell.Column.DisplayIndex!=before)throw new Exception("attendance previous lesson follows selected cell");
        var selectedRow=grid.Items.Cast<AttendanceRow>().Single(x=>x.Student.Id==p3);grid.CurrentCell=new DataGridCellInfo(selectedRow,grid.Columns[2]);UpdateLayout();
        Press(grid,Key.Delete);if(demoAttendance.Single(s=>s.Key==key).Entries.Any(e=>e.StudentId==p3))throw new Exception("attendance delete unknown");
        var undoButton=Find<Button>("元に戻す");undoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(Code(p3)!=4)throw new Exception("attendance undo restore");
        var lesson=LessonEngine.Day(data,SchoolData.ParseDate(key.Date),DateTime.Now).Lessons.Single(l=>l.GroupId==key.GroupId&&l.Period==key.Period);
        if(AttendanceStatus(lesson)!="出欠確認済み")throw new Exception("attendance confirmation cache");
        if(!Find<TextBlock>("出欠期間集計").Text.Contains("未入力"))throw new Exception("attendance summary missing");
        var term=Find<ComboBox>("出欠期間");int all=grid.Columns.Count;term.SelectedIndex=1;UpdateLayout();if(grid.Columns.Count>=all||grid.Columns.Count<=8)throw new Exception("attendance term range");term.SelectedIndex=0;UpdateLayout();if(grid.Columns.Count!=all)throw new Exception("attendance whole year range");
        var shown=Walk(grid).OfType<DataGridCell>().FirstOrDefault(c=>c.Column==grid.CurrentCell.Column);
        if(shown==null||shown.TranslatePoint(new Point(0,0),grid).X is var left&&(left<190||left>grid.ActualWidth))throw new Exception("attendance selected lesson is not in view");
        var from=Find<DatePicker>("出欠表開始日");var to=Find<DatePicker>("出欠表終了日");
        var oldFrom=from.SelectedDate;from.SelectedDate=to.SelectedDate!.Value.AddDays(1);
        Find<Button>("期間を適用").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(grid.Items.Count!=0||grid.Columns.Count!=0||Find<TextBlock>("出欠期間集計").Text!="")throw new Exception("invalid range stale table");
        from.SelectedDate=oldFrom;Find<Button>("期間を適用").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(grid.Columns.Count!=all||grid.Items.Count==0)throw new Exception("attendance range recovery");
    }
    internal void CheckAttendanceVault()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var dir=Path.Combine(Path.GetTempPath(),"komu-attendance-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path=Path.Combine(dir,"attendance.bin");
            var id=Guid.NewGuid().ToString("N");var key=new AttendanceKey("2026-04-01","2026-04-06",1,"fictional");
            var fixture=new List<AttendanceSession>{new(key,new[]{new AttendanceEntry(id,1,DateTimeOffset.UtcNow)},new[]{id})};
            AttendanceVault.Save(path,fixture);
            if(AttendanceVault.Load(path).Single().Entries.Single().Code!=1)throw new Exception("attendance vault roundtrip");
            if(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(id,StringComparison.Ordinal))throw new Exception("attendance vault plaintext");
            var corrupt=new byte[]{1,2,3};File.WriteAllBytes(path,corrupt);
            bool failed=false;try{AttendanceVault.Save(path,fixture);}catch{failed=true;}
            if(!failed||!File.ReadAllBytes(path).SequenceEqual(corrupt))throw new Exception("attendance vault corrupt data overwritten");
        }
        finally{Directory.Delete(dir,true);}
    }
}
