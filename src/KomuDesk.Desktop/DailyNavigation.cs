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
        Add(bar,Tool("calendar-day",DayEditorTitle,()=>modal(()=>EditDay(DateTime.Today))),Tool("calendar","授業なし日をまとめて設定",()=>modal(BulkClosedDays)),Tool("printer","帳票へ",()=>{managementPage="reports";refreshManagement?.Invoke();}));
        Add(header,Text("授業日",24,true),bar);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);root.Children.Add(BuildLedgerContent(false));return root;
    }
    private sealed class ClosedDayRow
    {
        public DateTime Date{get;init;} public string Day{get;init;}=""; public string Status{get;init;}="";public string Events{get;init;}="";public bool Allowed{get;init;}public bool Closed{get;set;}public bool Original{get;init;}
    }
    private void BulkClosedDays()
    {
        var w=Dialog("授業なし日をまとめて設定",950,690);var root=new DockPanel{Margin=new Thickness(12)};var top=new StackPanel();
        var from=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearFrom)};var to=new DatePicker{SelectedDate=SchoolData.ParseDate(data.YearTo)};
        var grid=Table();grid.AutoGenerateColumns=false;grid.SelectionMode=DataGridSelectionMode.Extended;grid.SelectionUnit=DataGridSelectionUnit.FullRow;
        grid.Columns.Add(Col("日付","Day"));grid.Columns.Add(Col("予定","Events"));grid.Columns.Add(Col("授業状況","Status"));var check=CheckCol("授業なし","Closed","Allowed");grid.Columns.Add(check);
        foreach(var c in grid.Columns)c.IsReadOnly=c!=check;
        grid.BeginningEdit+=(_,e)=>{if(e.Row.Item is ClosedDayRow row&&!row.Allowed)e.Cancel=true;};
        var note=Text("",12,false,Muted);var rows=new List<ClosedDayRow>();
        DateTime? shownFrom=null,shownTo=null;bool moving=false;
        bool Dirty()=>rows.Any(x=>x.Closed!=x.Original);
        bool EndEdit()=>grid.CommitEdit(DataGridEditingUnit.Cell,true)&&grid.CommitEdit(DataGridEditingUnit.Row,true);
        bool Load(){if(!EndEdit())return false;if(Dirty()&&MessageBox.Show(w,"保存していない変更を取りやめて、期間を変えますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return false;
            try{if(from.SelectedDate is not DateTime a||to.SelectedDate is not DateTime b||a<SchoolData.ParseDate(data.YearFrom)||b>SchoolData.ParseDate(data.YearTo))throw new ArgumentException("年度内の範囲を選んでください。");var days=new LessonDays(data,DateTime.Now);rows=Agenda.Range(a,b).Select(d=>{var iso=SchoolData.Iso(d);var closed=data.Days.Any(x=>x.Date==iso&&x.Closed);var allowed=SchoolSetup.CanChangeClosed(data,d);var lessons=days.Day(d);return new ClosedDayRow{Date=d,Day=DayText(d),Events=string.Join(" / ",Rows(d,false,days).Where(x=>x.Source is "local" or "google").Select(x=>x.Title)),Status=!allowed?"記録または時限の変更あり（変更できません）":!lessons.Configured?"時間割未設定":lessons.Lessons.Count(x=>x.State!="cancelled")+"コマ",Allowed=allowed,Closed=closed,Original=closed};}).ToList();grid.ItemsSource=rows;shownFrom=a;shownTo=b;note.Text=rows.Count+"日 · 記録や時限の変更がある日は、ここでは変えられません。";}catch(ArgumentException ex){note.Text=ex.Message;}return true;}
        // Changing the period reloads the list; keeping unsaved marks also keeps the period.
        void Period(DateTime? a,DateTime? b){if(moving)return;moving=true;from.SelectedDate=a;to.SelectedDate=b;if(!Load()){from.SelectedDate=shownFrom;to.SelectedDate=shownTo;}moving=false;}
        void Mark(bool closed){if(!EndEdit())return;foreach(var row in grid.SelectedItems.OfType<ClosedDayRow>().Where(x=>x.Allowed))row.Closed=closed;grid.Items.Refresh();}
        var range=new WrapPanel();Add(range,from,Text("～"),to,PeriodPresets((a,b)=>Period(a,b)),Btn("選んだ日を授業なしにする",()=>Mark(true)),Btn("選んだ日を元に戻す",()=>Mark(false)));
        Add(top,Text("授業なし日をまとめて設定",22,true),Text("行を選んで、まとめて「授業なし」にできます。曜日や時程の変更はそのまま残ります。",12,false,Muted),range,note);DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var footer=new WrapPanel();Add(footer,Primary("save","確認して保存",()=>{if(!EndEdit())return;var changed=rows.Where(x=>x.Closed!=x.Original).ToArray();if(changed.Length==0){w.Close();return;}var draft=data.Clone();foreach(var row in changed)if(!SchoolSetup.SetClosedDay(draft,row.Date,row.Closed)){note.Text="保護された日があります。変更は保存していません。";return;}if(MessageBox.Show(w,changed.Length+"日の授業有無設定を変更しますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;if(Commit(draft)){rows.Clear();w.Close();}}),Tool("close","キャンセル",w.Close));DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(grid);ProtectDraft(w,()=>{EndEdit();return Dirty();});w.Content=root;Load();from.SelectedDateChanged+=(_,_)=>Period(from.SelectedDate,to.SelectedDate);to.SelectedDateChanged+=(_,_)=>Period(from.SelectedDate,to.SelectedDate);w.ShowDialog();
    }
}
