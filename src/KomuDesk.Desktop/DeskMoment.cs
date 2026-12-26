using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
// One card that answers "what now?". Its shape follows the day; the cat follows it too.
internal sealed partial class DeskWindow
{
    internal Func<DateTime> Clock=()=>DateTime.Now;
    internal void RefreshClock()=>Render();
    internal void CheckDeskReview()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        void Need(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        T? Try<T>(string name) where T:FrameworkElement=>Walk(this).OfType<T>().FirstOrDefault(x=>AutomationProperties.GetName(x)==name);
        void Press(System.Windows.Controls.Primitives.ButtonBase b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        var clock=Clock;var original=data;
        try
        {
            var date=Enumerable.Range(0,7).Select(i=>DateTime.Today.AddDays(i)).First(d=>LessonEngine.Day(data,d,d).Lessons.Count>=3);
            var lessons=LessonEngine.Day(data,date,date).Lessons;day=date;
            void At(string time,int minutes){var value=date.Add(SchoolData.ParseTime(time)).AddMinutes(minutes);Clock=()=>value;Render();UpdateLayout();}
            bool Shows(string text)=>Walk(momentHost).OfType<TextBlock>().Any(t=>t.Text.Contains(text));
            At(lessons[0].Start,-30);Need(Shows("次の授業まで")&&Shows("30分")&&Equals(widgetCat!.Tag,0),"before lesson");
            At(lessons[0].Start,10);Need(Shows("授業中")&&Equals(widgetCat!.Tag,9)&&Try<Button>("この授業の出欠簿")!=null,"during lesson");
            At(lessons[^1].End,5);string bulk=$"今日の{lessons.Count}コマを実施済みにする";
            Press(Try<Button>(bulk)??throw new InvalidOperationException("record button"));Need(data.Actuals.Count(a=>a.Date==SchoolData.Iso(date)&&a.Held)==lessons.Count,"record today");Need(Try<Button>(bulk)==null,"record button stays");
            Press(Try<Button>("元に戻す")??throw new InvalidOperationException("undo"));Need(data.Actuals.Count==original.Actuals.Count&&Try<Button>("元に戻す")==null,"undo records");
            var name=lessons[0].Period+"限 実施済み切替";var box=Try<CheckBox>(name)!;box.IsChecked=true;Press(box);Need(data.Actuals.Count==original.Actuals.Count+1&&Try<CheckBox>(name)!.IsChecked==true,"lesson check");Need(Try<Button>("元に戻す")!=null&&Try<Button>($"今日の{lessons.Count-1}コマを実施済みにする")!=null,"undo next to the remaining lessons");
            box=Try<CheckBox>(name)!;box.IsChecked=false;Press(box);Need(data.Actuals.Count==original.Actuals.Count&&Try<CheckBox>(name)!.IsChecked==false,"lesson uncheck");
            var many=data.Clone();for(int i=0;i<12;i++)many.Tasks.Add(new Todo{Title="架空の後日タスク"+i,Due=SchoolData.Iso(date.AddDays(20+i))});Need(Commit(many),"add tasks");UpdateLayout();
            Need(Try<CheckBox>("架空の後日タスク5 完了切替")==null,"later tasks folded");Press(Try<Button>("急がないタスクの表示切替")!);Need(Try<CheckBox>("架空の後日タスク5 完了切替")!=null,"later tasks open");Press(Try<Button>("急がないタスクの表示切替")!);
            Width=280;Height=560;UpdateLayout();foreach(var b in Walk(momentHost).OfType<Button>())Need(b.TranslatePoint(new Point(b.ActualWidth,0),this).X<=ActualWidth+1,"narrow moment overflow");
            ToggleMini();UpdateLayout();Need(Shows("次の授業")&&momentHost.TranslatePoint(new Point(0,momentHost.ActualHeight),this).Y<=ActualHeight+1,"mini moment clipped");ToggleMini();Width=370;Height=740;UpdateLayout();
        }
        finally{Clock=clock;data=original;day=DateTime.Today;recordedActuals=Array.Empty<string>();Render();UpdateLayout();}
    }
    private Image? widgetCat;
    private string[] recordedActuals=Array.Empty<string>();
    private static string Span(TimeSpan left)
    {
        int minutes=Math.Max(0,(int)Math.Ceiling(left.TotalMinutes));return minutes>=60?$"{minutes/60}時間{(minutes%60==0?"":minutes%60+"分")}":$"{minutes}分";
    }
    private static string NearDay(DateTime date,DateTime now)=>(date.Date-now.Date).Days switch{0=>"今日",1=>"明日",_=>DayText(date)};
    private static int CatFor(DayPhase phase)=>phase switch{DayPhase.InLesson=>9,DayPhase.Free=>7,DayPhase.After or DayPhase.NoLessons=>2,_=>0};
    private void UpdateCat(DayPhase phase)
    {
        if(widgetCat==null)return;int id=CatFor(phase);
        if(Equals(widgetCat.Tag,id))return;widgetCat.Tag=id;widgetCat.Source=id==0?AssetIcon("cat",48).Source:TrayWindowImage(id,128);
    }
    private FrameworkElement MomentView(DateTime now,DayMoment moment)
    {
        var lesson=moment.Focus;bool yearOver=string.CompareOrdinal(SchoolData.Iso(now),data.YearTo)>0;
        DateTime Time(string value)=>now.Date.Add(SchoolData.ParseTime(value));
        var (caption,big)=moment.Phase switch
        {
            DayPhase.InLesson=>("授業中","あと "+Span(Time(lesson!.End)-now)),
            DayPhase.Free=>("空き時間","あと "+Span(Time(lesson!.Start)-now)),
            DayPhase.Before or DayPhase.Between=>("次の授業まで",Span(Time(lesson!.Start)-now)),
            _=>moment.Following is {} next?("次の授業 · "+NearDay(next.Date,now),lesson!.Start):("",yearOver?"年度が終わりました":"授業の予定なし")
        };
        var stack=new StackPanel();if(caption!="")stack.Children.Add(Text(caption,11,false,Muted));
        stack.Children.Add(Text(big,lesson==null?15:24,true,lesson==null?Muted:Ink));
        if(lesson!=null)
        {
            var labels=new WrapPanel{Margin=new Thickness(0,3,0,0)};AddGroupLabels(labels,lesson.GroupId);stack.Children.Add(labels);
            var later=moment.Phase==DayPhase.InLesson&&moment.Next!=null?"　次 "+moment.Next.Period+"限 "+moment.Next.Start:moment.Following is {} f&&f.Lessons.Count>1?"　ほか"+(f.Lessons.Count-1)+"コマ":"";
            stack.Children.Add(Text($"{lesson.Period}限  {lesson.Start}–{lesson.End}{later}",11,false,Muted));
        }
        var row=new DockPanel();
        var tools=Horizontal();tools.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(tools,Dock.Right);row.Children.Add(tools);
        if(moment.Next!=null&&moment.Current==null)tools.Children.Add(Tool("clock","次の授業までタイマー",OpenFocusForNextLesson,false));
        if(moment.Current!=null)tools.Children.Add(Tool("spreadsheet","この授業の出欠簿",()=>OpenAttendance(moment.Current),false));
        if(lesson==null)row.Children.Add(stack);
        else{var open=WidgetButton(stack,"授業を開く",()=>LessonDetail(lesson),false);open.HorizontalContentAlignment=HorizontalAlignment.Left;open.Padding=new Thickness(4,1,4,1);row.Children.Add(open);}
        var content=new StackPanel();content.Children.Add(row);
        var tone=lesson==null?null:ToneFor(new AgendaRow(now,"lesson","","",lesson.Start,2,"remaining",lesson));
        if(moment.Current is {} active)
        {
            double total=Math.Max(1,(Time(active.End)-Time(active.Start)).TotalMinutes),done=Math.Clamp((now-Time(active.Start)).TotalMinutes,0,total);
            var bar=new Grid{Height=5,Margin=new Thickness(4,5,4,2)};bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(done,GridUnitType.Star)});bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(total-done,GridUnitType.Star)});
            var track=new Border{Background=Line,CornerRadius=new CornerRadius(2.5)};Grid.SetColumnSpan(track,2);bar.Children.Add(track);bar.Children.Add(new Border{Background=tone!.Accent,CornerRadius=new CornerRadius(2.5)});content.Children.Add(bar);
        }
        if(moment.Phase==DayPhase.After&&moment.Unconfirmed>0)
        {
            var record=Primary("check",$"今日の{moment.Unconfirmed}コマを実施済みにする",()=>RecordHeld(LessonRecords.Pending(data,now,now,now)));record.HorizontalAlignment=HorizontalAlignment.Stretch;record.Margin=new Thickness(2,6,2,0);content.Children.Add(record);
        }
        if(yearOver){var next=Primary("calendar","新年度を開始",()=>{NextYear();refreshManagement?.Invoke();});next.HorizontalAlignment=HorizontalAlignment.Stretch;next.Margin=new Thickness(2,6,2,0);content.Children.Add(next);}
        if((DeleteUndoBar()??UndoBar()) is {} undo)content.Children.Add(undo);
        return new Border{Background=moment.Current!=null?tone!.Fill:White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(8,7,8,8),Child=content};
    }
    private void RecordHeld(IReadOnlyList<Lesson> lessons)
    {
        if(lessons.Count==0)return;
        var draft=data.Clone();
        try{foreach(var lesson in lessons)LessonEngine.Confirm(draft,lesson,true,lesson.Note);}catch(Exception e){Error(e);return;}
        var keys=lessons.Select(l=>(l.Date,l.Period)).ToHashSet();var before=recordedActuals;
        recordedActuals=draft.Actuals.Where(a=>keys.Contains((a.Date,a.Period))).Select(a=>JsonSerializer.Serialize(a)).ToArray();
        if(!Commit(draft))recordedActuals=before;else refreshManagement?.Invoke();
    }
    // Undo is offered only while every record is exactly as the button left it.
    private bool CanUndoRecords()
    {
        if(recordedActuals.Length==0)return false;
        var current=data.Actuals.Select(a=>JsonSerializer.Serialize(a)).ToHashSet();
        if(recordedActuals.All(current.Contains))return true;
        recordedActuals=Array.Empty<string>();return false;
    }
    private FrameworkElement? UndoBar()
    {
        if(!CanUndoRecords())return null;
        return UndoRow("check",recordedActuals.Length+"コマを実施済みにしました",UndoRecords);
    }
    private void UndoRecords()
    {
        if(!CanUndoRecords()){Render();return;}
        var draft=data.Clone();var remove=recordedActuals.ToHashSet();draft.Actuals.RemoveAll(a=>remove.Contains(JsonSerializer.Serialize(a)));
        if(!Commit(draft))return;
        recordedActuals=Array.Empty<string>();Render();refreshManagement?.Invoke();
    }
    private bool WithdrawRecord(Lesson lesson,Window owner,bool ask)
    {
        var draft=data.Clone();
        try
        {
            var returned=LessonRecords.Withdraw(draft,lesson.Date,lesson.Period,DateTime.Now);
            bool same=returned!=null&&returned.GroupId==lesson.GroupId&&returned.Start==lesson.Start&&returned.End==lesson.End&&returned.Kind==lesson.Kind;
            if(ask||!same||!string.IsNullOrWhiteSpace(lesson.Note)&&returned?.Note!=lesson.Note)
            {
                var message=(same?"記録を取り消しますか？":returned==null?"記録を取り消すと、この時限の授業はなくなります。":"記録を取り消すと、今の時間割の授業に変わります。\n→ "+data.GroupName(returned.GroupId)+"  "+returned.Start+"–"+returned.End)+(string.IsNullOrWhiteSpace(lesson.Note)?"":"\nメモも消えます。");
                if(MessageBox.Show(owner,message,"記録の取り消し",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            }
        }
        catch(Exception e){Error(e);return false;}
        return Commit(draft);
    }
    // Click is not raised by screen readers and other assistive tools; the state change always is.
    private static void OnToggled(CheckBox box,Action changed){box.Checked+=(_,_)=>changed();box.Unchecked+=(_,_)=>changed();}
    // The same round check as tasks: tick = held, untick = not recorded yet.
    private CheckBox LessonCheck(Lesson lesson)
    {
        bool done=lesson.State=="confirmed";
        var box=new CheckBox{IsChecked=done,Margin=new Thickness(4,3,6,3),VerticalAlignment=VerticalAlignment.Center,ToolTip=done?"実施済み · 押すと記録を取り消す":"実施済みにする"};
        AutomationProperties.SetName(box,lesson.Period+"限 実施済み切替");
        OnToggled(box,()=>
        {
            bool want=box.IsChecked==true;bool Recorded()=>data.Actuals.Any(a=>a.Date==lesson.Date&&a.Period==lesson.Period);
            if(want==Recorded())return;
            if(want)RecordHeld(new[]{lesson});else if(WithdrawRecord(lesson,this,false))refreshManagement?.Invoke();
            if(want!=Recorded())box.IsChecked=!want;
        });
        return box;
    }
    private void LessonDetail(Lesson l)
    {
        // Search results and open pages can hold an older view of the same slot.
        l=LessonEngine.Day(data,SchoolData.ParseDate(l.Date),DateTime.Now).Lessons.FirstOrDefault(x=>x.Period==l.Period)??l;
        var actual=data.Actuals.Find(x=>x.Date==l.Date&&x.Period==l.Period);
        bool recordable=actual!=null||LessonRecords.CanRecord(l,DateTime.Now);
        var w=Dialog("授業",430,recordable?450:270);var p=new StackPanel{Margin=new Thickness(16)};
        var labels=new WrapPanel();AddGroupLabels(labels,l.GroupId);
        Add(p,Text($"{DayText(SchoolData.ParseDate(l.Date))}  {l.Period}限",18,true),labels,Text(l.Start+"–"+l.End+(l.Kind=="exam"?"  考査":"")+(actual!=null?"":l.State switch{"cancelled"=>"  休講","unresolved"=>"  要確認",_=>""}),12,false,Muted));
        var previous=data.Actuals.Where(x=>x.GroupId==l.GroupId&&x.Held&&(string.CompareOrdinal(x.Date,l.Date)<0||(x.Date==l.Date&&x.Period<l.Period))&&!string.IsNullOrWhiteSpace(x.Note)).OrderByDescending(x=>x.Date).ThenByDescending(x=>x.Period).FirstOrDefault();
        if(previous!=null){var last=new StackPanel();Add(last,Text("前回 "+SchoolData.ParseDate(previous.Date).ToString("M/d"),11,false,Muted),Text(previous.Note,13));p.Children.Add(new Border{Background=Soft,CornerRadius=new CornerRadius(8),Padding=new Thickness(10,6,10,7),Margin=new Thickness(0,10,0,0),Child=last});}
        var actions=new WrapPanel{Margin=new Thickness(0,12,0,0)};
        if(recordable)
        {
            bool held=actual?.Held??true;var note=new TextBox{Text=actual?.Note??l.Note,AcceptsReturn=true,Height=84,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};AutomationProperties.SetName(note,"授業メモ");
            bool initialHeld=held;string initialNote=note.Text;
            var choice=Segments(held?"held":"cancelled",id=>held=id=="held",("held","check","実施した"),("cancelled","close","休講"));choice.Margin=new Thickness(-2,12,0,0);Add(p,choice,Text("メモ",12,false,Muted),note);
            var finish=ProtectDraft(w,()=>held!=initialHeld||note.Text!=initialNote);
            actions.Children.Add(Primary("save","保存",()=>{var d=data.Clone();try{if(actual!=null)LessonRecords.Correct(d,l.Date,l.Period,held,note.Text);else LessonEngine.Confirm(d,l,held,note.Text);}catch(Exception e){Error(e);return;}if(Commit(d))finish();}));
            if(actual!=null)actions.Children.Add(Tool("undo","記録を取り消す",()=>{if(WithdrawRecord(l,w,true))finish();}));
        }
        if(actual==null)actions.Children.Add(Tool("edit",SlotEditorTitle,()=>{w.Close();if(!w.IsVisible)EditLedgerSlot(SchoolData.ParseDate(l.Date),l.Period);}));
        if(l.State is "confirmed" or "estimated" or "remaining")actions.Children.Add(Tool("spreadsheet","出欠簿",()=>{w.Close();if(!w.IsVisible)OpenAttendance(l);}));
        if(actual==null&&l.State is "estimated" or "remaining")actions.Children.Add(Tool("switch-time","交換・代わり",()=>{w.Close();if(!w.IsVisible)OpenSwapFor(l);}));
        p.Children.Add(actions);w.Content=PageScroll(p);w.ShowDialog();
    }
}
