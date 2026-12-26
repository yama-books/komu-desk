using System.Threading;
using System.Windows;
using System.Windows.Interop;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
// Starting twice, an unexpected fault, and Windows shutting down.
internal static class SecondStart
{
    private static string Name(string mutex)=>mutex+".Show";
    internal static EventWaitHandle Listen(string mutex)=>new(false,EventResetMode.AutoReset,Name(mutex));
    // False when the running copy does not listen, for example an earlier release.
    internal static bool Signal(string mutex)
    {
        try{using var handle=EventWaitHandle.OpenExisting(Name(mutex));return handle.Set();}
        catch(Exception e) when(e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or System.IO.IOException){return false;}
    }
}
// A fault in one operation does not end the app. Nothing is written or sent; only the kind of fault is shown.
internal sealed class FaultGuard(Action<string> show,Action stop,Func<DateTime> clock)
{
    private readonly Queue<DateTime> recent=new();private bool showing;
    internal void Handle(Exception fault)
    {
        if(showing)return;
        var now=clock();recent.Enqueue(now);while(now-recent.Peek()>TimeSpan.FromMinutes(1))recent.Dequeue();
        showing=true;
        try
        {
            if(recent.Count>3){show("同じ問題が続くため、KOMU DESKを終了します。保存済みのデータは残っています。もう一度起動してください。");stop();return;}
            show("操作の途中で問題が起きました。保存済みのデータは残っています。画面の表示がおかしいときは、KOMU DESKを起動し直してください。\n種類："+fault.GetType().Name);
        }
        finally{showing=false;}
    }
}
internal sealed partial class DeskWindow
{
    // Every open window that may hold typed but unsaved input.
    private static readonly List<Func<bool>> drafts=new();
    private static void TrackDraft(Window w,Func<bool> dirty){w.SourceInitialized+=(_,_)=>drafts.Add(dirty);w.Closed+=(_,_)=>drafts.Remove(dirty);}
    private bool InDialogNow()=>!IsEnabled||ComponentDispatcher.IsThreadModal;
    // The desk comes back to the front; an open dialog stays above it.
    internal void BringFront()
    {
        if(closing)return;
        BringDesk();var top=InDialogNow()?Front():this;
        if(top.WindowState==WindowState.Minimized)top.WindowState=WindowState.Normal;
        if(!top.Topmost){top.Topmost=true;top.Topmost=false;}
        top.Activate();
    }
    // Windows is told to wait only while something typed or being sent would be lost.
    internal bool EndSession()
    {
        if(localGoogleBusy||calendarDraftDirty?.Invoke()==true||drafts.ToArray().Any(dirty=>dirty()))return false;
        if(updateOperation!=null)CancelInlineUpdate();
        if(demo||closing)return true;
        try{var d=data.Clone();CapturePlacement(d.Display);store.Save(d);closing=true;}catch{/* every change was saved when it was made */}
        ShutdownFocus();return true;
    }
}
