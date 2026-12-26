using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    internal static void InstallFormStyles(Application app)
    {
        // Native WPF input templates retain keyboard/IME, selection and date-picker behavior.
        void StyleFor(Type type,params (DependencyProperty Property,object Value)[] values)
        {
            var s=new Style(type);foreach(var (p,v) in values)s.Setters.Add(new Setter(p,v));if(type==typeof(DatePicker))s.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>{if(sender is DatePicker picker)StyleCalendarButton(picker);})));app.Resources[type]=s;
        }
        StyleFor(typeof(TextBox),(Control.BackgroundProperty,White),(Control.ForegroundProperty,Ink),(Control.BorderBrushProperty,Line),(Control.PaddingProperty,new Thickness(8,5,8,5)),(FrameworkElement.MinHeightProperty,32.0),(Control.FontSizeProperty,13.0),(Control.VerticalContentAlignmentProperty,VerticalAlignment.Center));
        StyleFor(typeof(ComboBox),(Control.ForegroundProperty,Ink),(Control.BorderBrushProperty,Line),(Control.PaddingProperty,new Thickness(6,4,6,4)),(FrameworkElement.MinHeightProperty,32.0),(Control.FontSizeProperty,13.0));
        StyleFor(typeof(DatePicker),(Control.ForegroundProperty,Ink),(FrameworkElement.MinHeightProperty,34.0),(Control.FontSizeProperty,13.0));
        StyleFor(typeof(CheckBox),(Control.ForegroundProperty,Ink),(Control.FontSizeProperty,13.0),(FrameworkElement.MinHeightProperty,24.0));
        InstallSoftControlTemplates(app);
        InstallRoundedDatePicker(app);
    }
    private static void Field(Panel p,string label,Control input,string? hint=null)
    {
        var caption=new Label{Content=label,Target=input,Foreground=Ink,FontWeight=FontWeights.SemiBold,Padding=new Thickness(0,9,0,4),FontSize=12};
        AutomationProperties.SetName(input,label);p.Children.Add(caption);p.Children.Add(input);
        if(hint!=null)p.Children.Add(Text(hint,11,false,Muted));
    }
    private static Button Primary(string icon,string label,Action action)
    {
        var b=Tool(icon,label,action);b.Background=Soft;b.BorderBrush=Ink;b.FontWeight=FontWeights.SemiBold;return b;
    }
    private static FrameworkElement FormLayout(string title,string hint,Panel fields,Panel actions)
    {
        var root=new DockPanel{Margin=new Thickness(16)};
        var header=new StackPanel{Margin=new Thickness(0,0,0,10)};header.Children.Add(Text(title,20,true));if(hint!="")header.Children.Add(Text(hint,12,false,Muted));
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=new StackPanel{Margin=new Thickness(0,6,0,0)};Add(footer,Rule(),actions);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        root.Children.Add(PageScroll(CardBox(fields)));return root;
    }
    private static Action ProtectDraft(Window w,Func<bool> dirty)
    {
        bool accepted=false;TrackDraft(w,()=>!accepted&&dirty());
        w.Closing+=(_,e)=>{if(!accepted&&dirty()&&MessageBox.Show(w,"未保存の変更があります。保存せず閉じますか？","変更の確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)e.Cancel=true;};
        return ()=>{accepted=true;w.Close();};
    }
    internal FrameworkElement BuildFormForSmoke(bool task)=>task?TaskEditor(null,DateTime.Today,()=>{}):EventEditor(DateTime.Today,null,()=>{});
    internal void CheckFormInteractions()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        IEnumerable<DependencyObject> Walk(DependencyObject n){yield return n;for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(n,i)))yield return child;}
        T Find<T>(string label) where T:FrameworkElement=>Walk(this).OfType<T>().First(x=>AutomationProperties.GetName(x)==label);
        void Click(string label){Find<Button>(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        int before=data.Events.Count;bool saved=false;
        Content=EventEditor(DateTime.Today,null,()=>saved=true);UpdateLayout();
        Click("保存");if(saved||data.Events.Count!=before)throw new Exception("empty event validation");
        Find<TextBox>("予定名").Text="検査用架空予定";Click("保存");
        if(!saved||data.Events.Count!=before+1||data.Events.Last().Time!="")throw new Exception("event save");
        before=data.Events.Count;saved=false;Content=EventEditor(DateTime.Today,null,()=>saved=true);UpdateLayout();Find<TextBox>("予定名").Text="架空時刻検査";Click("明日");Click("15:30");Click("保存");if(!saved||data.Events.Count!=before+1||data.Events.Last().Date!=SchoolData.Iso(DateTime.Today.AddDays(1))||data.Events.Last().Time!="15:30")throw new Exception("event shortcut save");
        before=data.Events.Count;saved=false;Content=EventEditor(DateTime.Today,null,()=>saved=true);UpdateLayout();Find<TextBox>("予定名").Text="架空短縮時刻";Find<CheckBox>("終日").IsChecked=false;var timeCombo=Find<ComboBox>("開始時刻");timeCombo.Text="9:60";Click("保存");if(saved||data.Events.Count!=before)throw new Exception("invalid time accepted");timeCombo.Text="9:30";Click("保存");if(!saved||data.Events.Last().Time!="09:30")throw new Exception("short hour normalization");
        before=data.Events.Count;saved=false;Content=EventEditor(DateTime.Today,null,()=>saved=true);UpdateLayout();Find<TextBox>("予定名").Text="架空選択時刻";Find<CheckBox>("終日").IsChecked=false;var choose=Find<ComboBox>("開始時刻");choose.SelectedItem="10:15";Click("保存");if(!saved||data.Events.Count!=before+1||data.Events.Last().Time!="10:15")throw new Exception("time dropdown selection");
        before=data.Events.Count;saved=false;Content=EventEditor(DateTime.Today,null,()=>saved=true);UpdateLayout();Find<TextBox>("予定名").Text="架空終了・メモ";Find<CheckBox>("終日").IsChecked=false;
        Find<ComboBox>("開始時刻").Text="9:30";Find<ComboBox>("終了時刻（任意）").Text="9:00";Click("保存");if(saved||data.Events.Count!=before)throw new Exception("backward end accepted");
        Find<ComboBox>("終了時刻（任意）").SelectedItem="10:15";Walk(this).OfType<Expander>().First().IsExpanded=true;UpdateLayout();Find<TextBox>("メモ").Text="架空ローカルメモ";Click("保存");
        if(!saved||data.Events.Last().EndTime!="10:15"||data.Events.Last().Memo!="架空ローカルメモ"||data.Events.Last().ShareMemo)throw new Exception("end and private memo persistence");
        before=data.Tasks.Count;saved=false;Content=TaskEditor(null,null,()=>saved=true);UpdateLayout();Find<TextBox>("タスク名").Text="検査用架空タスク";Click("保存");
        if(!saved||data.Tasks.Count!=before+1||data.Tasks.Last().Due!="")throw new Exception("task save");
        before=data.Tasks.Count;saved=false;Content=TaskEditor(null,null,()=>saved=true);UpdateLayout();Find<TextBox>("タスク名").Text="架空期限検査";Click("1週間後");Click("保存");if(!saved||data.Tasks.Count!=before+1||data.Tasks.Last().Due!=SchoolData.Iso(DateTime.Today.AddDays(7)))throw new Exception("task shortcut save");
        agendaFrom=DateTime.Today;agendaTo=DateTime.Today;agendaMode="一覧";Content=BuildManagementContent("calendar");UpdateLayout();
        var query=Find<TextBox>("予定検索");query.Text="検査用架空予定";UpdateLayout();
        var table=Walk(this).OfType<DataGrid>().First();if(table.Items.Count!=1)throw new Exception("agenda search");
        query.Text="存在しない架空検索";UpdateLayout();if(table.Items.Count!=0)throw new Exception("agenda empty search");
        query.Text="架空短縮時刻";UpdateLayout();var row=Walk(table).OfType<DataGridRow>().FirstOrDefault(x=>x.Item is ListEntry e&&e.Title=="架空短縮時刻");if(row==null||row.ContextMenu==null||!row.ContextMenu.Items.OfType<MenuItem>().Any(m=>Equals(m.Header,"予定を変更")))throw new Exception("list row context menu");query.Text="";UpdateLayout();
    }
    private FrameworkElement EventEditor(DateTime day,string? id,Action close,Action<Func<bool>>? guard=null,Action? cancelInline=null)
    {
        var original=id==null?new LocalEvent{Date=SchoolData.Iso(day)}:data.Events.Single(x=>x.Id==id);
        var title=new TextBox{Text=original.Title,FontSize=16,MinHeight=40};var date=new DatePicker{SelectedDate=SchoolData.ParseDate(original.Date)};
        var time=TimeField(original.Time);var end=TimeField(original.EndTime,()=>ReadMinute(time.Text));var allDay=new CheckBox{Content="終日",IsChecked=original.Time==""};AutomationProperties.SetName(allDay,"終日");
        time.IsEnabled=end.IsEnabled=allDay.IsChecked!=true;allDay.Checked+=(_,_)=>{time.IsEnabled=end.IsEnabled=false;};allDay.Unchecked+=(_,_)=>{time.IsEnabled=end.IsEnabled=true;};
        var error=Text("",12,false,LateTone.Accent);var fields=new StackPanel();
        var previewTitle=Text("",15,true);var previewDetail=Text("",12,false,LocalTone.Accent);fields.Children.Add(FormPreview("calendar-day",LocalTone,previewTitle,previewDetail));Field(fields,"予定名",title);Field(fields,"日付",date);fields.Children.Add(DateShortcuts(date));if(cancelInline!=null)fields.Children.Add(CalendarDraftContext(date));fields.Children.Add(allDay);var times=new Grid();times.ColumnDefinitions.Add(new ColumnDefinition());times.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});times.ColumnDefinitions.Add(new ColumnDefinition());
        var fromTime=new StackPanel();Field(fromTime,"開始時刻",time);var toTime=new StackPanel();Field(toTime,"終了時刻（任意）",end);Grid.SetColumn(toTime,2);times.Children.Add(fromTime);times.Children.Add(toTime);fields.Children.Add(times);
        // Moving the start keeps the length, unless the end was changed as well.
        int? began=ReadMinute(time.Text);string known=end.Text;
        void Follow()
        {
            if(ReadMinute(time.Text) is not int start||start==began)return;
            if(began is int old&&end.Text==known&&ReadMinute(end.Text) is int finish&&finish>old&&finish+start-old<1440)end.Text=FormattableString.Invariant($"{(finish+start-old)/60:00}:{(finish+start-old)%60:00}");
            began=start;known=end.Text;
        }
        time.LostKeyboardFocus+=(_,_)=>{if(!time.IsKeyboardFocusWithin)Follow();};time.DropDownClosed+=(_,_)=>Follow();
        end.LostKeyboardFocus+=(_,_)=>{if(!end.IsKeyboardFocusWithin)known=end.Text;};end.DropDownClosed+=(_,_)=>known=end.Text;
        var timeButtons=new WrapPanel();fields.Children.Add(timeButtons);
        // The periods of the chosen date fill both times at once.
        void TimeButtons()
        {
            timeButtons.Children.Clear();void Quick(string label,string from,string to)=>timeButtons.Children.Add(WidgetButton(label,label,()=>{allDay.IsChecked=false;time.Text=from;end.Text=to;began=ReadMinute(from);known=to;}));
            if(date.SelectedDate is DateTime chosen)foreach(var bell in SchoolSetup.BellsFor(data,data.Days.Find(x=>x.Date==SchoolData.Iso(chosen)),chosen).OrderBy(b=>b.Number))Quick(bell.Number+"限",bell.Start,bell.End);
            Quick("15:30","15:30","");Quick("17:00","17:00","");
        }
        TimeButtons();date.SelectedDateChanged+=(_,_)=>TimeButtons();
        var repeat=new ComboBox{ItemsSource=EventSeries.Rules.Select(r=>new Choice(r.Id,r.Label)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=0};var until=new DatePicker();
        var untilPanel=new StackPanel{Visibility=Visibility.Collapsed};var repeatNote=Text("",12,false,Muted);string Rule()=>id==null?repeat.SelectedValue as string??"":"";
        if(id==null){Field(fields,"くり返し",repeat);Field(untilPanel,"いつまで",until);untilPanel.Children.Add(repeatNote);fields.Children.Add(untilPanel);}
        var memo=new TextBox{Text=original.Memo,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=76,MaxLength=4000,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var shareMemo=new CheckBox{Content="Google同期時にこのメモも共有",IsChecked=original.ShareMemo,FontSize=12};
        var memoPanel=new StackPanel();Field(memoPanel,"メモ",memo);Add(memoPanel,shareMemo,Text("共有しないメモは、このPCだけに保存します。あとで共有をやめても、Googleに送ったメモは消えません。",11,false,Muted));
        var memoExpander=new Expander{Header=MemoHeader(original.Memo),Content=memoPanel,IsExpanded=false,Margin=new Thickness(0,5,0,3)};memo.TextChanged+=(_,_)=>memoExpander.Header=MemoHeader(memo.Text);fields.Children.Add(memoExpander);
        var syncPanel=new StackPanel();var syncFields=AddLocalSyncFields(syncPanel,id,allDay.IsChecked==true);
        Expander? syncOptions=null;if(syncFields!=null){var options=syncOptions=new Expander{Header=syncFields.Enabled.IsChecked==true?"Google同期 · ON":"Google同期 · OFF",Content=syncPanel,IsExpanded=false};void SyncCaption()=>options.Header=syncFields.Enabled.IsChecked==true?"Google同期 · ON":"Google同期 · OFF";syncFields.Enabled.Checked+=(_,_)=>SyncCaption();syncFields.Enabled.Unchecked+=(_,_)=>SyncCaption();fields.Children.Add(options);}
        if(id!=null)
        {
            var timing=new StackPanel();string LocalStamp(DateTimeOffset? value)=>value?.ToLocalTime().ToString("M/d HH:mm")??"未記録";
            Add(timing,Text("実開始： "+LocalStamp(original.ActualStartAtUtc),12,false,Muted),Text("実完了： "+LocalStamp(original.ActualCompletedAtUtc),12,false,Muted),Text("記録された予定変更： "+original.ScheduleChanges.Count+"回",12,false,Muted));
            if(original.ScheduleChanges.Count>0)
            {
                var latest=original.ScheduleChanges[^1];Add(timing,Text("最終変更： "+LocalStamp(latest.RecordedAtUtc),12,false,Muted),Text(LocalStamp(latest.PreviousStartUtc)+" → "+LocalStamp(latest.CurrentStartUtc),12,false,Muted));
            }
            fields.Children.Add(new Expander{Header="時間の記録",Content=timing,IsExpanded=false});
        }
        fields.Children.Add(error);
        string CurrentTime()=>allDay.IsChecked==true?"":Agenda.ReadTime(time.Text)??time.Text.Trim();
        string CurrentEnd()=>allDay.IsChecked==true?"":Agenda.ReadTime(end.Text)??end.Text.Trim();
        void Preview(){previewTitle.Text=string.IsNullOrWhiteSpace(title.Text)?"新しい予定":title.Text.Trim();previewDetail.Text=(date.SelectedDate is DateTime x?DayText(x):"日付未選択")+" · "+(allDay.IsChecked==true?"終日":time.Text==""?"時刻未入力":time.Text+(end.Text==""?"":"〜"+end.Text));error.Text="";}
        void Repeat()
        {
            bool on=Rule()!="";untilPanel.Visibility=on?Visibility.Visible:Visibility.Collapsed;if(syncOptions!=null)syncOptions.Visibility=on?Visibility.Collapsed:Visibility.Visible;error.Text="";
            if(!on||date.SelectedDate is not DateTime first)return;if(until.SelectedDate==null){until.SelectedDate=first.AddDays(Rule() is "day" or "weekday"?4:28);return;}
            try{var dates=EventSeries.Dates(first,until.SelectedDate.Value,Rule());repeatNote.Text=dates.Count+"件を登録します（"+DayText(dates[0])+" ～ "+DayText(dates[^1])+"）"+(syncFields==null?"":"。くり返す予定はこのPCだけに保存します。");}
            catch(ArgumentException ex){repeatNote.Text=ex.Message;}
        }
        repeat.SelectionChanged+=(_,_)=>Repeat();until.SelectedDateChanged+=(_,_)=>Repeat();date.SelectedDateChanged+=(_,_)=>Repeat();
        title.TextChanged+=(_,_)=>Preview();date.SelectedDateChanged+=(_,_)=>Preview();time.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>Preview()));time.SelectionChanged+=(_,_)=>Preview();end.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>Preview()));end.SelectionChanged+=(_,_)=>Preview();allDay.Checked+=(_,_)=>Preview();allDay.Unchecked+=(_,_)=>Preview();Preview();
        SubmitOnEnter(fields,Save,title);
        guard?.Invoke(()=>title.Text.Trim()!=original.Title||Rule()!=""||date.SelectedDate!=SchoolData.ParseDate(original.Date)||CurrentTime()!=original.Time||CurrentEnd()!=original.EndTime||memo.Text!=original.Memo||shareMemo.IsChecked!=original.ShareMemo||syncFields!=null&&(syncFields.Enabled.IsChecked==true)!=(syncFields.Original?.Enabled??false));
        // DatePicker commits native typed date on focus loss; do not silently accept invalid text.
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        void Save()
        {
            if(string.IsNullOrWhiteSpace(title.Text)){error.Text="予定名を入力してください。";title.Focus();return;}
            if(date.SelectedDate is not DateTime d){error.Text="日付を選択してください。";date.Focus();return;}
            Follow();string t=CurrentTime();if(allDay.IsChecked!=true&&Agenda.Minute(t)==null){error.Text="0:00〜23:59 の時刻を入力してください（例 9:30）。";time.Focus();return;}
            string finish=CurrentEnd();if(finish!=""&&(Agenda.Minute(finish) is not int m||Agenda.Minute(t) is not int start||m<=start)){error.Text="終了時刻は同日の開始時刻より後にしてください。";end.Focus();return;}
            var draft=data.Clone();var item=id==null?new LocalEvent():draft.Events.Single(x=>x.Id==id);item.Title=title.Text.Trim();item.Date=SchoolData.Iso(d);item.Time=t;item.EndTime=finish;item.Memo=memo.Text;item.ShareMemo=shareMemo.IsChecked==true;
            if(Rule()!="")
            {
                if(until.SelectedDate is not DateTime last){error.Text="いつまでくり返すかを選んでください。";until.Focus();return;}
                IReadOnlyList<DateTime> dates;try{dates=EventSeries.Dates(d,last,Rule());}catch(ArgumentException ex){error.Text=ex.Message;return;}
                var now=DateTimeOffset.Now;
                foreach(var each in dates){var copy=new LocalEvent{Title=item.Title,Date=SchoolData.Iso(each),Time=t,EndTime=finish,Memo=item.Memo,ShareMemo=item.ShareMemo};EventTiming.Register(copy,now,TimeZoneInfo.Local);draft.Events.Add(copy);}
                ApplyAutomatic(draft);if(Commit(draft))close();return;
            }
            if(!ValidateLocalSync(syncFields,item,out var syncError)){error.Text=syncError;return;}
            if(id==null){EventTiming.Register(item,DateTimeOffset.Now,TimeZoneInfo.Local);draft.Events.Add(item);}
            else try{EventTiming.RecordScheduleChange(original,item,DateTimeOffset.Now,TimeZoneInfo.Local);}catch(InvalidDataException ex){error.Text=ex.Message;return;}
            ApplyAutomatic(draft);
            if(Commit(draft)){AfterLocalSave(syncFields,item);close();}
        }
        var save=Primary("save","保存",Save);actions.Children.Add(save);
        if(syncFields!=null){save.ToolTip="保存（Google同期設定に従います）";}
        if(id!=null)actions.Children.Add(Tool("trash","削除",()=>{if(DeleteEvent(id,Window.GetWindow(fields)))close();}));
        var cancel=Tool("close","キャンセル",()=>{if(cancelInline!=null){cancelInline();return;}var owner=Window.GetWindow(fields);if(owner!=null&&owner!=this)owner.Close();});actions.Children.Add(cancel);
        return FormLayout(id==null?"予定を追加":"予定を編集",syncFields==null?"":"まずこのPCに保存し、選んだときだけGoogleにも送ります。",fields,actions);
    }
    private bool DeleteEvent(string id,Window? owner=null)
    {
        var item=data.Events.Find(x=>x.Id==id);if(item==null)return false;owner??=Front();bool linked=false;
        var all=EventSeries.Members(data,item).ToArray();var later=all.Where(x=>string.CompareOrdinal(x.Date,item.Date)>=0).ToArray();
        LocalEvent[]? chosen=null;string Google(IEnumerable<LocalEvent> list)=>(linked=list.Any(x=>localGoogleSync?.Links.ContainsKey(x.Id)==true))?"\nGoogle側の予定は削除しません。":"";
        // An ordinary entry is removed at once and can be taken back; only a Google copy needs a word first.
        if(all.Length<2){var note=Google(all);if(!linked||MessageBox.Show(owner,"「"+item.Title+"」を削除しますか？"+note,"予定の削除",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)chosen=all;}
        else
        {
            var w=Dialog("予定の削除",430,330);w.Owner=owner;var p=new StackPanel{Margin=new Thickness(18)};
            Add(p,Text(item.Title,17,true),Text(DayText(SchoolData.ParseDate(item.Date))+" · いっしょに登録した同じ名前の予定が、ほかに"+(all.Length-1)+"件あります。"+Google(all),12,false,Muted));var buttons=new StackPanel{Margin=new Thickness(0,12,0,0)};
            void Pick(string label,LocalEvent[] list){var b=Tool("trash",label,()=>{chosen=list;w.Close();});b.HorizontalContentAlignment=HorizontalAlignment.Left;buttons.Children.Add(b);}
            Pick("この日だけ削除",new[]{item});if(later.Length>1&&later.Length<all.Length)Pick($"この日以降の{later.Length}件を削除",later);Pick($"すべての{all.Length}件を削除",all);
            var cancel=Tool("close","キャンセル",w.Close);cancel.HorizontalContentAlignment=HorizontalAlignment.Left;buttons.Children.Add(cancel);p.Children.Add(buttons);w.Content=PageScroll(p);w.ShowDialog();
        }
        if(chosen==null)return false;
        if(chosen.Any(x=>x.Id==activeLocalSyncId)){MessageBox.Show(owner,"この予定の同期中です。少し待ってから削除してください。");return false;}
        var ids=chosen.Select(x=>x.Id).ToHashSet();var draft=data.Clone();draft.Events.RemoveAll(x=>ids.Contains(x.Id));return CommitDelete(draft,"「"+item.Title+"」"+(ids.Count>1?ids.Count+"件":"")+"を削除しました");
    }
    private static FrameworkElement MemoHeader(string memo)
    {
        var p=new StackPanel{Orientation=Orientation.Horizontal};Add(p,Glyph("notebook",14),Text(memo==""?"メモを追加":"メモあり",12,false,Muted));return p;
    }
    private FrameworkElement TaskEditor(string? id,DateTime? due,Action close,Action<Func<bool>>? guard=null,Action? cancelInline=null)
    {
        var original=id==null?new Todo{Due=due.HasValue?SchoolData.Iso(due.Value):""}:data.Tasks.Single(x=>x.Id==id);
        var title=new TextBox{Text=original.Title,FontSize=16,MinHeight=40};var date=new DatePicker{SelectedDate=original.Due==""?null:SchoolData.ParseDate(original.Due)};
        var noDue=new CheckBox{Content="期限なし",IsChecked=original.Due==""};var done=new CheckBox{Content="完了",IsChecked=original.Done,Margin=new Thickness(0,9,0,0)};
        date.IsEnabled=noDue.IsChecked!=true;noDue.Checked+=(_,_)=>date.IsEnabled=false;noDue.Unchecked+=(_,_)=>date.IsEnabled=true;
        var fields=new StackPanel();var error=Text("",12,false,LateTone.Accent);
        var previewTitle=Text("",15,true);var previewDetail=Text("",12,false,TaskTone.Accent);
        Field(fields,"タスク名",title);fields.Children.Add(noDue);Field(fields,"期限",date);fields.Children.Add(DateShortcuts(date,()=>{noDue.IsChecked=false;date.IsEnabled=true;}));if(cancelInline!=null)fields.Children.Add(CalendarDraftContext(date,noDue));if(id!=null)fields.Children.Add(done);
        var memo=new TextBox{Text=original.Memo,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=70,MaxLength=4000};var memoBox=new StackPanel();Field(memoBox,"メモ",memo);
        var memoExpander=new Expander{Header=MemoHeader(original.Memo),Content=memoBox,IsExpanded=false,Margin=new Thickness(0,5,0,3)};memo.TextChanged+=(_,_)=>memoExpander.Header=MemoHeader(memo.Text);fields.Children.Add(memoExpander);
        if(ValidationProfile.PreviewSync&&!demo){var sync=Text(TaskSyncHint(),11,false,Muted);var settings=WidgetButton(Glyph("settings",14),"タスク同期設定",()=>{ConfigureTaskSync(Window.GetWindow(fields));sync.Text=TaskSyncHint();});settings.Padding=new Thickness(3);settings.MinHeight=23;var foot=Horizontal();Add(foot,sync,settings);fields.Children.Add(foot);}
        fields.Children.Add(error);
        string CurrentDue()=>noDue.IsChecked==true?"":date.SelectedDate.HasValue?SchoolData.Iso(date.SelectedDate.Value):"";
        void Preview(){previewTitle.Text=string.IsNullOrWhiteSpace(title.Text)?"新しいタスク":title.Text.Trim();previewDetail.Text=(noDue.IsChecked==true?"期限なし":date.SelectedDate is DateTime d?DayText(d):"期限未選択")+(done.IsChecked==true?" · 完了":" · 未完了");error.Text="";}
        title.TextChanged+=(_,_)=>Preview();date.SelectedDateChanged+=(_,_)=>Preview();noDue.Checked+=(_,_)=>Preview();noDue.Unchecked+=(_,_)=>Preview();done.Checked+=(_,_)=>Preview();done.Unchecked+=(_,_)=>Preview();Preview();
        SubmitOnEnter(fields,Save,title);
        guard?.Invoke(()=>title.Text.Trim()!=original.Title||CurrentDue()!=original.Due||done.IsChecked!=original.Done||memo.Text!=original.Memo||(noDue.IsChecked!=true&&!date.SelectedDate.HasValue));
        var actions=new WrapPanel();
        void Save()
        {
            if(string.IsNullOrWhiteSpace(title.Text)){error.Text="タスク名を入力してください。";title.Focus();return;}
            if(noDue.IsChecked!=true&&!date.SelectedDate.HasValue){error.Text="期限を選択するか、期限なしを選んでください。";return;}
            var draft=data.Clone();var item=id==null?new Todo():draft.Tasks.Single(x=>x.Id==id);item.Title=title.Text.Trim();item.Due=CurrentDue();item.Done=done.IsChecked==true;item.Memo=memo.Text;if(id==null)draft.Tasks.Add(item);
            if(Commit(draft,syncTasks:true))close();
        }
        var save=Primary("save","保存",Save);actions.Children.Add(save);
        if(id!=null)actions.Children.Add(Tool("trash","削除",()=>{if(DeleteTask(id))close();}));
        var cancel=Tool("close","キャンセル",()=>{if(cancelInline!=null){cancelInline();return;}var owner=Window.GetWindow(fields);if(owner!=null&&owner!=this)owner.Close();});actions.Children.Add(cancel);
        return FormLayout(id==null?"タスクを追加":"タスクを編集","",fields,actions);
    }
}
