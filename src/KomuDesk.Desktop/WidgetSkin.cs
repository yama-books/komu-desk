using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using KomuDesk.Core;

namespace KomuDesk.Desktop;

internal sealed partial class DeskWindow
{
    private readonly TextBlock dateLabel = new();
    private readonly TextBlock nextCaption = new();
    private readonly WrapPanel nextLabels = new();
    private readonly TextBlock footerStatus = new();
    private Button? googleBadge;
    private DateTime? widgetEmptyExpandedDay;
    private readonly TextBlock nextTime = new();
    private DatePicker? widgetDatePicker;
    private bool widgetShowDone;
    private readonly ContentControl miniLessonHost=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch};
    private Border? nextLessonCard;
    private Button? nextFocusButton;
    private string widgetLessonSignature="";
    private string WidgetLessonSignature(DateTime now)=>string.Join("|",LessonEngine.Day(data,day,now).Lessons.Select(l=>l.Period+":"+l.State));
    private DateTime renderedMinute = DateTime.MinValue;
    private static readonly Brush Soft = BrushOf("#EFEFEC"), White = BrushOf("#FFFFFF");
    private static ControlTemplate FlatTemplate()
    {
        // State-driven, short motion on the painted face, never the hit area.
        var transition=SystemParameters.ClientAreaAnimation?"0:0:0.12":"0:0:0";
        var press=SystemParameters.ClientAreaAnimation?"0:0:0.07":"0:0:0";
        var scale=SystemParameters.ClientAreaAnimation?"0.98":"1";
        var shift=SystemParameters.ClientAreaAnimation?"1":"0";
        return (ControlTemplate)System.Windows.Markup.XamlReader.Parse($$"""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid Background="Transparent" SnapsToDevicePixels="True">
            <VisualStateManager.VisualStateGroups>
              <VisualStateGroup x:Name="CommonStates">
                <VisualStateGroup.Transitions>
                  <VisualTransition GeneratedDuration="{{transition}}" />
                  <VisualTransition To="Pressed" GeneratedDuration="{{press}}" />
                </VisualStateGroup.Transitions>
                <VisualState x:Name="Normal"/>
                <VisualState x:Name="MouseOver">
                  <Storyboard><DoubleAnimation Storyboard.TargetName="wash" Storyboard.TargetProperty="Opacity" To="0.06" Duration="0"/></Storyboard>
                </VisualState>
                <VisualState x:Name="Pressed">
                  <Storyboard>
                    <DoubleAnimation Storyboard.TargetName="wash" Storyboard.TargetProperty="Opacity" To="0.13" Duration="0"/>
                    <DoubleAnimation Storyboard.TargetName="face" Storyboard.TargetProperty="(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleX)" To="{{scale}}" Duration="0"/>
                    <DoubleAnimation Storyboard.TargetName="face" Storyboard.TargetProperty="(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleY)" To="{{scale}}" Duration="0"/>
                    <DoubleAnimation Storyboard.TargetName="face" Storyboard.TargetProperty="(UIElement.RenderTransform).(TransformGroup.Children)[1].(TranslateTransform.Y)" To="{{shift}}" Duration="0"/>
                  </Storyboard>
                </VisualState>
                <VisualState x:Name="Disabled">
                  <Storyboard><DoubleAnimation Storyboard.TargetName="face" Storyboard.TargetProperty="Opacity" To="0.48" Duration="0"/></Storyboard>
                </VisualState>
              </VisualStateGroup>
            </VisualStateManager.VisualStateGroups>
            <Grid x:Name="face" RenderTransformOrigin="0.5,0.5">
              <Grid.RenderTransform><TransformGroup><ScaleTransform/><TranslateTransform/></TransformGroup></Grid.RenderTransform>
              <Border x:Name="outline" CornerRadius="8" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"/>
              <Border x:Name="wash" Background="#202020" CornerRadius="8" Opacity="0" IsHitTestVisible="False"/>
              <ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}" RecognizesAccessKey="True"/>
            </Grid>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="outline" Property="BorderBrush" Value="#555555"/><Setter TargetName="outline" Property="BorderThickness" Value="2"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    }
    private static readonly ControlTemplate Flat = FlatTemplate();
    private static Button WidgetButton(object label, string tip, Action action, bool compact=true)
    {
        var b=new Button {Content=label,ToolTip=tip,Template=Flat,Foreground=Ink,Background=compact?White:Brushes.Transparent,
            BorderBrush=compact?Line:Brushes.Transparent,BorderThickness=new Thickness(1),Padding=new Thickness(compact?5:8,4,compact?5:8,4),
            MinHeight=28,Margin=new Thickness(1,0,1,0),FontSize=12,HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            Cursor=System.Windows.Input.Cursors.Hand};
        System.Windows.Automation.AutomationProperties.SetName(b,tip);
        b.Click+=(_,_)=>action();return b;
    }
    private static Border Hairline()=>new(){Height=1,Background=Line,Margin=new Thickness(0,11,0,11)};
    private static TextBlock Small(string s)=>Text(s,11,false,Muted);
    private static DockPanel Heading(string title, params Button[] buttons)
    {
        var row=new DockPanel{Margin=new Thickness(0,0,0,5)};
        var tools=Horizontal();DockPanel.SetDock(tools,Dock.Right);foreach(var b in buttons)tools.Children.Add(b);row.Children.Add(tools);
        var label=Text(title,14,true);row.Children.Add(label);return row;
    }
    private static FrameworkElement Cat()=>AssetIcon("cat",60);
    private void AddGroupLabels(Panel panel,string groupId)
    {
        var group=data.Groups.Find(x=>x.Id==groupId);
        var cls=data.Classes.Find(x=>x.Id==group?.ClassId);
        var grade=data.Grades.Find(x=>x.Id==cls?.GradeId);
        if(grade!=null)panel.Children.Add(Badge(grade.Name,grade.Color));
        if(cls!=null)panel.Children.Add(Badge(cls.Name,cls.Color));
        var name=data.Subjects.Find(x=>x.Id==group?.SubjectId)?.Name??"未登録";
        if(!string.IsNullOrWhiteSpace(group?.Name))name+=" "+group.Name;
        panel.Children.Add(Text(name,13,true));
    }
    private void BuildWidget()
    {
        ApplyDeskChrome(this,false);
        var root=new DockPanel{Margin=new Thickness(10,8,10,10)};
        var header=new StackPanel();
        var brand=new DockPanel{Margin=new Thickness(0,0,0,6)};
        var buttons=Horizontal();DockPanel.SetDock(buttons,Dock.Right);
        Add(buttons,Tool("clock","タイマー",OpenFocus,false),Tool("search","横断検索を開く",()=>ToggleWidgetSearch(),false),Tool("settings","管理",Menu,false),Tool("pin","最前面切替",ToggleTop,false),Tool("compact","ミニ表示切替",ToggleMini,false));
        brand.Children.Add(buttons);
        brand.Children.Add(Text("今日",12,true,Muted));header.Children.Add(brand);
        var timeRow=new DockPanel();
        var cat=AssetIcon("cat",48);DockPanel.SetDock(cat,Dock.Right);timeRow.Children.Add(cat);
        var timeStack=new StackPanel();
        dateLabel.FontSize=13;dateLabel.Foreground=Muted;
        clock.FontSize=39;clock.FontWeight=FontWeights.Light;clock.Foreground=Ink;clock.FontFamily=new FontFamily("Segoe UI");
        Add(timeStack,dateLabel,clock);timeRow.Children.Add(timeStack);header.Children.Add(timeRow);
        var nextStack=new StackPanel();
        nextCaption.FontSize=11;nextCaption.Foreground=Muted;nextCaption.Margin=new Thickness(0,0,0,5);
        var nextRow=new DockPanel();
        nextTime.FontSize=25;nextTime.FontWeight=FontWeights.SemiBold;nextTime.Foreground=Ink;nextTime.Margin=new Thickness(0,0,12,0);nextTime.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(nextTime,Dock.Left);
        nextFocusButton=Tool("clock","次の授業まで",OpenFocusForNextLesson,false);DockPanel.SetDock(nextFocusButton,Dock.Right);nextRow.Children.Add(nextFocusButton);nextRow.Children.Add(nextTime);nextLabels.VerticalAlignment=VerticalAlignment.Center;nextRow.Children.Add(nextLabels);
        next.FontSize=11;next.Foreground=Muted;next.TextWrapping=TextWrapping.Wrap;next.Margin=new Thickness(0,3,0,0);
        Add(nextStack,nextCaption,nextRow,next);
        nextLessonCard=new Border{BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Background=White,Padding=new Thickness(11,8,11,8),Margin=new Thickness(0,8,0,4),Child=nextStack};header.Children.Add(miniLessonHost);
        widgetSearch=BuildGlobalSearch(true);widgetSearch.Visibility=Visibility.Collapsed;header.Children.Add(widgetSearch);
        root.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.F&&(System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Control)!=0){ToggleWidgetSearch(true);e.Handled=true;}};
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=new DockPanel{Margin=new Thickness(0,8,0,0)};
        var links=Horizontal();DockPanel.SetDock(links,Dock.Right);Add(links,WidgetButton(GlyphText("lesson-count","集計",14),"授業数集計",()=>OpenManagement("counts")),WidgetButton(GlyphText("printer","帳票",14),"授業日一覧・帳票",()=>OpenManagement("reports")));footer.Children.Add(links);
        updateBadge=WidgetButton(GlyphText("update","更新あり",14),"アプリのアップデート",Updates);updateBadge.Visibility=Visibility.Collapsed;footer.Children.Add(updateBadge);
        DockPanel.SetDock(updateBadge,Dock.Left);
        googleBadge=WidgetButton("", "Googleカレンダーの連携状態",GoogleSettings);googleBadge.MinHeight=24;googleBadge.Padding=new Thickness(5,2,5,2);googleBadge.Visibility=Visibility.Collapsed;DockPanel.SetDock(googleBadge,Dock.Left);footer.Children.Add(googleBadge);
        footerStatus.FontSize=10;footerStatus.Foreground=Muted;footerStatus.VerticalAlignment=VerticalAlignment.Center;footerStatus.TextWrapping=TextWrapping.Wrap;footer.Children.Add(footerStatus);
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        root.Children.Add(WidgetScroll(body));
        Content=root;
    }
    private void UpdateWidgetClock(DateTime now)
    {
        dateLabel.Text=now.ToString("yyyy.MM.dd  ddd",System.Globalization.CultureInfo.GetCultureInfo("ja-JP"));
        clock.Text=now.ToString("HH:mm");
        var list=LessonEngine.Day(data,now.Date,now).Lessons;
        var active=list.FirstOrDefault(l=>l.State=="remaining"&&now>=now.Date.Add(SchoolData.ParseTime(l.Start))&&now<now.Date.Add(SchoolData.ParseTime(l.End)));
        var upcoming=list.FirstOrDefault(l=>l.State=="remaining"&&now<now.Date.Add(SchoolData.ParseTime(l.Start)));
        var lesson=active??upcoming;
        if(nextFocusButton!=null)nextFocusButton.Visibility=upcoming==null?Visibility.Collapsed:Visibility.Visible;
        nextLabels.Children.Clear();
        if(lesson==null){nextCaption.Text="次の授業";nextTime.Text="—";next.Text="本日の次の授業はありません";return;}
        nextCaption.Text=active!=null?"授業中": "次の授業まで";
        var target=now.Date.Add(SchoolData.ParseTime(active!=null?lesson.End:lesson.Start));
        var minutes=Math.Max(0,(int)Math.Ceiling((target-now).TotalMinutes));
        nextTime.Text=minutes>=60?$"{minutes/60}:{minutes%60:00}":$"{minutes}分";
        AddGroupLabels(nextLabels,lesson.GroupId);
        next.Text=$"{lesson.Period}限   {lesson.Start}–{lesson.End}"+(active!=null?"  終了まで":"  開始");
    }
    private void RenderWidget()
    {
        widgetLessonSignature=WidgetLessonSignature(DateTime.Now);widgetDatePicker=null;
        miniLessonHost.Content=null;body.Children.Clear();body.Visibility=data.Display.Mini?Visibility.Collapsed:Visibility.Visible;
        footerStatus.Text=demo?"デモ · 保存なし":"";
        UpdateGoogleBadge();
        RefreshUpdateNotice();
        UpdateWidgetClock(DateTime.Now);
        if(data.Display.Mini){if(widgetSearch!=null)widgetSearch.Visibility=Visibility.Collapsed;miniLessonHost.Content=nextLessonCard;return;}
        var dateRow=new DockPanel{Margin=new Thickness(0,5,0,8)};
        var nav=Horizontal();DockPanel.SetDock(nav,Dock.Right);
        Add(nav,WidgetButton(Glyph("chevron-left",15),"前日",()=>{day=day.AddDays(-1);Render();}),WidgetButton(Glyph("chevron-right",15),"翌日",()=>{day=day.AddDays(1);Render();}),WidgetButton(GlyphText("calendar-today","今日",14),"今日に戻る",()=>{day=DateTime.Today;Render();}));
        dateRow.Children.Add(nav);
        var picker=new DatePicker{SelectedDate=day,Width=126,FontSize=12,BorderThickness=new Thickness(0),Background=Paper,VerticalAlignment=VerticalAlignment.Center};
        widgetDatePicker=picker;
        picker.SelectedDateChanged+=(_,_)=>{if(picker.SelectedDate.HasValue){day=picker.SelectedDate.Value.Date;Render();}};
        dateRow.Children.Add(picker);body.Children.Add(dateRow);
        body.Children.Add(WidgetWeekStrip());
        body.Children.Add(Heading("予定 · "+day.ToString("M/d"),WidgetButton(GlyphText("calendar","一覧",14),"カレンダーを開く",OpenAgenda),WidgetButton(Glyph("add",16),"予定追加",()=>EditAgendaEvent(day)),WidgetButton(Glyph("sync",16),"Googleカレンダー設定",GoogleSettings)));
        var events=Rows(day,false).Where(r=>r.Source is "local" or "google").ToArray();
        foreach(var e in events)body.Children.Add(AgendaLine(e,action=>{action();if(!closing&&PendingUpdate==null)refreshManagement?.Invoke();}));
        if(events.Length==0)body.Children.Add(Small("予定なし"));
        if(googleState!=null&&(googleStatus.Contains("失敗")||googleStatus.Contains("再認証")))body.Children.Add(Small(googleStatus));
        body.Children.Add(Hairline());
        var doneCount=data.Tasks.Count(t=>t.Done);
        var taskTools=new List<Button>();if(doneCount>0)taskTools.Add(WidgetButton(GlyphText("check",widgetShowDone?"完了を隠す":"完了 "+doneCount,13),"完了済みタスクの表示切替",()=>{widgetShowDone=!widgetShowDone;Render();}));taskTools.Add(WidgetButton(Glyph("add",16),"タスク追加",()=>EditAgendaTask(null,day)));
        body.Children.Add(Heading("タスク",taskTools.ToArray()));
        foreach(var task in data.Tasks.Where(t=>widgetShowDone||!t.Done).OrderBy(t=>t.Done).ThenBy(t=>t.Due==""?"9999":t.Due).ToList())
        {
            var tone=task.Done?QuietTone:task.Due!=""&&string.CompareOrdinal(task.Due,SchoolData.Iso(DateTime.Today))<0?LateTone:TaskTone;
            var text=Text(task.Title,13,false,task.Done?Muted:Ink);
            if(task.Done)text.TextDecorations=TextDecorations.Strikethrough;
            var cb=new CheckBox{IsChecked=task.Done,Margin=new Thickness(4,3,4,3),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="完了を切替"};System.Windows.Automation.AutomationProperties.SetName(cb,task.Title+" 完了切替");
            var row=new DockPanel();DockPanel.SetDock(cb,Dock.Left);row.Children.Add(cb);var details=new StackPanel();Add(details,text,Text(task.Due==""?"期限なし":(tone==LateTone?"期限超過 · ":"期限 · ")+task.Due,10,false,tone.Accent));var edit=WidgetButton(details,task.Title+" 編集",()=>EditAgendaTask(task.Id),false);edit.HorizontalContentAlignment=HorizontalAlignment.Left;edit.ContextMenu=AgendaContextMenu(new AgendaRow(day,"task",task.Id,task.Title,"期限",4,task.Done?"done":"open"),action=>action());row.Children.Add(edit);var card=TaskVisualCard(row,tone);body.Children.Add(card);
            cb.Click+=(_,_)=>ChangeTaskDone(task.Id,cb,card,true,()=>{Render();if(managementPage=="tasks")refreshManagement?.Invoke();});
        }
        if(!data.Tasks.Any(t=>widgetShowDone||!t.Done))body.Children.Add(Small(doneCount>0?"すべて完了":"タスクなし"));
        body.Children.Add(Hairline());
        var now=DateTime.Now;var result=LessonEngine.Day(data,day,now);
        if(nextLessonCard!=null&&LessonEngine.Day(data,now.Date,now).Lessons.Any(l=>l.State=="remaining"))body.Children.Add(nextLessonCard);
        var visible=result.VisibleLessons;bool empty=visible.Count==0;bool expanded=!empty||widgetEmptyExpandedDay==day.Date;
        var toggle=WidgetButton(GlyphText(expanded?"chevron-down":"chevron-right",empty?(expanded?"閉じる":result.Configured?"授業なし":"未設定"):"",13),expanded?"時間割を折りたたむ":"空の時間割を展開",()=>{widgetEmptyExpandedDay=expanded?null:day.Date;Render();});
        var editWeek=WidgetButton(GlyphText("edit","編集",14),"週間時間割を編集",PaintWeekly);var editDay=WidgetButton(GlyphText("edit","変更",14),"日別変更",()=>EditDay(day));
        body.Children.Add(empty?Heading("時間割",toggle,editDay):Heading("時間割",editWeek,editDay));
        var schedule=DayScheduleLabel(day);if(schedule!="")body.Children.Add(Text(schedule,12,true,Muted));
        if(!expanded)return;
        if(!result.Configured)body.Children.Add(Small("この日の時間割は未設定です。"));
        var highlight=day.Date==now.Date?result.Lessons.FirstOrDefault(l=>l.State=="remaining"):null;
        foreach(var n in data.Bells.Select(x=>x.Number).Concat(visible.Select(x=>x.Period)).Distinct().Order())
        {
            var l=visible.FirstOrDefault(x=>x.Period==n);var change=data.Days.Find(x=>x.Date==SchoolData.Iso(day));var b=SchoolSetup.BellsFor(data,change,day).FirstOrDefault(x=>x.Number==n);
            if(l==null&&!data.Display.ShowFree)continue;
            var row=new DockPanel{LastChildFill=true,MinHeight=30};
            var prefix=Small($"{n}限  {l?.Start??b?.Start??""}");prefix.Width=76;DockPanel.SetDock(prefix,Dock.Left);row.Children.Add(prefix);
            if(l==null)row.Children.Add(Small("空き時間"));
            else
            {
                string state=l.State switch{"confirmed"=>"✓ 確定","estimated"=>"推定","cancelled"=>"休講","unresolved"=>"要確認",_=>ReferenceEquals(l,highlight)?"次":"予定"};
                var status=Small(state);DockPanel.SetDock(status,Dock.Right);row.Children.Add(status);
                var labels=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};AddGroupLabels(labels,l.GroupId);
                if(l.Kind=="exam")labels.Children.Add(Small("考査"));
                var attendance=AttendanceStatus(l);if(attendance!="")labels.Children.Add(Small(attendance));
                var button=WidgetButton(labels,"授業詳細",()=>LessonDetail(l),false);button.Padding=new Thickness(0,2,0,2);button.HorizontalContentAlignment=HorizontalAlignment.Left;
                if(l.State is "confirmed" or "estimated" or "remaining")
                {button.ContextMenu=AttendanceMenu(l,action=>action());var shortcut=WidgetButton(Glyph("spreadsheet",14),"この授業の出欠簿",()=>OpenAttendance(l),false);DockPanel.SetDock(shortcut,Dock.Right);row.Children.Add(shortcut);}
                row.Children.Add(button);
            }
            body.Children.Add(new Border{Background=ReferenceEquals(l,highlight)&&l!=null?Soft:Brushes.Transparent,CornerRadius=new CornerRadius(5),Padding=new Thickness(5,1,5,1),Child=row});
        }
        body.Children.Add(Hairline());
    }
}
