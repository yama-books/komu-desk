using System.Windows;
using System.Windows.Controls;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private void OpenGoogleDay(DateTime date)
    {
        if(demo)return;
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://calendar.google.com/calendar/r/day/"+date.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture)){UseShellExecute=true});}catch(Exception ex){Error(ex);}
    }
    private FrameworkElement BuildLessonDaysPage(Action<Action> modal)
    {
        var root=new DockPanel();var header=new StackPanel();var bar=new WrapPanel();
        Add(bar,Tool("calendar","授業なし日を一括設定",()=>modal(BulkClosedDays)),Tool("edit","日別時間割を変更",()=>modal(()=>EditDay(agendaDate))),Tool("printer","帳票へ",()=>{managementPage="reports";refreshManagement?.Invoke();}));
        Add(header,Text("授業日",24,true),bar);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);root.Children.Add(BuildLedgerContent(false));return root;
    }
    private sealed class ClosedDayRow
    {
        public DateTime Date{get;init;} public string Day{get;init;}=""; public string Status{get;init;}="";public string Events{get;init;}="";public bool Allowed{get;init;}public bool Closed{get;set;}public bool Original{get;init;}
    }
    private void BulkClosedDays()
    {
        var w=Dialog("授業なし日を一括設定",950,690);var root=new DockPanel{Margin=new Thickness(12)};var top=new StackPanel();
        var from=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearFrom)};var to=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearTo)};
        var grid=Table();grid.AutoGenerateColumns=false;grid.SelectionMode=DataGridSelectionMode.Extended;grid.SelectionUnit=DataGridSelectionUnit.FullRow;
        grid.Columns.Add(Col("日付","Day"));grid.Columns.Add(Col("予定","Events"));grid.Columns.Add(Col("授業状況","Status"));var check=CheckCol("授業なし","Closed");grid.Columns.Add(check);
        foreach(var c in grid.Columns)c.IsReadOnly=c!=check;
        grid.BeginningEdit+=(_,e)=>{if(e.Row.Item is ClosedDayRow row&&!row.Allowed)e.Cancel=true;};
        var note=Text("",12,false,Muted);var rows=new List<ClosedDayRow>();
        bool Dirty()=>rows.Any(x=>x.Closed!=x.Original);
        bool EndEdit()=>grid.CommitEdit(DataGridEditingUnit.Cell,true)&&grid.CommitEdit(DataGridEditingUnit.Row,true);
        void Load(){if(!EndEdit())return;if(Dirty()&&MessageBox.Show(w,"未保存の変更を破棄して表示範囲を変えますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            try{if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime b||a<SchoolData.ParseDate(data.YearFrom)||b>SchoolData.ParseDate(data.YearTo))throw new ArgumentException("年度内の範囲を選んでください。");rows=Agenda.Range(a,b).Select(d=>{var iso=SchoolData.Iso(d);var closed=data.Days.Any(x=>x.Date==iso&&x.Closed);var allowed=SchoolSetup.CanChangeClosed(data,d);var lessons=LessonEngine.Day(data,d,DateTime.Now);return new ClosedDayRow{Date=d,Day=DayText(d),Events=string.Join(" / ",Rows(d,false).Where(x=>x.Source is "local" or "google").Select(x=>x.Title)),Status=!allowed?"実績・個別変更あり（保護）":!lessons.Configured?"時間割未設定":lessons.Lessons.Count(x=>x.State!="cancelled")+"コマ",Allowed=allowed,Closed=closed,Original=closed};}).ToList();grid.ItemsSource=rows;note.Text=rows.Count+"日 · 確定実績・個別置換のある日は保護";}catch(Exception ex){Error(ex);}}
        void Mark(bool closed){if(!EndEdit())return;foreach(var row in grid.SelectedItems.OfType<ClosedDayRow>().Where(x=>x.Allowed))row.Closed=closed;grid.Items.Refresh();}
        var range=new WrapPanel();Add(range,from,Text("～"),to,Btn("表示",Load),Btn("選択日を授業なし",()=>Mark(true)),Btn("選択日を通常判定に戻す",()=>Mark(false)));
        Add(top,Text("授業なし日を一括設定",22,true),Text("行を複数選択して一括変更できます。全休だけを変更し、他の時程・曜日設定は保持します。",12,false,Muted),range,note);DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var footer=new WrapPanel();Add(footer,Primary("save","確認して保存",()=>{if(!EndEdit())return;var changed=rows.Where(x=>x.Closed!=x.Original).ToArray();if(changed.Length==0){w.Close();return;}var draft=data.Clone();foreach(var row in changed)if(!SchoolSetup.SetClosedDay(draft,row.Date,row.Closed)){note.Text="保護された日があります。変更は保存していません。";return;}if(MessageBox.Show(w,changed.Length+"日の授業有無設定を変更しますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;if(Commit(draft)){rows.Clear();w.Close();}}),Tool("close","取消",w.Close));DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(grid);ProtectDraft(w,()=>{EndEdit();return Dirty();});w.Content=root;Load();w.ShowDialog();
    }
}
