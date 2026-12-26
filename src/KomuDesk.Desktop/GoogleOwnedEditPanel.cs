using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using KomuDesk.Calendar;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    // Default builds cannot start edit OAuth or issue a live PATCH.
    private static bool GoogleEditBuildEnabled
    {
        get
        {
#if KOMU_DESK_GOOGLE_EDIT_VALIDATION || KOMU_DESK_M20_PREVIEW
            return true;
#else
            return false;
#endif
        }
    }
    private void GoogleOwnedEdit(GoogleEvent cached,Window owner)
    {
        if(ValidationProfile.PreviewSync||ValidationProfile.Isolated||localGoogleBusy||!GoogleEditBuildEnabled||demo||privateRosterOpen||updateBusy||googleVault==null||googleState?.Session.EditMode!=true)return;
        var initial=googleState;var session=initial.Session;
        if(!session.SelectedIds.Contains(cached.CalendarId))return;
        var w=Dialog("Google予定の限定編集（検証用）",580,660,false);w.Owner=owner;
        using var auth=new GoogleCalendarClient();
        using var client=new OwnedCalendarEditClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
        var p=new StackPanel{Margin=new Thickness(14)};
        Add(p,Text("Google予定の限定編集",22,true),Text("所有・単発・参加者なしの通常予定だけが対象です。生徒氏名・学籍番号・成績・出欠・備考などの個人情報を入力しないでください。",12,false,Muted));
        var title=new TextBox{IsEnabled=false};var start=new TextBox{IsEnabled=false};var end=new TextBox{IsEnabled=false};var allDay=new CheckBox{Content="終日",IsEnabled=false};
        var status=Text("最新の予定を取得して所有権・版を確認してください。",12,false,Muted);status.TextWrapping=TextWrapping.Wrap;
        EditableGoogleEvent? reviewed=null;GoogleEditDraft? approved=null;CancellationTokenSource? operation=null;
        var changes=Text("",13,false,Muted);changes.TextWrapping=TextWrapping.Wrap;
        Button? fetch=null,preview=null,send=null;
        void Enable()
        {
            bool idle=operation==null;bool loaded=idle&&reviewed!=null;
            title.IsEnabled=start.IsEnabled=end.IsEnabled=allDay.IsEnabled=loaded;
            if(fetch!=null)fetch.IsEnabled=idle;if(preview!=null)preview.IsEnabled=loaded;if(send!=null)send.IsEnabled=loaded&&approved!=null;
        }
        void Invalidate(){approved=null;changes.Text="";Enable();}
        title.TextChanged+=(_,_)=>Invalidate();start.TextChanged+=(_,_)=>Invalidate();end.TextChanged+=(_,_)=>Invalidate();allDay.Click+=(_,_)=>Invalidate();
        async Task Run(Func<CancellationToken,Task> work)
        {
            if(operation!=null)return;using var ct=new CancellationTokenSource();operation=ct;Enable();
            try{await work(ct.Token);}
            catch(OperationCanceledException){status.Text="中止しました。送信結果が不明な場合は最新予定を取得してください。";}
            catch{status.Text="権限・通信・予定の状態を確認できません。再取得してください。";}
            finally{operation=null;Enable();}
        }
        fetch=Btn("最新の予定を取得",()=>{});
        fetch.Click+=async (_,_)=>await Run(async ct=>{
            reviewed=null;approved=null;changes.Text="";var access=await auth.EditAccessAsync(session,ct);
            var actual=await client.ReadAsync(cached.CalendarId,cached.Id,access.Token,session.SelectedIds,access.Scopes,true,ct);
            title.Text=actual.Event.Title;start.Text=actual.Event.Start;end.Text=actual.Event.End;allDay.IsChecked=actual.Event.AllDay;reviewed=actual;
            status.Text="所有権と最新の版を確認しました。";
        });
        GoogleEditDraft Draft()=>new(title.Text,start.Text.Trim(),end.Text.Trim(),allDay.IsChecked==true);
        preview=Btn("変更差分を確認",()=>{
            try{
                if(reviewed==null)return;var draft=Draft();OwnedCalendarEditClient.ValidateDraft(draft);
                var old=reviewed.Event;
                approved=draft;changes.Text=$"変更前：{old.Title}\n{old.Start} ～ {old.End}\n変更後：{draft.Title}\n{draft.Start} ～ {draft.End}";
                status.Text="差分を確認してください。送信はまだ行っていません。";Enable();
            }catch(InvalidOperationException ex){status.Text=ex.Message;}
        });
        send=Btn("確認してGoogleに送信",()=>{});
        send.Click+=async (_,_)=>{
            if(reviewed==null||approved==null||approved!=Draft()||googleState!=initial)return;
            var snapshot=reviewed;var draft=approved;
            if(MessageBox.Show(w,"表示した差分をGoogle側の予定に反映しますか？送信後は再取得して確認します。","Google予定変更",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            reviewed=null;approved=null;
            await Run(async ct=>{
                var access=await auth.EditAccessAsync(session,ct);
                var result=await client.ApplyAsync(snapshot,draft,access.Token,session.SelectedIds,access.Scopes,true,true,ct);
                status.Text=result.State switch{"applied"=>"Google側の変更を再取得して確認しました。","unchanged"=>"変更はありません。","conflict"=>"予定が他で変更されています。再取得して確認してください。","rejected"=>"Googleが変更を拒否しました。","unknown"=>"結果が確定できません。自動再送しません。Googleで現在の予定を確認してください。",_=>"結果を確認できません。"};
                if(result.State=="applied"&&result.Observed!=null&&googleState==initial&&initial.Snapshot is {} old)
                {
                    try{
                        var updated=result.Observed.Event;var events=old.Events.Where(x=>x.CalendarId!=updated.CalendarId||x.Id!=updated.Id).ToList();
                        var a=SchoolData.ParseDate(old.From);var z=SchoolData.ParseDate(old.To);if(Enumerable.Range(0,(z-a).Days+1).Any(n=>updated.OnDate(a.AddDays(n))))events.Add(updated);
                        var next=new GoogleState(session,old with{Events=events});googleVault.Save(next);googleState=next;RefreshAutomaticAcademicGoogle();googleStatus="限定編集の反映を確認・年間境界は未変更";Render();
                    }catch{status.Text+=" このPCの予定の更新に失敗しました。手動同期してください。";}
                }
            });
        };
        Add(p,fetch,Text("予定名"),title,allDay,Text("開始（終日 yyyy-MM-dd／時刻付き RFC3339）"),start,Text("終了（終日は最終日の翌日）"),end,preview,changes,status,send,Btn("中止",()=>operation?.Cancel()),Btn("閉じる",w.Close));
        w.Closing+=(_,e)=>{if(operation!=null){operation.Cancel();e.Cancel=true;}};
        Enable();w.Content=PageScroll(p);w.ShowDialog();
    }
}
