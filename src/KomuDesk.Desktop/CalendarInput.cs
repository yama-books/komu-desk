using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private static int? ReadMinute(string text)=>Agenda.ReadTime(text) is string time?Agenda.Minute(time):null;
    private static ComboBox TimeField(string text,Func<int?>? near=null)
    {
        var box=new ComboBox{IsEditable=true,IsTextSearchEnabled=false,StaysOpenOnEdit=true,MaxDropDownHeight=260,MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,ItemsSource=Enumerable.Range(0,96).Select(i=>FormattableString.Invariant($"{i/4:00}:{i%4*15:00}")).ToArray(),Text=text};
        box.Loaded+=(_,_)=>{box.ApplyTemplate();if(box.Template.FindName("PART_EditableTextBox",box) is TextBox edit){edit.MaxLength=8;edit.VerticalContentAlignment=VerticalAlignment.Center;}};
        box.LostKeyboardFocus+=(_,_)=>{if(!box.IsKeyboardFocusWithin&&Agenda.ReadTime(box.Text) is string normalized)box.Text=normalized;};
        // The list opens at the chosen time, or where a choice is likely, instead of midnight.
        box.DropDownOpened+=(_,_)=>box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>
        {
            if(!box.IsDropDownOpen||(box.Template.FindName("PART_Popup",box) as Popup)?.Child is not DependencyObject list)return;
            ScrollViewer? Find(DependencyObject node){if(node is ScrollViewer s)return s;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)if(Find(VisualTreeHelper.GetChild(node,i)) is {} found)return found;return null;}
            Find(list)?.ScrollToVerticalOffset(Math.Max(0,(ReadMinute(box.Text)??near?.Invoke()??480)/15));
        }));
        return box;
    }
    private static void InstallRoundedDatePicker(Application app)
    {
        if(SystemParameters.HighContrast)return;
        var style=new Style(typeof(DatePicker),(Style)app.Resources[typeof(DatePicker)]);
        style.Setters.Add(new Setter(Control.TemplateProperty,ParseControl("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DatePicker">
          <Grid x:Name="PART_Root" SnapsToDevicePixels="True">
            <Border x:Name="dateFrame" Background="White" BorderBrush="#D4D4D0" BorderThickness="1" CornerRadius="8"/>
            <Grid Margin="7,1,2,1">
              <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
              <DatePickerTextBox x:Name="PART_TextBox" FontFamily="{TemplateBinding FontFamily}" FontSize="{TemplateBinding FontSize}" Foreground="{TemplateBinding Foreground}" Background="Transparent" BorderThickness="0" Padding="0" VerticalAlignment="Stretch" VerticalContentAlignment="Center" HorizontalContentAlignment="Left">
                <DatePickerTextBox.Template>
                  <ControlTemplate TargetType="DatePickerTextBox">
                    <Grid Background="Transparent" VerticalAlignment="Stretch">
                      <ScrollViewer x:Name="PART_ContentHost" Margin="0" VerticalAlignment="Center" HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="Hidden" Focusable="False"/>
                      <ContentControl x:Name="PART_Watermark" Foreground="#777773" VerticalAlignment="Center" HorizontalAlignment="Left" IsHitTestVisible="False" Focusable="False" Opacity="0"/>
                      <VisualStateManager.VisualStateGroups>
                        <VisualStateGroup x:Name="WatermarkStates"><VisualState x:Name="Unwatermarked"/><VisualState x:Name="Watermarked"><Storyboard><DoubleAnimation Storyboard.TargetName="PART_Watermark" Storyboard.TargetProperty="Opacity" To="1" Duration="0"/></Storyboard></VisualState></VisualStateGroup>
                      </VisualStateManager.VisualStateGroups>
                    </Grid>
                  </ControlTemplate>
                </DatePickerTextBox.Template>
              </DatePickerTextBox>
              <Button x:Name="PART_Button" Grid.Column="1" Width="32" Height="32" VerticalAlignment="Center" Focusable="False" Background="White" BorderThickness="0" Padding="3">
                <Viewbox Width="21" Height="21"><Canvas Width="24" Height="24"><Path Data="CALENDAR" Stroke="#202020" StrokeThickness="1.8" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/></Canvas></Viewbox>
              </Button>
            </Grid>
            <Popup x:Name="PART_Popup" Placement="Bottom" PlacementTarget="{Binding RelativeSource={RelativeSource TemplatedParent}}" StaysOpen="False" AllowsTransparency="True" Focusable="False"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocusWithin" Value="True"><Setter TargetName="dateFrame" Property="BorderBrush" Value="#555550"/><Setter TargetName="dateFrame" Property="BorderThickness" Value="1.5"/></Trigger>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="dateFrame" Property="BorderBrush" Value="#979791"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="PART_Root" Property="Opacity" Value="0.48"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """.Replace("CALENDAR",GlyphPaths["calendar"]))));
        app.Resources[typeof(DatePicker)]=style;
    }
    private static void MenuAction(ContextMenu menu,string label,Action action)
    {var item=new MenuItem{Header=label};item.Click+=(_,_)=>action();menu.Items.Add(item);}
    private static Button MenuButton(string icon,string label,params (string Label,Action Open)[] entries)
    {
        Button? button=null;
        var menu=new ContextMenu{Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
        foreach(var entry in entries)MenuAction(menu,entry.Label,entry.Open);
        button=Tool(icon,label,()=>{menu.PlacementTarget=button;menu.IsOpen=true;});
        button.ContextMenu=menu;return button;
    }
    private ContextMenu CalendarDayMenu(DateTime date,Action<Action> modal)
    {
        var menu=new ContextMenu();
        MenuAction(menu,"この日の予定とタスクを開く",()=>OpenDayDetail(date));
        MenuAction(menu,"この日に予定を追加",()=>StartCalendarDraft(false,date));
        MenuAction(menu,"この日にタスクを追加",()=>StartCalendarDraft(true,date));
        MenuAction(menu,"この日の時間割を変更",()=>modal(()=>EditDay(date)));MenuAction(menu,"授業なし日をまとめて設定",()=>modal(BulkClosedDays));return menu;
    }
    private ContextMenu AgendaContextMenu(AgendaRow row,Action<Action> modal)
    {
        var menu=new ContextMenu();
        if(row.Source=="local"||row.Source=="task")
        {
            bool task=row.Source=="task";MenuAction(menu,task?"タスクを変更":"予定を変更",()=>modal(()=>OpenAgendaRow(row)));
            if(!task&&data.Events.Any(e=>e.Id==row.Key&&e.ActualStartAtUtc==null))MenuAction(menu,"実際の開始を記録",()=>modal(()=>RecordEventStart(row.Key)));
            if(!task&&data.Events.Any(e=>e.Id==row.Key&&e.ActualStartAtUtc!=null&&e.ActualCompletedAtUtc==null))MenuAction(menu,"実際の完了を記録",()=>modal(()=>RecordEventCompletion(row.Key)));
            if(!task&&LocalGoogleReady)
                MenuAction(menu,LocalRowSyncState(row.Key) is "pending" or "conflict"?"Google同期を確認・再試行":"Google同期設定",()=>modal(()=>OpenAgendaRow(row)));
            if(task){MenuAction(menu,"時間を計測",()=>OpenFocusForTask(row.Key,false));MenuAction(menu,"逆算を開始",()=>OpenFocusForTask(row.Key,true));}
            if(task)MenuAction(menu,row.State=="done"?"未完了に戻す":"完了にする",()=>modal(()=>{var d=data.Clone();var item=d.Tasks.FirstOrDefault(t=>t.Id==row.Key);if(item==null)return;item.Done=!item.Done;Commit(d,syncTasks:true);}));
            menu.Items.Add(new Separator());
            MenuAction(menu,task?"タスクを削除":"予定を削除",()=>modal(()=>{
                if(task)DeleteTask(row.Key);else DeleteEvent(row.Key);
            }));
        }
        else if(row.Source=="google")
        {
            MenuAction(menu,"Googleカレンダーで編集",()=>OpenGoogleDay(row.Day));MenuAction(menu,"予定詳細（読み取り専用）",()=>modal(()=>OpenAgendaRow(row)));
        }
        else if(row.Lesson is Lesson lesson)
        {
            MenuAction(menu,"授業を開く",()=>modal(()=>LessonDetail(lesson)));
            MenuAction(menu,SlotEditorTitle,()=>modal(()=>EditLedgerSlot(row.Day,lesson.Period)));
            if(lesson.State is "confirmed" or "estimated" or "remaining")MenuAction(menu,"この授業の出欠簿を開く",()=>modal(()=>OpenAttendance(lesson)));
        }
        if(row.StartMinute.HasValue&&row.Source!="task")MenuAction(menu,"この時刻までのタイマー",()=>OpenFocusForRow(row));
        menu.Items.Add(new Separator());MenuAction(menu,"この日に予定を追加",()=>{OpenManagement("calendar",row.Day);StartCalendarDraft(false,row.Day);});MenuAction(menu,"この日の時間割を変更",()=>modal(()=>EditDay(row.Day)));return menu;
    }
}
