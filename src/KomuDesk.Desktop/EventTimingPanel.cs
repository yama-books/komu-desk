using System.Windows;
using System.IO;
using System.Text.Json;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private void RecordEventStart(string id)
    {
        var original=data.Events.Find(e=>e.Id==id);if(original==null||original.ActualStartAtUtc!=null)return;
        if(MessageBox.Show(dayDetailWindow??management??this,"この予定の実際の開始時刻を現在時刻としてローカルに記録しますか？","開始記録",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var draft=data.Clone();if(EventTiming.MarkStarted(draft.Events.Single(e=>e.Id==id),DateTimeOffset.Now,TimeZoneInfo.Local)&&Commit(draft))refreshManagement?.Invoke();
    }
    private void RecordEventCompletion(string id)
    {
        var original=data.Events.Find(e=>e.Id==id);if(original==null||original.ActualStartAtUtc==null||original.ActualCompletedAtUtc!=null)return;
        if(MessageBox.Show(dayDetailWindow??management??this,"この予定の実際の完了時刻を現在時刻としてローカルに記録しますか？","完了記録",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var draft=data.Clone();
        if(!EventTiming.MarkCompleted(draft.Events.Single(e=>e.Id==id),DateTimeOffset.Now)){MessageBox.Show(dayDetailWindow??management??this,"実開始時刻と現在時刻を確認してください。");return;}
        if(Commit(draft))refreshManagement?.Invoke();
    }
    private void ExportEventTiming()
    {
        if(demo)return;
        var dialog=new Microsoft.Win32.SaveFileDialog{Title="予定の時間記録（分析連携）",Filter="JSON (*.json)|*.json",FileName="komu-schedule-timing.json",OverwritePrompt=true};
        if(dialog.ShowDialog(management??this)!=true)return;
        try{
            var json=JsonSerializer.Serialize(EventTiming.Export(data.Events,DateTimeOffset.Now,TimeZoneInfo.Local),new JsonSerializerOptions{WriteIndented=true});
            File.WriteAllText(dialog.FileName,json);
            MessageBox.Show(management??this,"時間情報のみを出力しました。予定名・メモ・名列・出欠は含みません。","分析用データ");
        }catch(Exception){MessageBox.Show(management??this,"出力できませんでした。既存のアプリデータは変更していません。");}
    }
}
