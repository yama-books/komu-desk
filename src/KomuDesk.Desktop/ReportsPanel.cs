using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KomuDesk.Core;
using Microsoft.Win32;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private void Reports()
    {
        OpenManagement("reports");
    }
    private FrameworkElement BuildReportsContent(Window w)
    {
        var p=new DockPanel{Margin=new Thickness(8)};
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);
        var bar=new WrapPanel();var start=new DatePicker{SelectedDate=countFrom??SchoolData.ParseDate(data.YearFrom)};var end=new DatePicker{SelectedDate=countTo??SchoolData.ParseDate(data.YearTo)};
        var groups=new ComboBox{ItemsSource=new[]{new Choice("","すべて")}.Concat(GroupChoices()).ToArray(),SelectedValuePath="Id",DisplayMemberPath="Label",SelectedValue=ValidLessonGroup(),MinWidth=160};
        System.Windows.Automation.AutomationProperties.SetName(groups,"帳票対象授業");
        var grid=Table();grid.IsReadOnly=true;
        var summary=Text("",13,true);Button? exportButton=null,printButton=null;
        foreach(var (label,key) in new[]{("日付","Date"),("時限","Period"),("授業","Group"),("種別","Kind"),("状態","State"),("回次","Number"),("メモ・理由","Note")})grid.Columns.Add(Col(label,key));
        string? Group()=>groups.SelectedValue is string id&&id!=""?id:null;
        (DateTime,DateTime) Range()=>(start.SelectedDate??throw new InvalidOperationException("開始日を選択してください。"),end.SelectedDate??throw new InvalidOperationException("終了日を選択してください。"));
        void Refresh(){try{var(a,b)=Range();var rows=LessonReports.Lines(data,a,b,DateTime.Now,Group());grid.ItemsSource=rows;countFrom=a;countTo=b;lessonGroupFilter=Group()??"";summary.Text=rows.Count==0?"該当する授業がありません。":$"{rows.Count}件 · 確定 {rows.Count(r=>r.State=="確定")} / 推定 {rows.Count(r=>r.State=="推定")} / 予定 {rows.Count(r=>r.State=="予定")}";if(exportButton!=null)exportButton.IsEnabled=rows.Count>0;if(printButton!=null)printButton.IsEnabled=rows.Count>0;}catch(Exception ex){grid.ItemsSource=null;summary.Text=ex is InvalidOperationException or ArgumentException?ex.Message:"期間を確認してください。";if(exportButton!=null)exportButton.IsEnabled=false;if(printButton!=null)printButton.IsEnabled=false;}}
        void Export()
        {
            try
            {
                var(a,b)=Range();var tables=LessonReports.Tables(data,a,b,DateTime.Now,Group());
                var dlg=new SaveFileDialog{Filter="Excel (*.xlsx)|*.xlsx",FileName="komu-report-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".xlsx",OverwritePrompt=false};
                if(dlg.ShowDialog(w)!=true)return;
                LessonReports.WriteXlsx(dlg.FileName,tables);MessageBox.Show(w,"ローカルにExcel帳票を保存しました。");
            }catch(Exception ex){Error(ex);}
        }
        void Print()
        {
            try
            {
                var(a,b)=Range();var tables=LessonReports.Tables(data,a,b,DateTime.Now,Group());
                var dlg=new PrintDialog();if(dlg.ShowDialog()!=true)return;
                var doc=new FlowDocument{FontFamily=FontFamily,FontSize=10,PageWidth=dlg.PrintableAreaWidth,PageHeight=dlg.PrintableAreaHeight,PagePadding=new Thickness(28),ColumnWidth=Math.Max(100,dlg.PrintableAreaWidth-56)};
                doc.Blocks.Add(new Paragraph(new Run("KOMU DESK 授業帳票")){FontSize=17,FontWeight=FontWeights.Bold});
                doc.Blocks.Add(new Paragraph(new Run($"{a:yyyy-MM-dd} ～ {b:yyyy-MM-dd} / 推定は未確定")));
                foreach(var t in tables)
                {
                    doc.Blocks.Add(new Paragraph(new Run(t.Name)){FontWeight=FontWeights.Bold});
                    var table=new Table{CellSpacing=0};foreach(var h in t.Headers)table.Columns.Add(new TableColumn());
                    var group=new TableRowGroup();table.RowGroups.Add(group);
                    void Row(IEnumerable<object?> vals,bool head)
                    {
                        var row=new TableRow();foreach(var val in vals)row.Cells.Add(new TableCell(new Paragraph(new Run(val?.ToString()??"")){Margin=new Thickness(2)}){BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.5),FontWeight=head?FontWeights.Bold:FontWeights.Normal});
                        group.Rows.Add(row);
                    }
                    Row(t.Headers,true);foreach(var row in t.Rows)Row(row,false);doc.Blocks.Add(table);
                }
                dlg.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator,"KOMU DESK 授業帳票");
            }catch(Exception ex){Error(ex);}
        }
        var presets=new WrapPanel();void SetRange(DateTime a,DateTime b){start.SelectedDate=a;end.SelectedDate=b;Refresh();}Add(presets,Tool("calendar","今月",()=>SetRange(DateTime.Today.AddDays(1-DateTime.Today.Day),DateTime.Today.AddDays(1-DateTime.Today.Day).AddMonths(1).AddDays(-1))),Tool("calendar","年度全体",()=>SetRange(SchoolData.ParseDate(data.YearFrom),SchoolData.ParseDate(data.YearTo))));
        Add(bar,Text("開始"),start,Text("終了"),end,Text("授業"),groups);var filterStep=new ImportStep(1,"出力する範囲を選ぶ","期間と担当授業を指定すると一覧が更新されます。");var filterBody=new StackPanel();Add(filterBody,presets,bar);filterStep.Body.Children.Add(filterBody);filterStep.SetState("条件指定",true,false);var reviewHead=new ImportStep(2,"内容を確認する","回次は選択期間内。考査の扱いは授業数設定に従います。");reviewHead.Body.Children.Add(summary);reviewHead.SetState("自動更新",false,false);Add(top,Text("帳票",24,true),filterStep.Card,reviewHead.Card);
        var footer=new StackPanel();var output=new WrapPanel();exportButton=ImportAction("Excelに保存",Export);printButton=ImportAction("印刷する",Print,false);Add(output,exportButton,printButton);var outputStep=new ImportStep(3,"出力する","Excelには授業数と授業日・進度の2シートを出力します。PDFは印刷から選択してください。");outputStep.Body.Children.Add(output);outputStep.SetState("確認後",false,false);footer.Children.Add(outputStep.Card);DockPanel.SetDock(footer,Dock.Bottom);Add(p,top,footer,grid);start.SelectedDateChanged+=(_,_)=>Refresh();end.SelectedDateChanged+=(_,_)=>Refresh();groups.SelectionChanged+=(_,_)=>Refresh();Refresh();return p;
    }
    private void Restore()
    {
        if(demo){MessageBox.Show(this,"デモでは復元しません。");return;}
        var dlg=new OpenFileDialog{Filter="KOMU DESK JSON (*.json)|*.json",CheckFileExists=true};
        if(dlg.ShowDialog(this)==true)RestoreFrom(dlg.FileName);
    }
    private void RestoreLocalCopy()
    {
        if(demo){MessageBox.Show(this,"デモでは復元しません。");return;}
        var candidates=StoreRecovery.Candidates(store.PathOnDisk,DateTime.Now);
        if(candidates.Count==0){MessageBox.Show(management??this,"このPCに控えはまだありません。最初に変更を保存した日から、1日1つずつ残します。","KOMU DESK");return;}
        var w=Dialog("このPCの控えから戻す",560,480);var root=new DockPanel{Margin=new Thickness(14)};
        var head=Text("その日の最初の変更前の内容を、直近7日分まで残しています。選んだ後に、置き換える件数を確認できます。",12,false,Muted);head.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var list=new ListBox{FontSize=13,HorizontalContentAlignment=HorizontalAlignment.Stretch,BorderBrush=Line};System.Windows.Automation.AutomationProperties.SetName(list,"戻す控え");
        foreach(var c in candidates)list.Items.Add(new ListBoxItem{Content=new TextBlock{Text=StartupRecovery.Describe(c),Margin=new Thickness(6)}});
        list.SelectedIndex=0;var bar=new WrapPanel{Margin=new Thickness(0,10,0,0)};
        Add(bar,Primary("restore","内容を確認",()=>{if(list.SelectedIndex<0)return;var path=candidates[list.SelectedIndex].Path;w.Close();RestoreFrom(path);}),Tool("close","取消",w.Close));
        DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);root.Children.Add(list);w.Content=root;w.ShowDialog();
    }
    private void RestoreFrom(string file)
    {
        try
        {
            if(!File.Exists(file))throw new InvalidDataException("復元ファイルが見つかりません。");
            if(new FileInfo(file).Length>20_000_000)throw new InvalidDataException("復元ファイルが大きすぎます。");
            var candidate=new LocalStore(file).Load(DateTime.Today);
            GuardYearBoundary(candidate);
            var original=System.Text.Json.JsonSerializer.Serialize(data);
            var w=Dialog("ローカル復元の確認",610,620);w.Owner=management??this;
            var flow=new GuidedFlow("バックアップから復元","通常のJSON復元です。名列・出欠・Google認証とキャッシュは別管理です。",("復元ファイルを確認","選択したバックアップを読み込みました。"),("置き換える内容を確認","現在と復元後の件数を比較します。"),("確認して復元","現在の校務データを置き換えます。今の内容は「復元前の保全」として残します。"));
            flow.Put(flow.First,Text(Path.GetFileName(file),14,true));
            var comparison=new StackPanel();Add(comparison,Text("年度："+data.YearFrom+" ～ "+data.YearTo+" → "+candidate.YearFrom+" ～ "+candidate.YearTo,13,true));
            foreach(var (label,before,after) in new[]{("担当授業",data.Groups.Count,candidate.Groups.Count),("授業実績",data.Actuals.Count,candidate.Actuals.Count),("予定",data.Events.Count,candidate.Events.Count),("タスク",data.Tasks.Count,candidate.Tasks.Count)})Add(comparison,Text(label+"："+before+" → "+after,14));
            flow.Put(flow.Second,comparison);var note=Text("",12,false,Muted);
            var actions=new WrapPanel();Add(actions,ImportAction("確認して復元",()=>{try{if(original!=System.Text.Json.JsonSerializer.Serialize(data))throw new InvalidDataException("編集中にデータが変更されました。開き直してください。");if(MessageBox.Show(w,"現在の校務データを置き換えます。よろしいですか？","復元の最終確認",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;candidate.Display.Placed=data.Display.Placed;candidate.Display.Left=data.Display.Left;candidate.Display.Top=data.Display.Top;StoreRecovery.PreserveBeforeRestore(store.PathOnDisk,DateTime.Now);if(Commit(candidate)){Topmost=candidate.Display.Topmost;day=DateTime.Today;Render();w.Close();}}catch(Exception ex){note.Text=ex is InvalidDataException?ex.Message:"復元できませんでした。";}}),ImportAction("取消",w.Close,false));flow.Put(flow.Third,actions,note);flow.Stage(2);w.Content=flow.View();w.ShowDialog();
        }catch(Exception ex){Error(ex);}
    }
}
