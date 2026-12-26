using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private static IEnumerable<DependencyObject> VisualsOf(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in VisualsOf(VisualTreeHelper.GetChild(node,i)))yield return child;}
    private static void ShotOf(Window w,string? screenshot,string name,double scale=1)
    {
        if(screenshot==null)return;w.UpdateLayout();var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth*scale),(int)Math.Ceiling(w.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(w);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=System.IO.File.Create(System.IO.Path.ChangeExtension(screenshot,null)+"-"+name+".png");encoder.Save(file);
    }
    // Fictional teachers only: pick a lesson, see the partners, compare the counts, register, undo.
    internal void CheckSwapUi(string? screenshot=null)
    {
        if(!demo)throw new InvalidOperationException("demo only");
        void Need(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
        T[] All<T>(DependencyObject root) where T:DependencyObject=>VisualsOf(root).OfType<T>().ToArray();
        Button Named(DependencyObject root,string start)=>All<Button>(root).FirstOrDefault(b=>AutomationProperties.GetName(b).StartsWith(start,StringComparison.Ordinal))??throw new InvalidOperationException("not found: "+start);
        bool Has(DependencyObject root,string start)=>All<Button>(root).Any(b=>AutomationProperties.GetName(b).StartsWith(start,StringComparison.Ordinal));
        void Press(DependencyObject root,string start){Named(root,start).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        string Words(DependencyObject root)=>string.Join("|",All<TextBlock>(root).Select(t=>t.Text));
        void InDialog(string title,Action open,Action<Window> steps)
        {
            bool reached=false;Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{var w=Application.Current.Windows.OfType<Window>().Last(x=>x.Title==title&&x.IsVisible);w.UpdateLayout();reached=true;try{steps(w);}finally{if(w.IsVisible)w.Close();}}));
            open();Need(reached,"dialog steps: "+title);
        }
        var original=data;var content=Content;double width=Width,height=Height;
        try
        {
            Width=1040;Height=760;demoStaff=null;swapPick=null;swapNote="";
            // An ordinary week far from the ends of the year.
            var week=Agenda.WeekStart(SchoolData.ParseDate(data.YearFrom).AddDays(70));swapWeek=week;string At(int day,int period)=>ShortDay(week.AddDays(day))+" "+period+"限";
            Content=BuildManagementContent("swap");UpdateLayout();Need(Words(this).Contains("代われる先生が出ます。")&&!Has(this,"交換する "),"first step");ShotOf(this,screenshot,"start");
            int lessons=LessonEngine.Count(data,week,week.AddDays(6),DateTime.Now).Sum(c=>c.Forecast);Press(this,"動かす授業 "+At(1,1));
            Need(Has(this,"選び直す")&&Has(this,"交換する "+At(1,4))&&Has(this,"交換できない "),"partners shown in the week");ShotOf(this,screenshot,"partners");
            // One press shows all three kinds of candidates side by side.
            Need(Has(this,"交換の候補 見本")&&Has(this,"代わってもらう 見本")&&Words(this).Contains("3人で交換"),"candidates of every kind");
            Width=760;UpdateLayout();ShotOf(this,screenshot,"partners-narrow");Width=1040;UpdateLayout();
            Press(this,"交換できない ");Need(swapNote!="","reason for a period that cannot be used");
            InDialog(SwapConfirmTitle,()=>Press(this,"交換する "+At(3,4)),w=>{var text=Words(w);Need(text.Contains("自分")&&text.Contains(" → ")&&text.Contains("この内容で登録"),"confirmation");ShotOf(w,screenshot,"confirm");Named(w,"やめる").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});
            Need(ReferenceEquals(original,data)&&demoStaff!.Swaps.Count==0&&swapPick!=null,"nothing is saved before the confirmation");
            InDialog(SwapConfirmTitle,()=>Press(this,"交換する "+At(3,4)),w=>Named(w,"この内容で登録").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));UpdateLayout();
            Lesson? Mine(int day,int period)=>LessonEngine.Day(data,week.AddDays(day),DateTime.Now).Lessons.SingleOrDefault(l=>l.Period==period);
            Need(demoStaff!.Swaps.Count==1&&Mine(1,1)?.State=="cancelled"&&Mine(3,4)?.State is "estimated" or "remaining","own timetable changed");
            Need(LessonEngine.Count(data,week,week.AddDays(6),DateTime.Now).Sum(c=>c.Forecast)==lessons,"an exchange keeps the number of lessons");Need(Has(this,"取り消す")&&Has(this,"連絡文をコピー")&&Words(this).Contains("登録した交換・代わり"),"registered exchange is listed");
            Need(Has(this,"動かす授業 "+At(3,4))&&!Has(this,"動かす授業 "+At(1,1)),"the week shows the moved lesson");All<Expander>(this).ToList().ForEach(x=>x.IsExpanded=true);UpdateLayout();ShotOf(this,screenshot,"registered");
            Press(this,"取り消す");Need(demoStaff!.Swaps.Count==0&&data.Changes.Count==original.Changes.Count&&Mine(1,1)?.State is "estimated" or "remaining"&&Mine(3,4)==null,"undo");
            // Someone takes the lesson instead.
            Press(this,"動かす授業 "+At(1,1));
            InDialog(SwapConfirmTitle,()=>All<Button>(this).First(b=>AutomationProperties.GetName(b).StartsWith("代わってもらう 見本")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),w=>Named(w,"この内容で登録").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));UpdateLayout();
            Need(LessonEngine.Count(data,week,week.AddDays(6),DateTime.Now).Sum(c=>c.Forecast)==lessons-1,"a cover is one lesson less");UndoSwap(demoStaff!.Swaps.Single().Id);
            // Three people, found from any lesson of the week.
            UpdateLayout();var board=new SwapBoard(data,demoStaff!,DateTime.Now);var (start,length)=board.Around(week);
            var three=Enumerable.Range(0,6).SelectMany(d=>Enumerable.Range(1,6).Select(n=>(Date:week.AddDays(d),Period:n))).First(x=>board.Trios(x.Date,x.Period,start,length).Length>0);
            Press(this,"動かす授業 "+ShortDay(three.Date)+" "+three.Period+"限");ShotOf(this,screenshot,"three");int kept3=board.Count(board.Me,start,start.AddDays(length));
            InDialog(SwapConfirmTitle,()=>Press(this,"3人で交換 "),w=>{Need(Words(w).Contains("と3人で交換"),"three people are named");ShotOf(w,screenshot,"three-confirm");Named(w,"この内容で登録").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});UpdateLayout();
            Need(demoStaff!.Swaps.Single().Kind=="trio"&&Mine((three.Date-week).Days,three.Period)?.State=="cancelled"&&new SwapBoard(data,demoStaff,DateTime.Now).Count(board.Me,start,start.AddDays(length))==kept3,"three people exchange");ShotOf(this,screenshot,"three-registered");
            UndoSwap(demoStaff.Swaps.Single().Id);Need(demoStaff.Swaps.Count==0&&data.Changes.Count==original.Changes.Count,"undo of three people");
            // A day away: what is left, one press to its candidates, and nothing left once someone takes it.
            var soon=Enumerable.Range(1,60).Select(i=>DateTime.Today.AddDays(i)).FirstOrDefault(d=>{var b=new SwapBoard(data,demoStaff,DateTime.Now);return Enumerable.Range(1,6).Any(n=>b.WhyNotMovable(d,n)==null);});
            if(soon!=default)
            {
                swapWeek=soon;swapPick=null;Content=BuildManagementContent("swap");UpdateLayout();Press(this,"不在にする "+ShortDay(soon));int count=new SwapBoard(data,demoStaff,DateTime.Now).Uncovered().Length;
                Need(count>0&&Words(this).Contains($"あと{count}コマ残っています"),"lessons left on a day away");ShotOf(this,screenshot,"away");Press(this,"残っている授業 ");Need(swapPick?.Date==soon&&Has(this,"選び直す"),"from what is left to its candidates");
                if(Has(this,"代わってもらう ")){InDialog(SwapConfirmTitle,()=>Press(this,"代わってもらう "),w=>Named(w,"この内容で登録").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));UpdateLayout();Need(new SwapBoard(data,demoStaff,DateTime.Now).Uncovered().Length==count-1,"one less is left");UndoSwap(demoStaff.Swaps.Single().Id);}
                swapPick=null;refreshManagement?.Invoke();UpdateLayout();Press(this,"不在を取り消す ");Need(demoStaff.Away.Count==0,"no longer away");
            }
            swapWeek=week;swapPick=null;refreshManagement?.Invoke();UpdateLayout();
            // The lesson window leads to the same place.
            var lesson=Mine(1,1)!;InDialog("授業",()=>LessonDetail(lesson),w=>Named(w,"交換・代わり").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));UpdateLayout();Need(managementPage=="swap"&&swapPick==(week.AddDays(1),1),"from a lesson to its exchange");
            // A new table shows my own week before it is used.
            StaffRow Row(int n,string name,params StaffSlot[] slots)=>new(n,new Dictionary<int,string>{[1]="架空教科",[2]=name},slots,new[]{(5,1)},"");
            var sheet=new StaffSheet("架空の表",new[]{1,2},2,1,0,new[]{Row(4,"架空 自分",new(){Day=1,Period=1,Label="1A"},new(){Day=1,Period=2,Label="教科会",Kind="duty"}),Row(5,"見本 花",new StaffSlot{Day=2,Period=1,Label="1A"})});
            demoStaff=null;demoStaff=ReadStaff()!;var kept=demoStaff.MeId;
            InDialog(StaffImportTitle,()=>ReviewStaff(new[]{sheet}),w=>{Need(Words(w).Contains("2人の時間割を読み取りました。")&&Has(w,"授業として数える 教科会"),"what was read");ShotOf(w,screenshot,"import");Named(w,"授業として数える 教科会").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();Need(!Has(w,"授業として数える "),"kind changed with one click");Named(w,"この表を使う").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));});
            Need(demoStaff.Teachers.Count==2&&demoStaff.MeId==kept&&demoStaff.Me!.Slots.Count(s=>s.Kind=="lesson")==2,"new table keeps who I am");
            // Encrypted, read back, and never overwritten when unreadable.
            var dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"komu-staff-"+Guid.NewGuid().ToString("N"));
            try
            {
                var path=System.IO.Path.Combine(dir,"staff-timetable.bin");Need(StaffVault.Load(path)==null,"no table yet");StaffVault.Save(path,demoStaff);StaffVault.Save(path,demoStaff);
                Need(StaffVault.Load(path)!.Teachers.Count==2&&System.IO.File.Exists(path+".previous"),"vault");Need(System.IO.File.ReadAllBytes(path).AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes("MeId"))<0,"vault is encrypted");
                System.IO.File.WriteAllBytes(path,new byte[]{1,2,3});bool refused=false;try{StaffVault.Save(path,demoStaff);}catch(Exception){refused=true;}Need(refused&&System.IO.File.ReadAllBytes(path).Length==3,"unreadable vault is kept");
            }
            finally{if(System.IO.Directory.Exists(dir))System.IO.Directory.Delete(dir,true);}
        }
        finally{data=original;demoStaff=null;swapPick=null;swapWeek=null;swapNote="";Content=content;Width=width;Height=height;UpdateLayout();}
    }
    // Japanese input being converted, and screens enlarged to 150-200%.
    internal void CheckInputAndRoom(string? screenshot=null)
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var original=data;var content=Content;double width=Width,height=Height;var problems=new List<string>();Exception? failure=null;
        void Open(string name,Action open,Action<Window> steps)
        {
            var before=Application.Current.Windows.OfType<Window>().ToHashSet();bool reached=false,over=false;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>
            {
                if(over)return;var w=Application.Current.Windows.OfType<Window>().LastOrDefault(x=>x.IsVisible&&!before.Contains(x));if(w==null)return;reached=true;w.UpdateLayout();
                try{steps(w);}catch(Exception e){failure=e;}
                finally{data=original;w.Closing+=(_,e)=>e.Cancel=false;if(w.IsVisible)w.Close();}
            }));
            open();over=true;if(failure!=null)throw failure;if(!reached)problems.Add(name+"：開きません");
        }
        // A button is reachable when it is inside the window or in something that scrolls to it.
        void Reachable(string name,FrameworkElement root)
        {
            root.UpdateLayout();
            foreach(var b in VisualsOf(root).OfType<ButtonBase>().Where(b=>b.IsVisible&&b.ActualWidth>0&&b.TemplatedParent==null))
            {
                bool sideways=false,down=false;for(DependencyObject? up=VisualTreeHelper.GetParent(b);up!=null;up=ReferenceEquals(up,root)?null:VisualTreeHelper.GetParent(up))if(up is ScrollViewer s){sideways|=s.HorizontalScrollBarVisibility!=ScrollBarVisibility.Disabled;down|=s.VerticalScrollBarVisibility!=ScrollBarVisibility.Disabled;}
                var box=b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize));
                if(!sideways&&(box.Left<-1||box.Right>root.ActualWidth+1)||!down&&(box.Top<-1||box.Bottom>root.ActualHeight+1))problems.Add(name+"："+(AutomationProperties.GetName(b) is {Length:>0} label?label:b.Content?.ToString())+$" {box.Left:0},{box.Top:0}-{box.Right:0},{box.Bottom:0} / {root.ActualWidth:0}x{root.ActualHeight:0}");
            }
        }
        var today=DateTime.Today;var lesson=Enumerable.Range(0,14).SelectMany(i=>LessonEngine.Day(data,today.AddDays(i),DateTime.Now).Lessons).First();
        var windows=new (string Name,Action Open)[]
        {
            ("予定を追加",()=>EditAgendaEvent(today)),("タスクを追加",()=>EditAgendaTask(null)),("1日だけ変更",()=>EditDay(today)),("この時限を変更",()=>EditLedgerSlot(today,2)),("授業",()=>LessonDetail(lesson)),("1日の一覧",()=>OpenDayDetail(today)),
            ("週間時間割",PaintWeekly),("担当授業",RegisterGroups),("授業なし日",BulkClosedDays),("特別時程",SpecialProfiles),("年度・表示",Year),("表示設定",DisplayOptions),("アイコン",TraySettings),("学年・組",()=>SchoolMasterSettings(null)),("クラス登録",ClassSetupWizard),("名前の変更",()=>ChooseMe(ReadStaff()!)),
            ("出欠簿",()=>OpenAttendance(lesson))
        };
        try
        {
            // While a word is being converted, Enter and Esc belong to the IME.
            foreach(var (name,open) in windows.Take(5))Open(name,open,w=>
            {
                var fields=VisualsOf(w).OfType<TextBox>().Where(t=>t.IsVisible).Cast<UIElement>().DefaultIfEmpty(w).ToArray();
                foreach(var field in fields)foreach(var routed in new[]{Keyboard.PreviewKeyDownEvent,Keyboard.KeyDownEvent})field.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(field)!,0,Key.ImeProcessed){RoutedEvent=routed});
                if(!w.IsVisible||!ReferenceEquals(data,original))problems.Add(name+"：変換中のキーで保存か終了をしました");
            });
            // 1366x768 at 150% and 1920x1080 at 200%, less the taskbar.
            foreach(var room in new[]{new Size(910,472),new Size(960,500),new Size(683,344)})
            {
                roomForCheck=room;foreach(var (name,open) in windows)Open(name,open,w=>{Reachable(name+$"({room.Width:0})",(FrameworkElement)w.Content);if(room.Width<700&&name is "予定を追加" or "1日だけ変更")ShotOf(w,screenshot,"small-"+(name=="予定を追加"?"event":"day"),2);});
            }
            roomForCheck=null;
            foreach(var page in ManagementGroups.SelectMany(g=>g.Pages))
            {
                Content=null;Width=910;Height=472;Content=BuildManagementContent(page.Id);UpdateLayout();Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);Reachable(page.Label+"(910)",(FrameworkElement)Content);if(page.Id is "swap" or "calendar")ShotOf(this,screenshot,"small-"+page.Id,1.5);
            }
        }
        finally{roomForCheck=null;data=original;Content=content;Width=width;Height=height;UpdateLayout();}
        if(problems.Count>0)throw new InvalidOperationException(string.Join(" / ",problems.Distinct().Take(30)));
    }
}
