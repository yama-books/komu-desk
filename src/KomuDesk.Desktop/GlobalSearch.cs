using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private SchoolData? searchData;
    private object? searchGoogle;
    private DateTime searchDay;
    private IReadOnlyList<SearchEntry> searchEntries=Array.Empty<SearchEntry>();
    private FrameworkElement? widgetSearch;
    private IReadOnlyList<SearchEntry> SearchEntries()
    {
        if(ReferenceEquals(searchData,data)&&ReferenceEquals(searchGoogle,googleState)&&searchDay==DateTime.Today)return searchEntries;
        var entries=DeskSearch.Local(data,DateTime.Now).ToList();
        var state=googleState;
        if(state?.Snapshot is { } snap)
        {
            var from=SchoolData.ParseDate(snap.From);var to=SchoolData.ParseDate(snap.To);
            var selected=state.Session.SelectedIds.ToHashSet();
            foreach(var e in snap.Events.Where(e=>selected.Contains(e.CalendarId)))
            {
                var start=e.AllDay?SchoolData.ParseDate(e.Start):DateTimeOffset.Parse(e.Start,System.Globalization.CultureInfo.InvariantCulture).LocalDateTime.Date;
                var end=e.AllDay?SchoolData.ParseDate(e.End).AddDays(-1):DateTimeOffset.Parse(e.End,System.Globalization.CultureInfo.InvariantCulture).LocalDateTime.AddTicks(-1).Date;
                var first=start<from?from:start;var last=end>to?to:end;
                if(first>last||!e.OnDate(first))continue;
                var time=e.DisplayTime(first);
                var row=new AgendaRow(first,"google",e.CalendarId+":"+e.Id+":"+e.Start,e.Title,time,e.AllDay?0:2);
                entries.Add(new("google",e.Title,first,row,"Google予定 "+time,last));
            }
        }
        searchEntries=entries;searchData=data;searchGoogle=googleState;searchDay=DateTime.Today;
        return searchEntries;
    }
    private static string SearchKind(SearchEntry e)=>e.Kind switch{"date"=>"日付","day"=>"1日だけ変更","lesson"=>"授業","task"=>"タスク","google"=>"Google予定",_=>"予定"};
    private string SearchMeta(SearchEntry e)
    {
        var date=e.Date.HasValue?DayText(e.Date.Value):"期限なし";
        if(e.Until.HasValue&&e.Until!=e.Date)date+=" ～ "+DayText(e.Until.Value);
        return SearchKind(e)+" · "+date+(e.Row==null?"":e.Kind=="task"?" · "+(e.Row.State=="done"?"完了":e.Date<DateTime.Today?"期限超過":"未完了"):" · "+e.Row.Time+(e.Kind=="lesson"?" · "+StateText(e.Row):""));
    }
    private void OpenSearchHit(SearchEntry hit)
    {
        if(hit.Date is DateTime d)
        {
            agendaMode="日";agendaSources=Enumerable.Repeat(true,4).ToArray();
            if(hit.Row?.State=="done")showCompleted=true;
            OpenManagement("calendar",d);
        }
        else
        {
            taskSearch="";if(hit.Row?.State=="done")taskCompleted=true;OpenManagement("tasks");
        }
        if(hit.Kind=="day"&&hit.Date.HasValue)EditDay(hit.Date.Value);
        else if(hit.Row is AgendaRow r)
        {
            if((r.Source=="local"&&!data.Events.Any(e=>e.Id==r.Key))||(r.Source=="task"&&!data.Tasks.Any(t=>t.Id==r.Key)))return;
            if(r.Lesson!=null)
            {
                var lesson=LessonEngine.Day(data,r.Day,DateTime.Now).Lessons.FirstOrDefault(l=>l.Period==r.Lesson.Period&&l.GroupId==r.Lesson.GroupId);
                if(lesson!=null)LessonDetail(lesson);
            }
            else OpenAgendaRow(r);
        }
        if(!closing&&PendingUpdate==null)refreshManagement?.Invoke();
    }
    private void ToggleWidgetSearch(bool always=false)
    {
        if(data.Display.Mini){OpenManagement();if(management!=null)FocusSearch(management);return;}
        if(widgetSearch==null)return;
        widgetSearch.Visibility=always||widgetSearch.Visibility!=Visibility.Visible?Visibility.Visible:Visibility.Collapsed;
        if(widgetSearch.Visibility==Visibility.Visible)FocusSearch(widgetSearch);
    }
    private FrameworkElement BuildGlobalSearch(bool compact,Action<SearchEntry>? open=null)
    {
        open??=OpenSearchHit;
        var root=new StackPanel{Margin=new Thickness(0,2,0,6)};
        var bar=new DockPanel{LastChildFill=true};
        var searchGlyph=Glyph("search",18);searchGlyph.Margin=new Thickness(4,0,7,0);DockPanel.SetDock(searchGlyph,Dock.Left);bar.Children.Add(searchGlyph);
        var query=new TextBox{MinHeight=34,MaxLength=200,ToolTip="予定・授業・タスク・日付を検索（Ctrl+F）"};
        AutomationProperties.SetName(query,"横断検索");
        var clear=Tool("close","検索をクリア",()=>query.Clear(),false);clear.IsEnabled=false;DockPanel.SetDock(clear,Dock.Right);bar.Children.Add(clear);
        var field=new Grid();field.Children.Add(query);
        var hint=Text("予定・授業・タスク・日付を検索",12,false,Muted);hint.Margin=new Thickness(9,0,3,0);hint.IsHitTestVisible=false;hint.TextWrapping=TextWrapping.NoWrap;hint.TextTrimming=TextTrimming.CharacterEllipsis;field.Children.Add(hint);bar.Children.Add(field);root.Children.Add(bar);
        var panel=new StackPanel();
        var filters=new WrapPanel();var scope=new ComboBox{ItemsSource=new[]{new Choice("all","すべて"),new Choice("calendar","カレンダー"),new Choice("events","予定"),new Choice("lesson","授業"),new Choice("task","タスク")},DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=0,Width=114,Margin=new Thickness(2)};
        AutomationProperties.SetName(scope,"検索対象");
        var count=Text("",11,false,Muted);Add(filters,scope,count);panel.Children.Add(filters);
        var results=new ListBox{MaxHeight=compact?180:245,BorderThickness=new Thickness(0),Background=White};
        ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(results,"検索候補");panel.Children.Add(results);
        panel.Children.Add(Text("↑↓ 選択 / Enter 開く / Esc 閉じる",10,false,Muted));
        var dropdown=new Border{Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(4),Margin=new Thickness(0,2,0,2),Child=panel,Visibility=Visibility.Collapsed};
        root.Children.Add(dropdown);
        void Close(){dropdown.Visibility=Visibility.Collapsed;results.Items.Clear();}
        void Activate(SearchEntry e){query.Clear();Close();open(e);}
        void Pick(){if(results.SelectedItem is ListBoxItem item&&item.Tag is SearchEntry e)Activate(e);}
        void Fill()
        {
            hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;clear.IsEnabled=query.Text.Length>0;
            if(string.IsNullOrWhiteSpace(query.Text)){Close();return;}
            try
            {
                var found=DeskSearch.Find(SearchEntries(),query.Text,scope.SelectedValue as string??"all",DateTime.Today,SchoolData.ParseDate(data.YearFrom),SchoolData.ParseDate(data.YearTo));
                results.Items.Clear();
                foreach(var e in found.Items)
                {
                    var tone=e.Row!=null?ToneFor(e.Row):LocalTone;
                    if(e.Kind=="task"&&!e.Date.HasValue&&e.Row?.State!="done")tone=TaskTone;
                    var line=new DockPanel();var mark=ToneMark(tone,27);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
                    var icon=Glyph(e.Kind=="date"||e.Kind=="day"?"calendar-day":SourceIcon(e.Kind),16);icon.Margin=new Thickness(1,0,6,0);DockPanel.SetDock(icon,Dock.Left);line.Children.Add(icon);
                    var p=new StackPanel();var title=Text(e.Title,13,true);title.TextTrimming=TextTrimming.CharacterEllipsis;title.TextWrapping=TextWrapping.NoWrap;
                    Add(p,title,Text(SearchMeta(e),11,false,tone.Accent));line.Children.Add(p);
                    var button=WidgetButton(line,e.Title+" · "+SearchMeta(e),()=>Activate(e),false);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    var item=new ListBoxItem{Content=button,Tag=e,Padding=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};results.Items.Add(item);
                }
                count.Text=found.Total==0?"一致する候補がありません":found.Total+"件"+(found.Total>found.Items.Count?"（上位"+found.Items.Count+"件）":"");
                if(results.Items.Count>0)results.SelectedIndex=0;
                dropdown.Visibility=Visibility.Visible;
            }
            catch{results.Items.Clear();count.Text="検索できませんでした。データの状態を確認してください。";dropdown.Visibility=Visibility.Visible;}
        }
        query.TextChanged+=(_,_)=>Fill();scope.SelectionChanged+=(_,_)=>Fill();query.GotKeyboardFocus+=(_,_)=>Fill();
        root.PreviewKeyDown+=(_,args)=>{
            if(args.Key==Key.Escape){query.Clear();Close();args.Handled=true;}
            else if(dropdown.Visibility==Visibility.Visible&&results.Items.Count>0&&(args.Key==Key.Down||args.Key==Key.Up)&&!scope.IsKeyboardFocusWithin)
            {results.SelectedIndex=Math.Clamp(results.SelectedIndex+(args.Key==Key.Down?1:-1),0,results.Items.Count-1);results.ScrollIntoView(results.SelectedItem);args.Handled=true;}
            else if(dropdown.Visibility==Visibility.Visible&&args.Key==Key.Enter&&!scope.IsKeyboardFocusWithin){Pick();args.Handled=true;}
        };
        root.Loaded+=(_,_)=>{if(!string.IsNullOrWhiteSpace(query.Text))Fill();};
        return root;
    }
    private static void FocusSearch(FrameworkElement root)
    {
        IEnumerable<DependencyObject> Walk(DependencyObject n){yield return n;for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(n,i)))yield return child;}
        root.UpdateLayout();var input=Walk(root).OfType<TextBox>().FirstOrDefault(x=>AutomationProperties.GetName(x)=="横断検索"&&x.IsVisible);
        if(input!=null){input.Focus();input.SelectAll();}
    }
    internal void CheckGlobalSearch()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var draft=data.Clone();draft.Events.Add(new LocalEvent{Date=SchoolData.Iso(DateTime.Today),Title="架空横断検査"});draft.Tasks.Add(new Todo{Title="架空横断検査",Due="",Done=true});data=draft;
        SearchEntry? opened=null;Content=BuildGlobalSearch(false,e=>opened=e);UpdateLayout();
        IEnumerable<DependencyObject> Walk(DependencyObject n){yield return n;for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(n,i)))yield return child;}
        T Find<T>(string label) where T:FrameworkElement=>Walk(this).OfType<T>().First(x=>AutomationProperties.GetName(x)==label);
        var query=Find<TextBox>("横断検索");var list=Find<ListBox>("検索候補");query.Text="架空横断検査";UpdateLayout();
        if(list.Items.Count!=2)throw new Exception("global search across sources");
        var scope=Find<ComboBox>("検索対象");scope.SelectedValue="task";UpdateLayout();
        if(list.Items.Count!=1||((ListBoxItem)list.Items[0]).Tag is not SearchEntry task||task.Date!=null||task.Row?.State!="done")throw new Exception("undated completed search");
        ((Button)((ListBoxItem)list.Items[0]).Content).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(opened?.Kind!="task")throw new Exception("search selection");
        scope.SelectedValue="all";query.Text="今日";UpdateLayout();
        if(list.Items.Count==0||((ListBoxItem)list.Items[0]).Tag is not SearchEntry date||date.Kind!="date")throw new Exception("date search");
        query.Text="架空横断検査";UpdateLayout();
    }
}
