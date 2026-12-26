using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    // One visible choice instead of a hidden mode: the chosen button is filled.
    private static FrameworkElement Segments(string selected,Action<string> changed,params (string Id,string Icon,string Label)[] items)
    {
        var row=new WrapPanel{Margin=new Thickness(-2,4,0,4)};var buttons=new List<(string Id,Button Button)>();
        void Paint(){foreach(var (id,b) in buttons){bool on=id==selected;b.Background=on?Soft:White;b.BorderBrush=on?Ink:Line;b.FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;AutomationProperties.SetItemStatus(b,on?"選択中":"");}}
        foreach(var (id,icon,label) in items)
        {
            var b=Tool(icon,label,()=>{if(selected==id)return;selected=id;Paint();changed(id);});buttons.Add((id,b));row.Children.Add(b);
        }
        Paint();return row;
    }
    private const string DayEditorTitle="1日だけ変更",SlotEditorTitle="この時限を変更";
    private static bool IsPlainDay(DayChange x)=>!x.Closed&&!x.ForceNormalLessons&&!x.UseNormalBells&&x.Weekday==null&&x.MaxPeriod==null&&x.ProfileId==""&&x.Reason=="";
    // Everything about one date on one screen. The lesson list shows the result before it is saved.
    private void EditDay(DateTime d)
    {
        d=d.Date;var yearFrom=SchoolData.ParseDate(data.YearFrom);var yearTo=SchoolData.ParseDate(data.YearTo);
        var w=Dialog(DayEditorTitle,520,700);var working=data.Clone();
        string Key(SchoolData s){var iso=SchoolData.Iso(d);return JsonSerializer.Serialize(new{Day=s.Days.Where(x=>x.Date==iso),Slots=s.Changes.Where(x=>x.Date==iso).OrderBy(x=>x.Period)});}
        bool Dirty()=>Key(working)!=Key(data);
        var finish=ProtectDraft(w,Dirty);
        bool Save()
        {
            if(!Dirty())return true;
            var iso=SchoolData.Iso(d);var draft=data.Clone();
            draft.Days.RemoveAll(x=>x.Date==iso);draft.Days.AddRange(working.Days.Where(x=>x.Date==iso));
            draft.Changes.RemoveAll(x=>x.Date==iso);draft.Changes.AddRange(working.Changes.Where(x=>x.Date==iso));
            return Commit(draft);
        }
        void Go(DateTime next)
        {
            next=next.Date;if(next==d)return;
            if(Dirty())
            {
                var answer=MessageBox.Show(w,DayText(d)+" の変更を保存しますか？",DayEditorTitle,MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
                if(answer==MessageBoxResult.Cancel||answer==MessageBoxResult.Yes&&!Save()){Draw();return;}
            }
            d=next;working=data.Clone();Draw();
        }
        void Set(Action<DayChange> edit)
        {
            var iso=SchoolData.Iso(d);var item=working.Days.SingleOrDefault(x=>x.Date==iso);
            if(item==null){item=new DayChange{Date=iso};working.Days.Add(item);}
            edit(item);if(IsPlainDay(item))working.Days.Remove(item);
        }
        void Draw()
        {
            var iso=SchoolData.Iso(d);var item=working.Days.SingleOrDefault(x=>x.Date==iso)??new DayChange{Date=iso};
            var root=new DockPanel{Margin=new Thickness(16)};var head=new DockPanel{Margin=new Thickness(0,0,0,6)};
            var previous=Tool("chevron-left","前の日",()=>Go(d.AddDays(-1)),false);var following=Tool("chevron-right","次の日",()=>Go(d.AddDays(1)),false);
            previous.IsEnabled=d>yearFrom;following.IsEnabled=d<yearTo;
            var pick=new DatePicker{SelectedDate=d,Width=138,Margin=new Thickness(3),VerticalAlignment=VerticalAlignment.Center};AutomationProperties.SetName(pick,"変更する日");
            pick.SelectedDateChanged+=(_,_)=>{if(pick.SelectedDate is DateTime next)Go(next);};
            var move=Horizontal();Add(move,previous,pick,following);DockPanel.SetDock(move,Dock.Right);var name=Text(DayText(d),19,true);name.VerticalAlignment=VerticalAlignment.Center;Add(head,move,name);
            DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
            var fields=new StackPanel();var lessons=new StackPanel();var restore=Tool("restore","時間割どおりに戻す",()=>{working.Days.RemoveAll(x=>x.Date==iso);working.Changes.RemoveAll(x=>x.Date==iso);Draw();});
            var details=new StackPanel{IsEnabled=!item.Closed};
            void Changed()
            {
                lessons.Children.Clear();restore.IsEnabled=working.Days.Any(x=>x.Date==iso)||working.Changes.Any(x=>x.Date==iso);
                var day=LessonEngine.Day(working,d,DateTime.Now);var bells=SchoolSetup.BellsFor(working,working.Days.SingleOrDefault(x=>x.Date==iso),d);
                foreach(int n in bells.Select(b=>b.Number).Concat(day.Lessons.Select(l=>l.Period)).Distinct().Order())
                {
                    var l=day.Lessons.FirstOrDefault(x=>x.Period==n);bool recorded=data.Actuals.Any(a=>a.Date==iso&&a.Period==n);bool edited=working.Changes.Any(x=>x.Date==iso&&x.Period==n);
                    var row=new DockPanel();var left=Horizontal();left.Width=92;Add(left,Text(n+"限",13,true),Small("  "+(l?.Start??bells.FirstOrDefault(b=>b.Number==n)?.Start??"")));DockPanel.SetDock(left,Dock.Left);row.Children.Add(left);
                    var state=recorded?(l?.State=="cancelled"?"休講を記録済み":"実施済み"):l==null?"":LessonStateText(l.State=="estimated"||l.State=="remaining"?"":l.State);if(!recorded&&edited)state=string.Join(" · ",new[]{state,"変更あり"}.Where(x=>x!=""));
                    if(state!=""){var note=Text(state,11,true,l?.State=="unresolved"?LateTone.Accent:Muted);note.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(note,Dock.Right);row.Children.Add(note);}
                    if(l==null)row.Children.Add(Text("＋",12,false,Muted));else{var labels=new WrapPanel();AddGroupLabels(labels,l.GroupId);if(l.State=="cancelled")labels.Opacity=.45;if(l.Kind=="exam")labels.Children.Add(Small(" 考査"));row.Children.Add(labels);}
                    var button=WidgetButton(row,SlotEditorTitle+" "+n+"限",()=>SlotDialog(working,d,n,next=>{working=next;Changed();return true;},w));
                    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.MinHeight=34;button.Padding=new Thickness(8,3,8,3);button.Margin=new Thickness(0,2,0,2);button.IsEnabled=!recorded;lessons.Children.Add(button);
                }
                if(lessons.Children.Count==0)lessons.Children.Add(Small("時限がありません。"));
            }
            fields.Children.Add(Segments(item.Closed?"closed":"open",id=>{Set(x=>{x.Closed=id=="closed";if(x.Closed)x.ForceNormalLessons=false;});Draw();},("open","timetable","授業あり"),("closed","close","授業なし")));
            var probe=working.Clone();foreach(var x in probe.Days.Where(x=>x.Date==iso))x.ForceNormalLessons=false;
            if(!item.Closed&&(item.ForceNormalLessons||LessonEngine.Day(probe,d,DateTime.Now).AcademicState is "exam" or "closed"))
            {
                var normal=new CheckBox{Content="考査・休業の期間でも授業をする",IsChecked=item.ForceNormalLessons,Margin=new Thickness(2,4,0,4)};OnToggled(normal,()=>{Set(x=>x.ForceNormalLessons=normal.IsChecked==true);Changed();});fields.Children.Add(normal);
            }
            string[] names={"日曜日","月曜日","火曜日","水曜日","木曜日","金曜日","土曜日"};
            var weekday=new ComboBox{ItemsSource=new[]{new Choice("","いつもどおり（"+names[(int)d.DayOfWeek]+"）")}.Concat(new[]{1,2,3,4,5,6,0}.Select(n=>new Choice(n.ToString(),names[n]))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=item.Weekday?.ToString()??""};
            weekday.SelectionChanged+=(_,_)=>{Set(x=>x.Weekday=int.TryParse(weekday.SelectedValue as string,out int n)?n:null);Changed();};
            var profile=new ComboBox{ItemsSource=new[]{new Choice("","いつもどおり"),new Choice("__normal__","通常の時程")}.Concat(data.BellProfiles.Select(x=>new Choice(x.Id,x.Name))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=item.UseNormalBells?"__normal__":item.ProfileId};
            profile.SelectionChanged+=(_,_)=>{var id=profile.SelectedValue as string??"";Set(x=>{x.UseNormalBells=id=="__normal__";x.ProfileId=id=="__normal__"?"":id;});Changed();};
            int most=Math.Max(item.MaxPeriod??1,data.Bells.Select(b=>b.Number).DefaultIfEmpty(1).Max());
            var limit=new ComboBox{ItemsSource=new[]{new Choice("","最後まで")}.Concat(Enumerable.Range(1,most).Select(n=>new Choice(n.ToString(),n+"限まで"))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=item.MaxPeriod?.ToString()??""};
            limit.SelectionChanged+=(_,_)=>{Set(x=>x.MaxPeriod=int.TryParse(limit.SelectedValue as string,out int n)?n:null);Changed();};
            var columns=new Grid();for(int i=0;i<3;i++)columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(i==0?1.35:1,GridUnitType.Star)});
            void Column(int index,string label,Control input){var box=new StackPanel{Margin=new Thickness(index==0?0:5,0,index==2?0:5,0)};Field(box,label,input);Grid.SetColumn(box,index);columns.Children.Add(box);}
            Column(0,"時間割",weekday);Column(1,"時程",profile);Column(2,"何限まで",limit);Add(details,columns,Text("この日の授業",12,true),lessons);((FrameworkElement)details.Children[1]).Margin=new Thickness(0,12,0,3);
            var reason=new TextBox{Text=item.Reason};reason.TextChanged+=(_,_)=>{Set(x=>x.Reason=reason.Text.Trim());restore.IsEnabled=working.Days.Any(x=>x.Date==iso)||working.Changes.Any(x=>x.Date==iso);};
            fields.Children.Add(details);Field(fields,"理由（任意）",reason);
            var actions=new WrapPanel{Margin=new Thickness(0,10,0,0)};Add(actions,Primary("save","保存",()=>{if(Save())finish();}),restore,Tool("close","キャンセル",w.Close));
            DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);root.Children.Add(PageScroll(fields));Changed();w.Content=root;
        }
        Draw();w.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;w.Close();}};w.ShowDialog();
    }
    private void EditLedgerSlot(DateTime date,int period)
    {
        string iso=SchoolData.Iso(date);
        if(data.Actuals.Any(a=>a.Date==iso&&a.Period==period)&&LessonEngine.Day(data,date,DateTime.Now).Lessons.FirstOrDefault(l=>l.Period==period) is Lesson recorded){LessonDetail(recorded);return;}
        SlotDialog(data,date,period,draft=>Commit(draft));
    }
    // Recorded lessons are never edited here; they are corrected in the lesson window.
    private void SlotDialog(SchoolData source,DateTime date,int period,Func<SchoolData,bool> accept,Window? owner=null)
    {
        string iso=SchoolData.Iso(date);if(source.Actuals.Any(a=>a.Date==iso&&a.Period==period))return;
        var current=source.Changes.FirstOrDefault(x=>x.Date==iso&&x.Period==period);
        var plain=source.Clone();plain.Changes.RemoveAll(x=>x.Date==iso&&x.Period==period);var usual=LessonEngine.Day(plain,date,DateTime.Now).Lessons.FirstOrDefault(l=>l.Period==period);
        string mode=current?.Action??(usual==null?"replace":"normal");if(usual==null&&mode=="cancel")mode="normal";string initial=mode;
        var w=Dialog(SlotEditorTitle,460,420);if(owner!=null)w.Owner=owner;var p=new StackPanel();
        var choices=GroupChoices();
        var group=new ComboBox{ItemsSource=choices,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=current?.Action=="replace"?current.GroupId:choices.Length==1?choices[0].Id:null};
        var exam=new CheckBox{Content="考査として行う",IsChecked=current?.Kind=="exam",Margin=new Thickness(0,9,0,0)};var reason=new TextBox{Text=current?.Reason??""};
        var startGroup=group.SelectedValue as string;bool startExam=exam.IsChecked==true;string startReason=reason.Text;
        var target=new StackPanel();Field(target,"授業",group);target.Children.Add(exam);var error=Text("",12,false,LateTone.Accent);var usually=Text(usual==null?"":"時間割では "+data.GroupName(usual.GroupId),12,false,Muted);
        void State(){target.Visibility=mode=="replace"?Visibility.Visible:Visibility.Collapsed;error.Text="";}
        group.SelectionChanged+=(_,_)=>error.Text="";
        p.Children.Add(usual==null?Segments(mode,id=>{mode=id;State();},("replace","add","授業を入れる"),("normal","close","空きのまま")):Segments(mode,id=>{mode=id;State();},("normal","timetable","時間割どおり"),("cancel","close","休講"),("replace","edit","ほかの授業")));
        if(usual!=null)p.Children.Add(usually);p.Children.Add(target);Field(p,"理由（任意）",reason);p.Children.Add(error);State();
        var finish=ProtectDraft(w,()=>mode!=initial||mode=="replace"&&((group.SelectedValue as string)!=startGroup||(exam.IsChecked==true)!=startExam)||reason.Text!=startReason);
        var actions=new WrapPanel();Add(actions,Primary("save",owner==null?"保存":"決定",()=>{
            if(mode=="replace"&&group.SelectedValue is not string){error.Text=choices.Length==0?"先に「担当授業を登録」で授業を登録してください。":"授業を選んでください。";group.Focus();return;}
            var draft=source.Clone();draft.Changes.RemoveAll(c=>c.Date==iso&&c.Period==period);
            if(mode is "cancel" or "replace")draft.Changes.Add(new LessonChange{Date=iso,Period=period,Action=mode,GroupId=mode=="replace"?(string)group.SelectedValue:"",Kind=mode=="replace"&&exam.IsChecked==true?"exam":"normal",Reason=reason.Text.Trim()});
            if(accept(draft))finish();
        }),Tool("close","キャンセル",w.Close));
        w.Content=FormLayout(DayText(date)+"  "+period+"限","",p,actions);w.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;w.Close();}};w.ShowDialog();
    }
    // The same words on the desk, in the lists, in search and on printed reports.
    private static string LessonStateText(string state)=>state==""?"":LessonReports.StateLabel(state);
}
