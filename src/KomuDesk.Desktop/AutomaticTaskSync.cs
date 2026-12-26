using System.Windows;
using System.Windows.Controls;
using KomuDesk.Core;
using KomuDesk.Calendar;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private string TaskSyncHint()
    {
        if(localGoogleSync?.AutoTasksEnabled!=true)return "Google同期：OFF";
        return LocalGoogleReady&&OwnedSyncChoices().Any(c=>c.Id==localGoogleSync.TaskCalendar)?"Google同期：自動":"Google同期：設定・認証を確認";
    }
    private void ConfigureTaskSync(Window? owner=null)
    {
        if(!ValidationProfile.PreviewSync||localGoogleBusy||privateRosterOpen||updateBusy)return;
        if(!LocalGoogleReady){MessageBox.Show(owner??this,"Google連携で所有カレンダーへの書き込み権限を有効にしてください。");return;}
        var w=Dialog("タスクのGoogle同期",460,350);if(owner!=null)w.Owner=owner;
        var state=localGoogleSync!;
        var enabled=new CheckBox{Content="今後のタスクを保存時に自動同期",IsChecked=state.AutoTasksEnabled};
        var choose=new ComboBox{ItemsSource=OwnedSyncChoices(),DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=state.TaskCalendar!=""?state.TaskCalendar:state.DefaultCalendar};
        if(choose.SelectedIndex<0&&choose.Items.Count==1)choose.SelectedIndex=0;
        var hint=Text("新規・編集・完了切替をGoogleの終日予定（□ 未完了・✓ 完了）に反映します。期限なしは初回保存日を使用。タスクのメモは送信しません。既存項目の表記変更は一括同期で確認してください。",12,false,Muted);hint.TextWrapping=TextWrapping.Wrap;
        var p=new StackPanel{Margin=new Thickness(16)};Add(p,Text("自動同期",20,true),enabled,Text("同期先（所有カレンダー）",12,false,Muted),choose,hint);
        p.Children.Add(Primary("save","設定を保存",()=>{
            try
            {
                bool on=enabled.IsChecked==true;
                if(on)
                {
                    if(choose.SelectedValue is not string id){MessageBox.Show(w,"同期先を選択してください。");return;}
                    if(MessageBox.Show(w,"今後、タスクを保存・完了切替するたびに、タスク名・期限・完了状態を指定カレンダーへ送信します。機密情報を含めないでください。","自動同期を有効化",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    if(!EnsureLocalCalendarSelected(id))throw new InvalidOperationException();
                }
                var next=localGoogleSync!.Copy();next.AutoTasksEnabled=on;if(on)next.TaskCalendar=(string)choose.SelectedValue;
                LocalGoogleSyncVault.Save(next);localGoogleSync=next;googleStatus=TaskSyncHint();w.Close();
            }
            catch{MessageBox.Show(w,"同期設定を保存できませんでした。");}
        }));
        p.Children.Add(Btn("閉じる",w.Close));w.Content=PageScroll(p);w.ShowDialog();
    }
    private void QueueChangedTasks(SchoolData previous,SchoolData current)
    {
        if(localGoogleSync?.AutoTasksEnabled!=true||!ValidationProfile.PreviewSync||privateRosterOpen||updateBusy)return;
        try
        {
            var state=localGoogleSync.Copy();string cal=state.TaskCalendar;if(cal=="")return;
            var changes=new List<(string LocalId,LocalGoogleLink Link,GoogleEditDraft Draft)>();
            foreach(var task in current.Tasks)
            {
                var before=previous.Tasks.Find(t=>t.Id==task.Id);
                if(before!=null&&before.Title==task.Title&&before.Due==task.Due&&before.Done==task.Done)continue;
                var key="task:"+task.Id;var old=state.Links.GetValueOrDefault(key);
                if(old!=null&&(!old.Enabled||old.CalendarId!=cal||old.Status=="conflict"))continue; // conflict requires explicit review, not automatic replay
                var link=(old??new LocalGoogleLink(cal,Guid.NewGuid().ToString("N"),state.DefaultMinutes,true,"pending",null)) with{Enabled=true,Status="pending",TaskDisplayDate=old?.TaskDisplayDate??SchoolData.Iso(DateTime.Today)};
                var draft=TaskDraft(task,link.TaskDisplayDate!);
                try{OwnedCalendarEditClient.ValidateDraft(draft);}catch{continue;}
                state.Links[key]=link;changes.Add((key,link,draft));
            }
            if(changes.Count==0)return;
            if(!demo)LocalGoogleSyncVault.Save(state);localGoogleSync=state;
            if(!demo&&LocalGoogleReady&&OwnedSyncChoices().Any(c=>c.Id==cal)&&EnsureLocalCalendarSelected(cal))
            {
                foreach(var change in changes)localSyncQueue.Enqueue(new(change.LocalId,change.Link,change.Draft,true));
                _=DrainLocalGoogleQueueAsync();
            }
        }
        catch{googleStatus="タスクをこのPCに保存しました。同期設定・通信を確認してください。";}
    }
    private void CheckAutoTaskSyncUi()
    {
        if(!ValidationProfile.PreviewSync)return;
        localGoogleSync!.AutoTasksEnabled=true;localGoogleSync.TaskCalendar="fictional-owned";
        var previous=data.Clone();var next=data.Clone();var task=new Todo{Title="架空自動タスク"};next.Tasks.Add(task);data=next;
        QueueChangedTasks(previous,next);var key="task:"+task.Id;
        var link=localGoogleSync.Links[key];if(link.Status!="pending"||link.TaskDisplayDate!=SchoolData.Iso(DateTime.Today)||DraftForSyncKey(key,link)!.Title!="□ 架空自動タスク")throw new InvalidOperationException("automatic task intent");
        previous=data.Clone();next=data.Clone();next.Tasks.Single(t=>t.Id==task.Id).Done=true;data=next;QueueChangedTasks(previous,next);
        if(localGoogleSync.Links[key].EventId!=link.EventId||DraftForSyncKey(key,link)!.Title!="✓ 架空自動タスク")throw new InvalidOperationException("automatic task completion stable link");
        previous=data.Clone();next=data.Clone();next.Tasks.Single(t=>t.Id==task.Id).Done=false;data=next;QueueChangedTasks(previous,next);
        if(localGoogleSync.Links[key].EventId!=link.EventId||DraftForSyncKey(key,link)!.Title!="□ 架空自動タスク")throw new InvalidOperationException("automatic task reopen stable link");
        var queued=new LocalSyncRequest(key,localGoogleSync.Links[key],DraftForSyncKey(key,localGoogleSync.Links[key])!,true);
        if(!AutomaticTaskRequestAllowed(queued))throw new InvalidOperationException("automatic request current consent");
        localGoogleSync.TaskCalendar="fictional-other";if(AutomaticTaskRequestAllowed(queued))throw new InvalidOperationException("automatic request changed destination");localGoogleSync.TaskCalendar="fictional-owned";
        localGoogleSync.AutoTasksEnabled=false;if(AutomaticTaskRequestAllowed(queued)||!AutomaticTaskRequestAllowed(queued with{AutomaticTask=false}))throw new InvalidOperationException("automatic request disabled vs explicit review");previous=data.Clone();next=data.Clone();var other=new Todo{Title="架空同期OFF"};next.Tasks.Add(other);data=next;QueueChangedTasks(previous,next);
        if(localGoogleSync.Links.ContainsKey("task:"+other.Id))throw new InvalidOperationException("automatic task disabled");
    }
}
