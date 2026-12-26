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
    private readonly TextBlock footerStatus = new();
    private Button? googleBadge;
    private DateTime? widgetEmptyExpandedDay;
    private bool widgetShowDone,widgetShowLater;
    private readonly ContentControl momentHost=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,Focusable=false,Margin=new Thickness(0,6,0,4)};
    private string widgetLessonSignature="";
    private string WidgetLessonSignature(DateTime now)=>string.Join("|",LessonEngine.Day(data,day,now).Lessons.Select(l=>l.Period+":"+l.State+":"+(l.Start!=""&&LessonRecords.CanRecord(l,now))));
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
        var root=new DockPanel{Margin=new Thickness(10,6,10,8)};
        var header=new StackPanel();
        var brand=new DockPanel();
        var buttons=Horizontal();DockPanel.SetDock(buttons,Dock.Right);
        Add(buttons,Tool("clock","タイマー",OpenFocus,false),Tool("search","横断検索を開く",()=>ToggleWidgetSearch(),false),Tool("pin","最前面切替",ToggleTop,false),Tool("compact","ミニ表示切替",ToggleMini,false),Tool("settings","管理",Menu,false));
        brand.Children.Add(buttons);
        dateLabel.FontSize=13;dateLabel.FontWeight=FontWeights.SemiBold;dateLabel.Foreground=Ink;dateLabel.VerticalAlignment=VerticalAlignment.Center;dateLabel.TextTrimming=TextTrimming.CharacterEllipsis;
        brand.Children.Add(dateLabel);header.Children.Add(brand);
        var timeRow=new DockPanel();
        widgetCat=AssetIcon("cat",48);widgetCat.Tag=0;widgetCat.Margin=new Thickness(0,0,6,0);widgetCat.VerticalAlignment=VerticalAlignment.Bottom;DockPanel.SetDock(widgetCat,Dock.Right);timeRow.Children.Add(widgetCat);
        clock.FontSize=36;clock.FontWeight=FontWeights.Light;clock.Foreground=Ink;clock.FontFamily=new FontFamily("Segoe UI");
        timeRow.Children.Add(clock);header.Children.Add(timeRow);header.Children.Add(momentHost);
        widgetSearch=BuildGlobalSearch(true);widgetSearch.Visibility=Visibility.Collapsed;header.Children.Add(widgetSearch);
        root.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.F&&(System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Control)!=0){ToggleWidgetSearch(true);e.Handled=true;}};
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=new DockPanel{Margin=new Thickness(0,6,0,0)};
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
        dateLabel.Text=DayText(now);dateLabel.ToolTip=now.ToString("yyyy年M月d日");
        clock.Text=now.ToString("HH:mm");
        bool focused=momentHost.IsKeyboardFocusWithin;
        var moment=DayFocus.At(data,now);momentHost.Content=MomentView(now,moment);UpdateCat(moment.Phase);
        if(focused)momentHost.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
    }
    private void RenderWidget()
    {
        var now=Clock();var today=now.Date;
        widgetLessonSignature=WidgetLessonSignature(now);
        body.Children.Clear();body.Visibility=data.Display.Mini?Visibility.Collapsed:Visibility.Visible;
        if(SizeToContent==SizeToContent.Height!=data.Display.Mini)FitMini(data.Display.Mini);
        momentHost.Margin=new Thickness(0,6,data.Display.Mini?0:12,4); // same right edge as the scrolled cards below
        footerStatus.Text=demo?"デモ · 保存なし":"";
        UpdateGoogleBadge();
        RefreshUpdateNotice();
        UpdateWidgetClock(now);
        if(data.Display.Mini){if(widgetSearch!=null)widgetSearch.Visibility=Visibility.Collapsed;return;}
        body.Children.Add(WidgetWeekStrip());
        var eventTools=new List<Button>();if(day.Date!=today)eventTools.Add(WidgetButton(GlyphText("calendar-today","今日",14),"今日に戻る",()=>{day=DateTime.Today;Render();}));
        eventTools.Add(WidgetButton(Glyph("calendar",16),"カレンダーを開く",OpenAgenda));eventTools.Add(WidgetButton(Glyph("add",16),"予定追加",()=>EditAgendaEvent(day)));
        body.Children.Add(Heading("予定"+(day.Date==today?"":" · "+DayText(day)),eventTools.ToArray()));
        var events=Rows(day,false).Where(r=>r.Source is "local" or "google").ToArray();
        foreach(var e in events)body.Children.Add(AgendaLine(e,action=>{action();if(!closing&&PendingUpdate==null)refreshManagement?.Invoke();}));
        if(events.Length==0)body.Children.Add(Small("予定なし"));
        if(googleState!=null&&(googleStatus.Contains("失敗")||googleStatus.Contains("再認証")))body.Children.Add(Small(googleStatus));
        body.Children.Add(Hairline());
        var focus=DayFocus.Tasks(data.Tasks,today);var finished=data.Tasks.Where(t=>t.Done).OrderByDescending(t=>t.Due,StringComparer.Ordinal).ToArray();
        body.Children.Add(Heading("タスク",WidgetButton(Glyph("add",16),"タスク追加",()=>EditAgendaTask(null,day))));
        foreach(var task in focus.Urgent)body.Children.Add(WidgetTask(task,today));
        if(widgetShowLater)foreach(var task in focus.Later)body.Children.Add(WidgetTask(task,today));
        if(focus.Urgent.Count==0)body.Children.Add(Small(finished.Length>0?"すべて完了":"タスクなし"));
        if(widgetShowDone)foreach(var task in finished)body.Children.Add(WidgetTask(task,today));
        var folds=new WrapPanel();
        void Fold(string label,int count,bool open,string tip,Action toggle)
        {
            if(count==0)return;var b=WidgetButton(GlyphText(open?"chevron-down":"chevron-right",label+" "+count,12),tip,()=>{toggle();Render();},false);b.Padding=new Thickness(4,1,6,1);folds.Children.Add(b);
        }
        Fold("ほか",focus.Later.Count,widgetShowLater,"急がないタスクの表示切替",()=>widgetShowLater=!widgetShowLater);
        Fold("完了",finished.Length,widgetShowDone,"完了済みタスクの表示切替",()=>widgetShowDone=!widgetShowDone);
        if(folds.Children.Count>0)body.Children.Add(folds);
        body.Children.Add(Hairline());
        var result=LessonEngine.Day(data,day,now);
        var visible=result.VisibleLessons;bool empty=visible.Count==0;bool expanded=!empty||widgetEmptyExpandedDay==day.Date;
        var toggle=WidgetButton(GlyphText(expanded?"chevron-down":"chevron-right",empty?(expanded?"閉じる":result.Configured?"授業なし":"未設定"):"",13),expanded?"時間割を折りたたむ":"空の時間割を展開",()=>{widgetEmptyExpandedDay=expanded?null:day.Date;Render();});
        var scheduleMenu=MenuButton("edit","変更",("この日の時間割を変更",()=>EditDay(day)),("週間時間割を編集",PaintWeekly));
        body.Children.Add(empty?Heading("時間割",toggle,scheduleMenu):Heading("時間割",scheduleMenu));
        var schedule=DayScheduleLabel(day);if(schedule!="")body.Children.Add(Text(schedule,12,true,Muted));
        if(!expanded)return;
        var moment=day.Date==today?DayFocus.At(data,now):null;var highlight=moment?.Current??moment?.Next;
        foreach(var n in data.Bells.Select(x=>x.Number).Concat(visible.Select(x=>x.Period)).Distinct().Order())
        {
            var l=visible.FirstOrDefault(x=>x.Period==n);var change=data.Days.Find(x=>x.Date==SchoolData.Iso(day));var b=SchoolSetup.BellsFor(data,change,day).FirstOrDefault(x=>x.Number==n);
            if(l==null&&!data.Display.ShowFree)continue;
            bool current=l!=null&&highlight!=null&&highlight.Period==l.Period;
            var row=new DockPanel{LastChildFill=true,MinHeight=l==null?24:34};
            var prefix=Horizontal();prefix.Width=70;var number=Text(n.ToString(),14,l!=null,l==null?Muted:Ink);number.Width=22;number.TextAlignment=TextAlignment.Center;Add(prefix,number,Text(l?.Start??b?.Start??"",11,false,Muted));DockPanel.SetDock(prefix,Dock.Left);row.Children.Add(prefix);
            if(l==null)row.Children.Add(Text("–",12,false,Muted));
            else
            {
                bool usable=l.State is "confirmed" or "estimated" or "remaining";
                if(l.State=="confirmed"||usable&&LessonRecords.CanRecord(l,now)){var check=LessonCheck(l);DockPanel.SetDock(check,Dock.Right);row.Children.Add(check);}
                string state=l.State switch{"cancelled"=>"休講","unresolved"=>"要確認",_=>current?(moment!.Current!=null?"授業中":"次"):""};
                if(state!=""){var status=Text(state,11,true,l.State=="unresolved"?LateTone.Accent:Muted);status.Margin=new Thickness(4,0,6,0);DockPanel.SetDock(status,Dock.Right);row.Children.Add(status);}
                var labels=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};AddGroupLabels(labels,l.GroupId);
                if(l.Kind=="exam")labels.Children.Add(Small(" 考査"));
                var button=WidgetButton(labels,"授業を開く",()=>LessonDetail(l),false);button.Padding=new Thickness(2);button.HorizontalContentAlignment=HorizontalAlignment.Left;if(l.State=="cancelled")button.Opacity=.55;
                if(usable)
                {
                    var attendance=AttendanceStatus(l);button.ContextMenu=AttendanceMenu(l,action=>action());
                    var shortcut=WidgetButton(Glyph("spreadsheet",15),"この授業の出欠簿"+(attendance==""?"":" · "+attendance),()=>OpenAttendance(l),false);
                    if(attendance=="出欠確認済み")shortcut.Background=LessonTone.Fill;DockPanel.SetDock(shortcut,Dock.Right);row.Children.Add(shortcut);
                }
                row.Children.Add(button);
            }
            body.Children.Add(new Border{Background=current?Soft:Brushes.Transparent,CornerRadius=new CornerRadius(8),Padding=new Thickness(2,1,2,1),Child=row});
        }
    }
    private Border WidgetTask(Todo task,DateTime today)
    {
        bool late=!task.Done&&task.Due!=""&&string.CompareOrdinal(task.Due,SchoolData.Iso(today))<0;
        var tone=task.Done?QuietTone:late?LateTone:TaskTone;
        var text=Text(task.Title,13,false,task.Done?Muted:Ink);
        if(task.Done)text.TextDecorations=TextDecorations.Strikethrough;
        var cb=new CheckBox{IsChecked=task.Done,Margin=new Thickness(4,3,4,3),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="完了を切替"};System.Windows.Automation.AutomationProperties.SetName(cb,task.Title+" 完了切替");
        var row=new DockPanel();DockPanel.SetDock(cb,Dock.Left);row.Children.Add(cb);
        var details=new StackPanel();details.Children.Add(text);if(task.Due!=""&&!task.Done)details.Children.Add(Text(DayFocus.DueLabel(task.Due,today),10,false,tone.Accent));
        var edit=WidgetButton(details,task.Title+" 編集",()=>EditAgendaTask(task.Id),false);edit.HorizontalContentAlignment=HorizontalAlignment.Left;edit.ContextMenu=AgendaContextMenu(new AgendaRow(day,"task",task.Id,task.Title,"期限",4,task.Done?"done":"open"),action=>action());row.Children.Add(edit);
        var card=TaskVisualCard(row,tone);OnToggled(cb,()=>ChangeTaskDone(task.Id,cb,card,true,()=>{Render();if(managementPage is "tasks" or "home")refreshManagement?.Invoke();}));return card;
    }
}
