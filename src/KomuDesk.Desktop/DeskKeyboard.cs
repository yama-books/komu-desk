using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
// One set of rules for every window: which window is in front, what Esc and Enter do, and where the focus stays.
internal sealed partial class DeskWindow
{
    private readonly List<Window> openDialogs=new();
    // The window the person is working in. Messages, file pickers and new windows belong to it.
    private Window Front()
    {
        bool Shown(Window w)=>w.IsVisible&&w.WindowState!=WindowState.Minimized;
        for(int i=openDialogs.Count-1;i>=0;i--)if(!ReferenceEquals(openDialogs[i],management)&&Shown(openDialogs[i]))return openDialogs[i];
        return management!=null&&Shown(management)&&!(IsActive&&Shown(this))?management:this;
    }
    private void TrackDialog(Window w)
    {
        w.SourceInitialized+=(_,_)=>openDialogs.Add(w);w.Closed+=(_,_)=>openDialogs.Remove(w);
    }
    // Open lists, calendars and cell editors use Esc first, and an IME reports its own keys, so only an unused Esc closes.
    private static void CloseOnEscape(Window w)=>w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape&&!e.Handled){e.Handled=true;w.Close();}};
    // Enter saves from any one-line field. Buttons, tables and memo boxes keep their own Enter.
    private void SubmitOnEnter(FrameworkElement scope,Action save,Control? first=null)
    {
        scope.KeyDown+=(_,e)=>
        {
            if(e.Key!=Key.Enter||e.Handled||e.IsRepeat||Keyboard.Modifiers!=ModifierKeys.None||e.OriginalSource is TextBox{AcceptsReturn:true} or DataGridCell or Expander)return;
            e.Handled=true;save();
        };
        if(first!=null)first.Loaded+=(_,_)=>{if(!demo)first.Focus();};
    }
    // Small forms: ask before closing only when a field really changed. Returns the close that follows a save.
    private static Action ProtectFields(Window w)
    {
        static IEnumerable<string> Values(object node)
        {
            string? own=node switch{TextBox x=>x.Text,DatePicker x=>x.SelectedDate?.ToString("yyyyMMdd")??"",ComboBox x=>x.SelectedIndex+":"+x.Text,CheckBox x=>x.IsChecked+"",_=>null};
            if(own!=null){yield return own;yield break;}
            if(node is DependencyObject parent)foreach(var child in LogicalTreeHelper.GetChildren(parent))foreach(var value in Values(child))yield return value;
        }
        string Now()=>string.Join('\u001f',Values(w));string? initial=null;w.Loaded+=(_,_)=>initial??=Now();
        return ProtectDraft(w,()=>initial!=null&&initial!=Now());
    }
    // Rebuilding a page replaces its buttons. Put the focus back on the control with the same name.
    private void KeepFocus(FrameworkElement scope,Action rebuild)
    {
        var window=Window.GetWindow(scope);
        if(window==null||FocusManager.GetFocusedElement(window) is not FrameworkElement old||!scope.IsAncestorOf(old)){rebuild();return;}
        var type=old.GetType();var name=AutomationProperties.GetName(old);
        FrameworkElement[] Same()
        {
            var found=new List<FrameworkElement>();void Walk(DependencyObject node){if(node is FrameworkElement x&&x.GetType()==type&&AutomationProperties.GetName(x)==name)found.Add(x);for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)Walk(VisualTreeHelper.GetChild(node,i));}
            Walk(scope);return found.ToArray();
        }
        int index=name==""?-1:Array.IndexOf(Same(),old);rebuild();
        if(index<0||PresentationSource.FromVisual(old)!=null)return;
        void Restore()
        {
            if(!window.IsActive||Keyboard.FocusedElement is FrameworkElement now&&now is not Window&&now.IsVisible)return;
            var same=Same();if(same.Length==0||!same[Math.Min(index,same.Length-1)].Focus())return;
            if(Keyboard.FocusedElement is TextBox box)box.CaretIndex=box.Text.Length;
        }
        if(window.IsActive){Dispatcher.BeginInvoke(Restore,DispatcherPriority.Loaded);return;}
        void Back(object? sender,EventArgs e){window.Activated-=Back;Dispatcher.BeginInvoke(Restore,DispatcherPriority.Input);}
        window.Activated+=Back;
    }
    // The monitor that shows the owner decides how large a new window may be.
    private static Size? roomForCheck; // the smoke checks stand in for a small or enlarged screen
    private static Size RoomFor(Window owner)
    {
        if(roomForCheck is Size check)return check;
        var work=SystemParameters.WorkArea;double x=owner.Left+owner.ActualWidth/2,y=owner.Top+owner.ActualHeight/2;
        foreach(var area in MonitorAreas())if(x>=area.Left&&x<area.Left+area.Width&&y>=area.Top&&y<area.Top+area.Height)return new(area.Width,area.Height);
        return new(work.Width,work.Height);
    }
    // The last deletion can be taken back until something else changes.
    private (string Label,SchoolData Before,SchoolData After,DateTime Until)? deleted;
    private ContentControl? undoHost;
    private bool CanUndoDelete()=>deleted is {} last&&ReferenceEquals(data,last.After)&&Clock()<last.Until;
    private bool CommitDelete(SchoolData draft,string label)
    {
        deleted=(label,data,draft,Clock().AddMinutes(5));if(!Commit(draft)){deleted=null;return false;}
        ShowUndo();return true;
    }
    private void UndoDelete()
    {
        if(!CanUndoDelete()){deleted=null;ShowUndo();Render();return;}
        if(!Commit(deleted!.Value.Before.Clone()))return;
        deleted=null;ShowUndo();refreshManagement?.Invoke();
    }
    private FrameworkElement? DeleteUndoBar(Action? then=null)=>CanUndoDelete()?UndoRow("trash",deleted!.Value.Label,()=>{UndoDelete();then?.Invoke();}):null;
    private void ShowUndo(){if(undoHost==null)return;undoHost.Content=DeleteUndoBar();undoHost.Visibility=undoHost.Content==null?Visibility.Collapsed:Visibility.Visible;}
    private static FrameworkElement UndoRow(string icon,string text,Action undo)
    {
        var row=new DockPanel{Margin=new Thickness(4,5,2,0)};var button=Tool("undo","元に戻す",undo);DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
        var mark=Glyph(icon,14);mark.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(mark,Dock.Left);row.Children.Add(mark);
        var label=Text(text,12);label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;label.MaxWidth=420;label.ToolTip=text;row.Children.Add(label);return row;
    }
    private bool DeleteTask(string id)
    {
        var item=data.Tasks.Find(x=>x.Id==id);if(item==null)return false;
        if("task:"+id==activeLocalSyncId){MessageBox.Show(Front(),"このタスクの同期中です。少し待ってから削除してください。");return false;}
        if(localGoogleSync?.Links.ContainsKey("task:"+id)==true&&!Ask("「"+item.Title+"」を削除しますか？\nGoogle側のタスク表示は削除しません。","タスクの削除"))return false;
        var draft=data.Clone();draft.Tasks.RemoveAll(x=>x.Id==id);return CommitDelete(draft,"「"+item.Title+"」を削除しました");
    }
    private bool Ask(string message,string title)=>MessageBox.Show(Front(),message,title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
}
