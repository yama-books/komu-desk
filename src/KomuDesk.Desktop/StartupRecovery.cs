using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KomuDesk.Core;

namespace KomuDesk.Desktop;

// Shown only when the ordinary school store cannot be read, or is gone while its copies remain. Nothing is replaced without a choice.
internal static class StartupRecovery
{
    internal static SchoolData? Load(LocalStore store,DateTime now)
    {
        if(!File.Exists(store.PathOnDisk))return LoadMissing(store,now);
        try{return store.Load(now);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("保存データを開けませんでした。ほかのアプリが使用中の可能性があります。データは変更していません。少し待ってから起動し直してください。","KOMU DESK");return null;
        }
        catch(Exception)
        {
            if(StoreRecovery.IsNewerFormat(store.PathOnDisk))
            {
                MessageBox.Show("保存データは、この版より新しいKOMU DESKで作成されています。データは変更していません。新しい版で起動してください。","KOMU DESK");return null;
            }
            var candidates=StoreRecovery.Candidates(store.PathOnDisk,now);
            if(candidates.Count==0)
            {
                MessageBox.Show("保存データを読み込めず、このPCに使える控えもありませんでした。データは変更していません。\n保存場所："+store.PathOnDisk,"KOMU DESK");return null;
            }
            var chosen=Choose(candidates);if(chosen==null)return null;
            try{StoreRecovery.Recover(store.PathOnDisk,chosen,now);return store.Load(now);}
            catch(Exception){MessageBox.Show("控えから復旧できませんでした。元のファイルと控えは残しています。","KOMU DESK");return null;}
        }
    }
    // A first start has no copies. A store that vanished must not silently become an empty one.
    private static SchoolData? LoadMissing(LocalStore store,DateTime now)
    {
        try
        {
            var candidates=StoreRecovery.Candidates(store.PathOnDisk,now);if(candidates.Count==0)return store.Load(now);
            var w=Build(candidates,out var list,true);
            if(w.ShowDialog()!=true)return null;
            if(list.SelectedIndex<0)StoreRecovery.PreservePrevious(store.PathOnDisk,now);
            else StoreRecovery.Recover(store.PathOnDisk,candidates[list.SelectedIndex],now);
            return store.Load(now);
        }
        catch(Exception){MessageBox.Show("保存データを用意できませんでした。控えは残しています。少し待ってから起動し直してください。","KOMU DESK");return null;}
    }
    internal static string Describe(RecoveryCandidate c)=>$"{c.SavedAt:M月d日 HH:mm}  {c.Kind}\n担当授業 {c.Data.Groups.Count}・授業の記録 {c.Data.Actuals.Count}・予定 {c.Data.Events.Count}・タスク {c.Data.Tasks.Count}";
    private static RecoveryCandidate? Choose(IReadOnlyList<RecoveryCandidate> candidates)
    {
        var w=Build(candidates,out var list);
        return w.ShowDialog()==true?candidates[list.SelectedIndex]:null;
    }
    internal static Window Build(IReadOnlyList<RecoveryCandidate> candidates,out ListBox list,bool missing=false)
    {
        var w=new Window{Title="KOMU DESK · 保存データの復旧",Width=560,Height=460,MinWidth=420,MinHeight=360,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Yu Gothic UI, Meiryo, Segoe UI"),Background=new SolidColorBrush(Color.FromRgb(0xF7,0xF7,0xF5))};
        var root=new DockPanel{Margin=new Thickness(20)};
        var head=new StackPanel{Margin=new Thickness(0,0,0,12)};
        head.Children.Add(new TextBlock{Text=missing?"保存データが見つかりません":"保存データを読み込めませんでした",FontSize=20,FontWeight=FontWeights.SemiBold});
        head.Children.Add(new TextBlock{Text=missing?"控えを選ぶと、その時点の内容で起動します。保存データを別の場所へ動かしたときは、何もせず閉じて、元の場所に戻してください。":"控えを選んで起動してください。読めなかったファイルは消さずに残します。名列と出欠は変わりません。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0),FontSize=13});
        DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var box=new ListBox{FontSize=13,HorizontalContentAlignment=HorizontalAlignment.Stretch};AutomationProperties.SetName(box,"復旧に使う控え");
        foreach(var c in candidates)box.Items.Add(new ListBoxItem{Content=new TextBlock{Text=Describe(c),Margin=new Thickness(6)}});
        box.SelectedIndex=0;
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        var cancel=new Button{Content="何もせず閉じる",Padding=new Thickness(14,6,14,6),IsCancel=true,Margin=new Thickness(0,0,8,0)};
        var ok=new Button{Content="この控えで起動",Padding=new Thickness(14,6,14,6),IsDefault=true};
        ok.Click+=(_,_)=>{if(box.SelectedIndex>=0)w.DialogResult=true;};
        actions.Children.Add(cancel);if(missing){var fresh=new Button{Content="新しく始める",Padding=new Thickness(14,6,14,6),Margin=new Thickness(0,0,8,0)};fresh.Click+=(_,_)=>{box.SelectedIndex=-1;w.DialogResult=true;};actions.Children.Add(fresh);}actions.Children.Add(ok);DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);root.Children.Add(box);
        w.Content=root;w.Loaded+=(_,_)=>{if(box.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem item)item.Focus();};list=box;return w;
    }
}
