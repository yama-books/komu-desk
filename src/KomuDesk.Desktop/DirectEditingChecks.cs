using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    // Fictional data only: one click opens the thing that was clicked, and leaving a dialog changes nothing.
    internal void CheckDirectEditing(string? screenshot=null)
    {
        if(!demo)throw new InvalidOperationException("demo only");
        void Need(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        T? Try<T>(DependencyObject root,string name) where T:FrameworkElement=>Walk(root).OfType<T>().FirstOrDefault(x=>AutomationProperties.GetName(x)==name);
        T Find<T>(DependencyObject root,string name) where T:FrameworkElement=>Try<T>(root,name)??throw new InvalidOperationException("not found: "+name);
        void Press(Button b){Need(b.IsEnabled,"disabled: "+AutomationProperties.GetName(b));b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        void Click(string name){Press(Find<Button>(this,name));UpdateLayout();}
        void Shot(Window w,string name)
        {
            if(screenshot==null||w.Content is not FrameworkElement view)return;w.UpdateLayout();
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth),(int)Math.Ceiling(w.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(w);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var file=System.IO.File.Create(System.IO.Path.ChangeExtension(screenshot,null)+"-"+name+".png");encoder.Save(file);
        }
        // Runs the steps inside the modal window that the action opens.
        void InDialog(string title,Action open,Action<Window> steps)
        {
            bool reached=false; // a failed step surfaces through the dialog and ends the check
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var w=Application.Current.Windows.OfType<Window>().LastOrDefault(x=>x.Title==title&&x.IsVisible);
                if(w==null)throw new InvalidOperationException("dialog not opened: "+title);w.UpdateLayout();reached=true;steps(w);
            }));
            open();Need(reached,"dialog steps: "+title);UpdateLayout();
        }
        var original=data;var content=Content;var page=managementPage;var date0=agendaDate;var focus=focusBook;
        try
        {
            // The day editor previews the result, and only "save" writes it.
            var date=Enumerable.Range(0,14).Select(i=>DateTime.Today.AddDays(i)).First(d=>LessonEngine.Day(data,d,DateTime.Now).Lessons.Count(l=>l.State!="confirmed")>=2);var iso=SchoolData.Iso(date);
            var target=LessonEngine.Day(data,date,DateTime.Now).Lessons.First(l=>l.State!="confirmed");string slot=SlotEditorTitle+" "+target.Period+"限";
            InDialog(DayEditorTitle,()=>EditDay(date),w=>{
                Press(Find<Button>(w,"授業なし"));w.UpdateLayout();Need(AutomationProperties.GetItemStatus(Find<Button>(w,"授業なし"))=="選択中","closed choice shown");Need(ReferenceEquals(data,original),"preview wrote data");
                Press(Find<Button>(w,"授業あり"));w.UpdateLayout();
                InDialog(SlotEditorTitle,()=>Press(Find<Button>(w,slot)),s=>{Press(Find<Button>(s,"休講"));Press(Find<Button>(s,"決定"));});
                w.UpdateLayout();Shot(w,"day");Need(ReferenceEquals(data,original),"slot decision wrote data");Need(Walk(Find<Button>(w,slot)).OfType<TextBlock>().Any(t=>t.Text.Contains("休講")),"slot preview");
                Press(Find<Button>(w,"保存"));
            });
            Need(data.Changes.Any(x=>x.Date==iso&&x.Period==target.Period&&x.Action=="cancel"),"slot change saved");Need(LessonEngine.Day(data,date,DateTime.Now).Lessons.Single(l=>l.Period==target.Period).State=="cancelled","cancelled lesson");
            InDialog(DayEditorTitle,()=>EditDay(date),w=>{Press(Find<Button>(w,"時間割どおりに戻す"));w.UpdateLayout();Press(Find<Button>(w,"保存"));});
            Need(!data.Changes.Any(x=>x.Date==iso)&&!data.Days.Any(x=>x.Date==iso),"back to the timetable");
            InDialog(DayEditorTitle,()=>EditDay(date),w=>{var limit=Find<ComboBox>(w,"何限まで");limit.SelectedValue="1";w.UpdateLayout();Press(Find<Button>(w,"保存"));});
            Need(data.Days.Single(x=>x.Date==iso).MaxPeriod==1,"shortened day");data=original;

            // On the timetable a lesson opens the lesson and an empty cell adds one.
            agendaDate=date;Content=BuildManagementContent("timetable");UpdateLayout();
            InDialog("授業",()=>Click("授業 "+DayText(date)+" "+target.Period+"限"),w=>{Shot(w,"lesson");Find<Button>(w,"この時限を変更");w.Close();});
            var empty=Walk(this).OfType<Button>().First(b=>AutomationProperties.GetName(b).StartsWith("授業を入れる "));
            InDialog(SlotEditorTitle,()=>Press(empty),w=>{Shot(w,"slot");Find<ComboBox>(w,"授業");Press(Find<Button>(w,"キャンセル"));});
            Need(ReferenceEquals(data,original),"cancel changed data");
            agendaDate=date.AddDays(70);Content=BuildManagementContent("timetable");UpdateLayout();Click("今週");Need(agendaDate==DateTime.Today,"this week");

            // Repeated entries are ordinary entries; one save makes them, one choice removes them.
            var first=DateTime.Today;int before=data.Events.Count;bool closed=false;
            Content=EventEditor(first,null,()=>closed=true);UpdateLayout();Find<TextBox>(this,"予定名").Text="架空くり返し検査";var bell=SchoolSetup.BellsFor(data,data.Days.Find(x=>x.Date==SchoolData.Iso(first)),first).OrderBy(b=>b.Number).First();
            Click(bell.Number+"限");Find<ComboBox>(this,"くり返し").SelectedValue="week";UpdateLayout();Find<DatePicker>(this,"いつまで").SelectedDate=first.AddDays(21);UpdateLayout();Shot(this,"repeat");Click("保存");
            var made=data.Events.Where(e=>e.Title=="架空くり返し検査").ToArray();Need(closed&&data.Events.Count==before+4&&made.Length==4&&made.All(e=>e.Time==bell.Start&&e.EndTime==bell.End),"weekly entries");
            InDialog("予定の削除",()=>DeleteEvent(made[1].Id),w=>{Shot(w,"delete");Press(Find<Button>(w,"キャンセル"));});Need(data.Events.Count==before+4,"delete cancelled");
            InDialog("予定の削除",()=>DeleteEvent(made[1].Id),w=>Press(Find<Button>(w,"この日だけ削除")));Need(data.Events.Count==before+3,"one entry deleted");
            InDialog("予定の削除",()=>DeleteEvent(made[2].Id),w=>Press(Find<Button>(w,"この日以降の2件を削除")));Need(data.Events.Count==before+1&&data.Events.Any(e=>e.Id==made[0].Id),"later entries deleted");data=original;

            // Dates in tables are chosen, not typed.
            InDialog("タスクの一括編集",Tasks,w=>{var picker=Walk(w).OfType<DatePicker>().First();picker.SelectedDate=DateTime.Today.AddDays(9);Shot(w,"tasks");Press(Find<Button>(w,"保存"));});
            Need(data.Tasks.Any(t=>t.Due==SchoolData.Iso(DateTime.Today.AddDays(9))),"picked due date");data=original;

            // Period buttons, exam dates and the timer page.
            Content=BuildManagementContent("counts");UpdateLayout();Click("今月");Need(countFrom==Agenda.MonthStart(DateTime.Today)||countFrom==SchoolData.ParseDate(data.YearFrom),"month range applied");Click("年度全体");Need(countFrom==SchoolData.ParseDate(data.YearFrom)&&countTo==SchoolData.ParseDate(data.YearTo),"year range applied");
            var exam=data.Clone();exam.AutoAcademicEnabled=true;exam.Events.Add(new LocalEvent{Title="期末考査開始",Date=SchoolData.Iso(DateTime.Today.AddDays(3))});exam.Events.Add(new LocalEvent{Title="期末考査終了",Date=SchoolData.Iso(DateTime.Today.AddDays(6))});data=exam;ApplyAutomatic(data);
            Content=BuildManagementContent("exams");UpdateLayout();Need(Walk(this).OfType<Button>().Any(b=>AutomationProperties.GetName(b).StartsWith("考査の日を開く ")),"exam dates");Width=1040;Height=720;UpdateLayout();Shot(this,"exams");data=original;
            Content=BuildManagementContent("timer");UpdateLayout();Find<Button>(this,"新しいタイマー");
        }
        finally{data=original;Content=content;managementPage=page;agendaDate=date0;focusBook=focus;countFrom=countTo=null;Render();UpdateLayout();}
    }
}
