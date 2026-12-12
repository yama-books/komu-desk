using System.Windows;
using System.Windows.Controls;
using KomuDesk.Calendar;
using KomuDesk.Core;
namespace KomuDesk.Desktop;

internal sealed partial class DeskWindow
{
    private sealed record BulkSyncRow(string Key,string Type,string Title,string Date,string Status,GoogleEditDraft? Draft,LocalGoogleLink? Link)
    {
        public bool Eligible=>Draft!=null&&Link!=null;
    }
    private GoogleEditDraft TaskDraft(Todo task,string fallback)
    {
        var date=task.Due==""?fallback:task.Due;
        var day=SchoolData.ParseDate(date);
        return new((task.Done?"✓ ":"□ ")+task.Title,date,SchoolData.Iso(day.AddDays(1)),true);
    }
    private GoogleEditDraft? DraftForSyncKey(string key,LocalGoogleLink link)
    {
        if(key.StartsWith("task:",StringComparison.Ordinal))
        {
            var task=data.Tasks.Find(x=>x.Id==key[5..]);return task==null?null:TaskDraft(task,link.TaskDisplayDate??"");
        }
        var e=data.Events.Find(x=>x.Id==key);return e==null?null:LocalDraft(e,link.Minutes);
    }
    private List<BulkSyncRow> BuildBulkRows(string calendar,string undated,bool events,bool tasks,bool pendingOnly=false)
    {
        var rows=new List<BulkSyncRow>();
        var state=localGoogleSync!;
        void AddRow(string key,string kind,string title,string date,string? taskDate)
        {
            var old=state.Links.GetValueOrDefault(key);
            if(pendingOnly&&(old==null||!old.Enabled||old.Status!="pending"||old.CalendarId!=calendar))return;
            if(old!=null&&old.CalendarId!=calendar){rows.Add(new(key,kind,title,date,"別の同期先・対象外",null,null));return;}
            try
            {
                var link=old??new LocalGoogleLink(calendar,Guid.NewGuid().ToString("N"),state.DefaultMinutes,true,"pending",null);
                if(taskDate!=null&&link.TaskDisplayDate==null)link=link with{TaskDisplayDate=taskDate};
                var draft=DraftForSyncKey(key,link)??throw new InvalidOperationException();
                if(!ValidationProfile.AllowsTitle(draft.Title))throw new InvalidOperationException();
                OwnedCalendarEditClient.ValidateDraft(draft);
                rows.Add(new(key,kind,draft.Title+(draft.Description==null?"":" [共有メモ: "+draft.Description+"]"),draft.Start,old==null?"新規":old.Status=="conflict"?"競合確認":old.Status=="synced"?"照合・更新":"再同期",draft,link));
            }
            catch{rows.Add(new(key,kind,title,date,"日付・内容要確認",null,null));}
        }
        if(events)foreach(var e in data.Events)AddRow(e.Id,"予定",e.Title,e.Date,null);
        if(tasks)foreach(var t in data.Tasks)AddRow("task:"+t.Id,t.Done?"完了タスク":"タスク",t.Title,t.Due,undated);
        return rows.OrderBy(r=>r.Date,StringComparer.Ordinal).ThenBy(r=>r.Type,StringComparer.Ordinal).ToList();
    }
    private void BulkGoogleSync(Window owner,bool retryOnly=false)
    {
        if(!ValidationProfile.PreviewSync||!LocalGoogleReady||localGoogleBusy||privateRosterOpen||updateBusy)return;
        var w=Dialog(retryOnly?"同期待ちの確認・再送":"既存の予定・タスクを一括同期",870,690);w.Owner=owner;
        var flow=new GuidedFlow(retryOnly?"同期待ちの確認・再送":"一括同期","名列・出欠・授業実績は送信しません。",("同期先と対象を選ぶ","所有するカレンダーと、送信する種類を選択します。"),("送信内容を確認する","一覧に表示された予定・タスクの内容を確認します。"),("確認して同期する","最終確認後に送信し、結果を表示します。"));
        var top=new StackPanel();
        var calendars=OwnedSyncChoices();
        var preferred=retryOnly?calendars.FirstOrDefault(c=>localGoogleSync!.Links.Values.Any(l=>l.Enabled&&l.Status=="pending"&&l.CalendarId==c.Id))?.Id:localGoogleSync!.DefaultCalendar;
        var choose=new ComboBox{ItemsSource=calendars,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=preferred,MinHeight=34};
        if(choose.SelectedIndex<0&&choose.Items.Count==1)choose.SelectedIndex=0;
        var events=new CheckBox{Content="既存のローカル予定",IsChecked=true};var tasks=new CheckBox{Content="既存のタスク（完了済み含む）",IsChecked=true};
        var pendingOnly=new CheckBox{Content="同期待ちだけ（再送の確認）",IsChecked=retryOnly,IsEnabled=!retryOnly};
        var date=new DatePicker{SelectedDate=DateTime.Today};var remember=new CheckBox{Content="このカレンダーを今後の予定同期先にする",IsChecked=!retryOnly,IsEnabled=!retryOnly};
        var note=Text("Googleカレンダーでは □ 未完了・✓ 完了の終日予定として表示します。期限なしは指定日に表示（元の期限は不変）。以前と異なる同期先には複製しません。",12,false,Muted);note.TextWrapping=TextWrapping.Wrap;
        Field(top,"同期先",choose);var kinds=new WrapPanel();Add(kinds,events,tasks,pendingOnly);top.Children.Add(kinds);var options=new StackPanel();Field(options,"期限なしタスクの表示日（初回登録時）",date);Add(options,note);var dateSummary=Text("",12,false,Muted);Add(top,dateSummary,new Expander{Header="期限なしタスクの表示日を変更（任意）",Content=options},remember);flow.Put(flow.First,top);
        var footer=new StackPanel();
        var status=Text("",12,false,Muted);status.TextWrapping=TextWrapping.Wrap;
        var actions=new WrapPanel();Add(footer,status,actions);
        var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Extended;grid.Columns.Add(Col("種類","Type"));grid.Columns.Add(Col("送信内容","Title"));grid.Columns.Add(Col("開始日・時刻","Date"));grid.Columns.Add(Col("判定","Status"));grid.Height=260;flow.Put(flow.Second,grid);
        List<BulkSyncRow> rows=new();
        bool sending=false;
        var send=ImportAction("確認して同期",()=>{});
        var stop=Btn("停止",()=>{localSyncCancel=true;status.Text="現在の通信終了後に停止します。";});stop.IsEnabled=false;
        var close=Btn("閉じる",w.Close);Add(actions,send,stop,close);flow.Put(flow.Third,footer);
        void Refresh()
        {
            rows=choose.SelectedValue is string cal&&date.SelectedDate is DateTime day?BuildBulkRows(cal,SchoolData.Iso(day),events.IsChecked==true,tasks.IsChecked==true,pendingOnly.IsChecked==true):new();
            grid.ItemsSource=rows;dateSummary.Text="期限なしタスクの初回表示日："+(date.SelectedDate is DateTime selectedDay?SchoolData.Iso(selectedDay):"未指定");send.IsEnabled=!sending&&rows.Any(r=>r.Eligible);flow.Stage(sending?3:choose.SelectedValue is not string?1:2);FlowActionEmphasis(send,send.IsEnabled);
            status.Text=choose.SelectedValue is not string?"所有する同期先を選択してください。":rows.Count==0?"対象項目はありません。":$"対象 {rows.Count(r=>r.Eligible)}件 / 確認・対象外 {rows.Count(r=>!r.Eligible)}件";
        }
        choose.SelectionChanged+=(_,_)=>Refresh();date.SelectedDateChanged+=(_,_)=>Refresh();events.Click+=(_,_)=>Refresh();tasks.Click+=(_,_)=>Refresh();pendingOnly.Click+=(_,_)=>{remember.IsEnabled=pendingOnly.IsChecked!=true;if(pendingOnly.IsChecked==true)remember.IsChecked=false;Refresh();};
        send.Click+=async (_,_)=>{
            if(sending||localGoogleBusy||choose.SelectedValue is not string cal)return;
            var selected=rows.Where(r=>r.Eligible).ToArray();
            if(selected.Length==0)return;
            if(MessageBox.Show(w,$"一覧に表示された {selected.Length}件の予定・タスク名、日付・時刻、共有メモを、選択した所有カレンダーへ送信します。機密情報がないことを確認してください。競合は上書きしません。","一括同期の確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            sending=true;flow.Stage(3);flow.Reveal(flow.Third);send.IsEnabled=false;stop.IsEnabled=true;close.IsEnabled=false;top.IsEnabled=false;localBulkRunning=true;
            try
            {
                if(!EnsureLocalCalendarSelected(cal))throw new InvalidOperationException("同期先の設定に失敗しました。");
                var next=localGoogleSync!.Copy();
                if(remember.IsChecked==true&&pendingOnly.IsChecked!=true){next.DefaultCalendar=cal;next.DefaultEnabled=true;}
                foreach(var row in selected)
                {
                    var link=row.Link! with{Enabled=true,Status="pending"};
                    if(pendingOnly.IsChecked==true&&(!next.Links.TryGetValue(row.Key,out var pending)||!pending.Enabled||pending.Status!="pending"||pending.CalendarId!=cal||pending.EventId!=link.EventId))throw new InvalidOperationException("同期待ちの状態が変わりました。再確認してください。");
                    if(DraftForSyncKey(row.Key,link)!=row.Draft)throw new InvalidOperationException("一覧の内容が変更されました。再確認してください。");
                    next.Links[row.Key]=link;
                }
                LocalGoogleSyncVault.Save(next);localGoogleSync=next;
                foreach(var row in selected)localSyncQueue.Enqueue(new(row.Key,next.Links[row.Key],row.Draft!));
                string Summary()
                {
                    int ok=selected.Count(r=>localGoogleSync!.Links.GetValueOrDefault(r.Key)?.Status=="synced");
                    int conflict=selected.Count(r=>localGoogleSync!.Links.GetValueOrDefault(r.Key)?.Status=="conflict");
                    return $"同期済み {ok}件 / 競合 {conflict}件 / 同期待ち {selected.Length-ok-conflict}件";
                }
                localSyncProgress=()=>status.Text=Summary();status.Text=Summary();
                await DrainLocalGoogleQueueAsync();googleStatus=Summary();status.Text=googleStatus;
            }
            catch{googleStatus="一括同期を完了できませんでした。保存済みデータを維持します。";status.Text=googleStatus;}
            finally{localSyncProgress=null;localBulkRunning=false;localSyncCancel=false;sending=false;stop.IsEnabled=false;close.IsEnabled=true;top.IsEnabled=true;Refresh();flow.Stage(3);status.Text=googleStatus;}
        };
        w.Closing+=(_,e)=>{if(sending){e.Cancel=true;localSyncCancel=true;status.Text="現在の通信終了後に停止します。";}};
        Refresh();w.Content=flow.View();w.ShowDialog();
    }
    private void CheckBulkLocalSyncUi()
    {
        if(!demo)return;
        var old=googleState!;
        googleState=old with{Session=old.Session with{SelectedIds=new()}};
        var unlinked=new LocalEvent{Title="架空未同期",Date=SchoolData.Iso(DateTime.Today)};data.Events.Add(unlinked);
        var controls=AddLocalSyncFields(new StackPanel(),unlinked.Id,true)!;
        if(!controls.Enabled.IsEnabled||controls.Calendar.Items.Count!=1||!EnsureLocalCalendarSelected("fictional-owned"))throw new InvalidOperationException("existing unlinked local sync without selected calendar");
        var onlyReader=googleState!;googleState=onlyReader with{Session=onlyReader.Session with{Calendars=onlyReader.Session.Calendars.Where(c=>c.AccessRole=="reader").ToList()}};
        if(AddLocalSyncFields(new StackPanel(),unlinked.Id,true)!.Enabled.IsEnabled)throw new InvalidOperationException("reader-only calendar must not enable write");
        googleState=onlyReader;data.Events.Remove(unlinked);
        var e=data.Events.First();var before=localGoogleSync!.Links[e.Id].EventId;
        data.Tasks.Add(new Todo{Title="架空期限付き",Due="2030-04-04"});
        data.Tasks.Add(new Todo{Title="架空期限なし",Done=true});
        var rows=BuildBulkRows("fictional-owned","2030-04-05",true,true);
        if(rows.Count!=3||rows.Any(r=>!r.Eligible)||rows.Single(r=>r.Key==e.Id).Link!.EventId!=before)throw new InvalidOperationException("bulk plan or stable id");
        var dated=rows.Single(r=>r.Type=="タスク");var undated=rows.Single(r=>r.Type=="完了タスク");
        if(dated.Draft!.Start!="2030-04-04"||undated.Draft!.Start!="2030-04-05"||dated.Draft.Title!="□ 架空期限付き"||undated.Draft.Title!="✓ 架空期限なし"||dated.Draft.Description!=null||undated.Draft.Description!=null||data.Tasks.Last().Due!="")throw new InvalidOperationException("task mapping");
        localGoogleSync.Links[undated.Key]=undated.Link!;
        var repeated=BuildBulkRows("fictional-owned","2030-04-06",true,true).Single(r=>r.Key==undated.Key);
        if(repeated.Link!.EventId!=undated.Link!.EventId||repeated.Draft!.Start!="2030-04-05")throw new InvalidOperationException("undated retry stable");
        localGoogleSync.Links[undated.Key]=undated.Link! with{Status="pending",Enabled=true};
        var pending=BuildBulkRows("fictional-owned","2030-04-06",true,true,true);
        if(!pending.Any(r=>r.Key==undated.Key&&r.Link!.EventId==undated.Link!.EventId)||pending.Any(r=>r.Link==null||!r.Link.Enabled||r.Link.Status!="pending")||pending.Any(r=>r.Key==dated.Key))throw new InvalidOperationException("pending retry must exclude new items");
        localGoogleSync.Links[undated.Key]=undated.Link! with{Status="conflict",Enabled=true};
        if(BuildBulkRows("fictional-owned","2030-04-06",true,true,true).Any(r=>r.Key==undated.Key)||BuildBulkRows("other","2030-04-06",true,true,true).Count!=0)throw new InvalidOperationException("pending retry must exclude conflicts and other calendars");
        if(BuildBulkRows("other","2030-04-05",true,true).Single(r=>r.Key==e.Id).Eligible)throw new InvalidOperationException("bulk cross calendar duplication");
        googleState=old;
    }
}
