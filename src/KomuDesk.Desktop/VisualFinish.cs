using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private static bool MotionAllowed=>SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
    private static ControlTemplate ParseControl(string xaml)=>(ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
    private static void InstallSoftControlTemplates(Application app)
    {
        if(SystemParameters.HighContrast)return;
        var checkbox=new Style(typeof(CheckBox),(Style)app.Resources[typeof(CheckBox)]);
        checkbox.Setters.Add(new Setter(Control.TemplateProperty,ParseControl("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
          <Grid Background="Transparent" SnapsToDevicePixels="True">
            <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Grid Width="20" Height="20" VerticalAlignment="Center" Margin="1,1,3,1">
              <Border x:Name="box" CornerRadius="6" Background="White" BorderBrush="#ACACA7" BorderThickness="1.3"/>
              <Path x:Name="tick" Data="M4,10 L8,14 16,6" Stroke="White" StrokeThickness="2.2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" Opacity="0"/>
              <Path x:Name="dash" Data="M5,10 H15" Stroke="White" StrokeThickness="2.2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" Opacity="0"/>
            </Grid>
            <ContentPresenter Grid.Column="1" Margin="3,0,0,0" RecognizesAccessKey="True" VerticalAlignment="Center"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="box" Property="BorderBrush" Value="#50504D"/></Trigger>
            <Trigger Property="IsChecked" Value="True"><Setter TargetName="box" Property="Background" Value="#343431"/><Setter TargetName="box" Property="BorderBrush" Value="#343431"/><Setter TargetName="tick" Property="Opacity" Value="1"/></Trigger>
            <Trigger Property="IsChecked" Value="{x:Null}"><Setter TargetName="box" Property="Background" Value="#343431"/><Setter TargetName="dash" Property="Opacity" Value="1"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="box" Property="BorderBrush" Value="#000000"/><Setter TargetName="box" Property="BorderThickness" Value="2"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.48"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """)));
        app.Resources[typeof(CheckBox)]=checkbox;
        var combo=new Style(typeof(ComboBox),(Style)app.Resources[typeof(ComboBox)]);
        // Editable ComboBoxes keep their native template and text/IME parts.
        var nonEditable=new Trigger{Property=ComboBox.IsEditableProperty,Value=false};
        nonEditable.Setters.Add(new Setter(Control.TemplateProperty,ParseControl("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Grid x:Name="outer" SnapsToDevicePixels="True">
            <ToggleButton x:Name="toggle" Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="frame" CornerRadius="8" Background="White" BorderBrush="#D4D4D0" BorderThickness="1">
                    <Path HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,11,0" Data="M0,0 L5,5 10,0" Stroke="#555550" StrokeThickness="1.8" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="frame" Property="Background" Value="#F3F3F0"/><Setter TargetName="frame" Property="BorderBrush" Value="#979791"/></Trigger>
                    <Trigger Property="IsChecked" Value="True"><Setter TargetName="frame" Property="BorderBrush" Value="#343431"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible="False" Margin="9,3,31,3" VerticalAlignment="Center" HorizontalAlignment="Left" Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}" ContentStringFormat="{TemplateBinding SelectionBoxItemStringFormat}"/>
            <Border x:Name="focusRing" CornerRadius="8" BorderBrush="#343431" BorderThickness="2" Opacity="0" IsHitTestVisible="False"/>
            <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False" PopupAnimation="None">
              <Border MinWidth="{Binding ActualWidth, ElementName=outer}" MaxHeight="{TemplateBinding MaxDropDownHeight}" Background="White" BorderBrush="#D4D4D0" BorderThickness="1" CornerRadius="8" Padding="3" Margin="0,3,0,0">
                <ScrollViewer CanContentScroll="True" VerticalScrollBarVisibility="Auto"><ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocusWithin" Value="True"><Setter TargetName="focusRing" Property="Opacity" Value="1"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="outer" Property="Opacity" Value="0.48"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """.Replace("PopupAnimation=\"None\"","PopupAnimation=\""+(MotionAllowed?"Fade":"None")+"\""))));
        combo.Triggers.Add(nonEditable);
        app.Resources[typeof(ComboBox)]=combo;
        var item=new Style(typeof(ComboBoxItem));
        item.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,6,8,6)));
        item.Setters.Add(new Setter(Control.ForegroundProperty,Ink));
        app.Resources[typeof(ComboBoxItem)]=item;
    }
    private FrameworkElement WidgetWeekStrip()
    {
        var grid=new Grid();
        var row=new DockPanel{Margin=new Thickness(0,2,0,8)};
        foreach(var (icon,tip,offset,dock) in new[]{("chevron-left","前の週",-7,Dock.Left),("chevron-right","次の週",7,Dock.Right)}){var move=WidgetButton(Glyph(icon,14),tip,()=>{day=day.AddDays(offset);Render();},false);move.Padding=new Thickness(2);move.MinWidth=22;DockPanel.SetDock(move,dock);row.Children.Add(move);}
        row.Children.Add(grid);
        var start=Agenda.WeekStart(day);
        for(int i=0;i<7;i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var date=start.AddDays(i);var selected=date==day.Date;var today=date==DateTime.Today;
            var stack=new StackPanel();var weekday=Text(new[]{"月","火","水","木","金","土","日"}[i],10,false,selected?White:Muted);weekday.TextAlignment=TextAlignment.Center;var number=Text(date.Day.ToString(),14,selected||today,selected?White:Ink);number.TextAlignment=TextAlignment.Center;Add(stack,weekday,number);
            var button=WidgetButton(stack,DayText(date),()=>{day=date;Render();});button.MinWidth=0;button.MinHeight=40;button.Margin=new Thickness(1);button.Padding=new Thickness(0,3,0,3);button.Background=selected?Ink:today?Soft:White;button.BorderBrush=selected||today?Ink:Line;
            Grid.SetColumn(button,i);grid.Children.Add(button);
        }
        return row;
    }
    private static Border TaskVisualCard(UIElement row,AgendaTone tone)=>new(){Background=tone==LateTone?LateTone.Fill:tone==QuietTone?Paper:White,BorderBrush=tone==LateTone?LateTone.Accent:Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(6,4,6,4),Margin=new Thickness(0,2,0,2),Child=row};
    private void ChangeTaskDone(string id,CheckBox box,Border card,bool widget,Action refresh)
    {
        var old=data.Tasks.FirstOrDefault(t=>t.Id==id);if(old==null)return;
        if(!card.IsHitTestVisible){box.IsChecked=old.Done;return;}
        bool done=box.IsChecked==true;
        if(old.Done==done)return;
        var draft=data.Clone();draft.Tasks.Single(t=>t.Id==id).Done=done;
        if(!Commit(draft,!widget,syncTasks:true)){box.IsChecked=old.Done;return;}
        if(!done||!MotionAllowed||card.ActualHeight<1){refresh();return;}
        card.IsHitTestVisible=false;card.ClipToBounds=true;card.Height=card.ActualHeight;
        var scale=new ScaleTransform(1,1);box.RenderTransformOrigin=new Point(.5,.5);box.RenderTransform=scale;
        var pop=new DoubleAnimationUsingKeyFrames();pop.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.Zero)));pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.17,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(75)),new QuadraticEase{EasingMode=EasingMode.EaseOut}));pop.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(145)),new QuadraticEase{EasingMode=EasingMode.EaseInOut}));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,pop);scale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
        var delay=TimeSpan.FromMilliseconds(150);var duration=new Duration(TimeSpan.FromMilliseconds(190));
        var collapse=new DoubleAnimation(card.ActualHeight,0,duration){BeginTime=delay,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut}};
        card.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,duration){BeginTime=delay});
        card.BeginAnimation(FrameworkElement.MarginProperty,new ThicknessAnimation(card.Margin,new Thickness(0),duration){BeginTime=delay});
        collapse.Completed+=(_,_)=>{if(!closing)refresh();};
        card.BeginAnimation(FrameworkElement.HeightProperty,collapse);
    }
    internal void CheckM9Visuals()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(VisualTreeHelper.GetChild(node,i)))yield return child;}
        T Find<T>(string name) where T:FrameworkElement=>Walk(this).OfType<T>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)==name);
        RenderWidget();UpdateLayout();
        var task=data.Tasks.First(t=>!t.Done);var box=Find<CheckBox>(task.Title+" 完了切替");
        if(!SystemParameters.HighContrast&&box.Template.FindName("tick",box)==null)throw new InvalidOperationException("rounded check template");
        box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(!data.Tasks.Single(t=>t.Id==task.Id).Done)throw new InvalidOperationException("task completion did not save");
        void Pump(int ms){var frame=new DispatcherFrame();var wait=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};wait.Tick+=(_,_)=>{wait.Stop();frame.Continue=false;};wait.Start();Dispatcher.PushFrame(frame);UpdateLayout();}
        Pump(650);
        if(Walk(this).OfType<CheckBox>().Any(x=>System.Windows.Automation.AutomationProperties.GetName(x)==task.Title+" 完了切替"))throw new InvalidOperationException("completed row did not clear");
        Find<Button>("完了済みタスクの表示切替").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
        if(Find<CheckBox>(task.Title+" 完了切替").IsChecked!=true)throw new InvalidOperationException("completed task was lost");
        var original=Content;var combo=new ComboBox{ItemsSource=new[]{"A","B"},SelectedIndex=0,Width=160,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};Content=combo;UpdateLayout();Pump(120);combo.ApplyTemplate();if(!combo.IsLoaded)throw new InvalidOperationException("combo not loaded");
        if(combo.Template.FindName("PART_Popup",combo) is not Popup popup)throw new InvalidOperationException("combo popup");
        combo.Focus();combo.IsDropDownOpen=true;Pump(150);if(!combo.IsDropDownOpen||!popup.IsOpen)throw new InvalidOperationException("combo open");combo.SelectedIndex=1;combo.IsDropDownOpen=false;Pump(100);if(!Equals(combo.SelectedItem,"B")||popup.IsOpen)throw new InvalidOperationException("combo selection");
        // Inspect rendered text, not just SelectedValue (the record used to leak in the closed selector).
        var choices=new[]{new Choice("","全クラス"),new Choice("fixture-internal-id","架空A")};
        var labeled=new ComboBox{ItemsSource=choices,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=0,Width=260,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
        Content=labeled;UpdateLayout();Pump(120);labeled.ApplyTemplate();
        void AssertLabel(string label,string id){Pump(100);var visible=Walk(labeled).OfType<TextBlock>().Select(t=>t.Text).ToArray();if(!visible.Contains(label)||visible.Any(t=>t.Contains("Choice {")||t.Contains("fixture-internal-id"))||!Equals(labeled.SelectedValue,id))throw new InvalidOperationException("closed selector label/ID regression");}
        AssertLabel("全クラス","");
        labeled.SelectedIndex=1;AssertLabel("架空A","fixture-internal-id");
        labeled.IsDropDownOpen=true;Pump(150);if(labeled.ItemContainerGenerator.ContainerFromIndex(0) is not ComboBoxItem option||!Walk(option).OfType<TextBlock>().Any(t=>t.Text=="全クラス"))throw new InvalidOperationException("dropdown item label regression");
        labeled.IsDropDownOpen=false;Pump(80);
        Content=BuildManagementContent("roster");UpdateLayout();Pump(120);
        var roster=Find<ComboBox>("名列対象クラス");if(!Walk(roster).OfType<TextBlock>().Any(t=>t.Text=="全クラス")||!Equals(roster.SelectedValue,""))throw new InvalidOperationException("roster hub label regression");
        Content=BuildManagementContent("calendar");UpdateLayout();
        if(Walk(this).OfType<Button>().Count(b=>b.MinHeight>=112&&b.Content is StackPanel)<42)throw new InvalidOperationException("month cell size");
        Content=original;UpdateLayout();
    }
}
