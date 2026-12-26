using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    // Fictional data only: faults, a second start, shutting down, a missing store, and the small helpers of the forms.
    internal void CheckLifetime(string? screenshot=null)
    {
        if(!demo)throw new InvalidOperationException("demo only");
        void Need(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        T Find<T>(DependencyObject root,string name) where T:FrameworkElement=>Walk(root).OfType<T>().FirstOrDefault(x=>AutomationProperties.GetName(x)==name)??throw new InvalidOperationException("not found: "+name);
        void Press(DependencyObject root,string name)=>Find<Button>(root,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Pump()=>Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        void Shot(Window w,string name)
        {
            if(screenshot==null)return;w.UpdateLayout();var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth),(int)Math.Ceiling(w.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(w);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=System.IO.File.Create(System.IO.Path.ChangeExtension(screenshot,null)+"-"+name+".png");encoder.Save(file);
        }
        void InDialog(string title,Action open,Action<Window> steps)
        {
            bool reached=false;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{var w=Application.Current.Windows.OfType<Window>().Last(x=>x.Title==title&&x.IsVisible);w.UpdateLayout();reached=true;steps(w);}));
            open();Need(reached,"dialog steps: "+title);
        }
        // Three faults are reported; a fourth within a minute ends the app; a fault while reporting is not stacked.
        var at=DateTime.Today;var shown=new List<string>();int stops=0;FaultGuard? guard=null;
        guard=new(message=>{shown.Add(message);guard!.Handle(new InvalidOperationException("nested"));},()=>stops++,()=>at);
        for(int i=0;i<3;i++)guard.Handle(new NullReferenceException("架空の氏名"));Need(shown.Count==3&&stops==0,"fault report");Need(shown.All(x=>!x.Contains("架空の氏名")),"fault text leaks data");
        at=at.AddMinutes(2);guard.Handle(new NullReferenceException());Need(stops==0,"old faults forgotten");for(int i=0;i<3;i++)guard.Handle(new NullReferenceException());Need(stops==1,"repeated faults end the app");
        var name=@"Local\KomuDesk.Check."+Guid.NewGuid().ToString("N");Need(!SecondStart.Signal(name),"signal without a listener");
        using(var listener=SecondStart.Listen(name)){Need(SecondStart.Signal(name)&&listener.WaitOne(0),"second start signal");Need(!listener.WaitOne(0),"signal is used once");}

        var original=data;var clock=Clock;var content=Content;
        try
        {
            // A vanished store offers its copies, a fresh start, and leaving.
            var gone=StartupRecovery.Build(new[]{new RecoveryCandidate("fictional","日ごとの控え",DateTime.Now,data)},out var copies,true);gone.WindowStartupLocation=WindowStartupLocation.CenterScreen;gone.ShowActivated=false;gone.Show();gone.UpdateLayout();Shot(gone,"missing");
            Need(copies.SelectedIndex==0&&new[]{"何もせず閉じる","新しく始める","この控えで起動"}.All(x=>Walk(gone).OfType<Button>().Any(b=>Equals(b.Content,x))),"missing store choices");gone.Close();

            // Windows may close the app unless something typed would be lost.
            Need(EndSession(),"clean shutdown refused");
            InDialog("予定を追加",()=>EditAgendaEvent(DateTime.Today),w=>{Need(InDialogNow(),"open dialog not noticed");Need(EndSession(),"untouched form blocks shutdown");Find<TextBox>(w,"予定名").Text="架空の入力途中";Need(!EndSession(),"typed input would be lost");Find<TextBox>(w,"予定名").Text="";w.Close();});
            Need(!InDialogNow()&&drafts.Count==0,"closed form still tracked");

            // Moving the start keeps the length; an end that was changed too is left alone.
            var entry=new LocalEvent{Title="架空の会議",Date=SchoolData.Iso(DateTime.Today),Time="09:00",EndTime="10:00"};var with=data.Clone();with.Events.Add(entry);data=with;
            InDialog("予定を編集",()=>EditAgendaEvent(DateTime.Today,entry.Id),w=>
            {
                var start=Find<ComboBox>(w,"開始時刻");var end=Find<ComboBox>(w,"終了時刻（任意）");
                end.Text="";end.IsDropDownOpen=true;Pump();var view=Walk(((Popup)end.Template.FindName("PART_Popup",end)).Child).OfType<ScrollViewer>().First();Need(Math.Abs(view.VerticalOffset-36)<0.5,"end list starts at the start time: "+view.VerticalOffset);end.IsDropDownOpen=false;Pump();
                end.Text="10:00";end.IsDropDownOpen=true;Pump();end.IsDropDownOpen=false;Pump();start.Text="13時半";Press(w,"保存");
            });
            var moved=data.Events.Single(e=>e.Id==entry.Id);Need(moved.Time=="13:30"&&moved.EndTime=="14:30","length kept: "+moved.Time+"-"+moved.EndTime);
            InDialog("予定を編集",()=>EditAgendaEvent(DateTime.Today,entry.Id),w=>{Find<ComboBox>(w,"開始時刻").Text="9:00";Find<ComboBox>(w,"終了時刻（任意）").Text="9:20";Press(w,"保存");});
            moved=data.Events.Single(e=>e.Id==entry.Id);Need(moved.Time=="09:00"&&moved.EndTime=="09:20","chosen end replaced: "+moved.EndTime);

            // A list that cannot be saved names the row.
            var many=data.Clone();for(int i=1;i<=5;i++)many.Tasks.Add(new Todo{Title="架空"+i});data=many;int row=many.Tasks.Count-1;
            InDialog("タスクの一括編集",Tasks,w=>
            {
                var grid=Walk(w).OfType<DataGrid>().First();((Todo)grid.Items[row-1]).Title="";Walk(w).OfType<Button>().First(b=>AutomationProperties.GetName(b)=="保存").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
                var problem=Find<TextBlock>(w,"確認が必要な行");Need(w.IsVisible&&problem.IsVisible&&problem.Text.StartsWith(row+"行目")&&ReferenceEquals(grid.SelectedItem,grid.Items[row-1]),"row not named: "+problem.Text);Shot(w,"row");
                ((Todo)grid.Items[row-1]).Title="架空の直した題名";Walk(w).OfType<Button>().First(b=>AutomationProperties.GetName(b)=="保存").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Need(data.Tasks[row-1].Title=="架空の直した題名","corrected list saved");

            // After the last day of the year the desk points to the next year.
            data=original;Content=content;var next=SchoolData.ParseDate(data.YearTo).AddDays(1).AddHours(9);
            Clock=()=>next.AddDays(-1);Render();UpdateLayout();Need(!Walk(momentHost).OfType<Button>().Any(b=>AutomationProperties.GetName(b)=="新年度を開始"),"next year offered too early");
            Clock=()=>next;Render();UpdateLayout();Find<Button>(momentHost,"新年度を開始");Need(Walk(momentHost).OfType<TextBlock>().Any(t=>t.Text=="年度が終わりました"),"end of the year");Shot(this,"year");
        }
        finally{data=original;Clock=clock;Content=content;day=DateTime.Today;Render();UpdateLayout();}
    }
}
