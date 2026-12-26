using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    // Same visual hierarchy as the roster import. A scrollable flow avoids clipping
    // input fields and review tables at small screen sizes / increased DPI.
    private sealed class GuidedFlow
    {
        internal readonly StackPanel Page=new(){Margin=new Thickness(16)};
        internal readonly ImportStep First,Second,Third;
        internal GuidedFlow(string title,string hint,(string Title,string Help) first,(string Title,string Help) second,(string Title,string Help) third)
        {
            var heading=new StackPanel{Margin=new Thickness(0,0,0,12)};
            Add(heading,Text(title,25,true),Text(hint,12,false,Muted));Page.Children.Add(heading);
            First=new ImportStep(1,first.Title,first.Help);Second=new ImportStep(2,second.Title,second.Help);Third=new ImportStep(3,third.Title,third.Help);
            Add(Page,First.Card,Second.Card,Third.Card);
            Stage(1);
        }
        internal void Stage(int current)
        {
            int n=0;
            foreach(var step in new[]{First,Second,Third}){n++;step.SetState(n<current?"入力済み":n==current?"現在の操作":"次の手順",n==current,n<current);}
        }
        internal void Put(ImportStep step,params UIElement[] controls)
        {
            var body=new StackPanel();Add(body,controls);step.Body.Children.Add(body);
        }
        internal void Reveal(ImportStep step){if(step.Card.IsLoaded)step.Card.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{if(step.Card.IsVisible)step.Number.BringIntoView();}));}
        internal ScrollViewer View()=>new(){Content=Page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
    private static void FlowActionEmphasis(Button button,bool primary)
    {
        button.Background=primary?Ink:White;button.Foreground=primary?White:Ink;
        button.BorderBrush=primary?Ink:Line;button.FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal;
    }
    private static Border StepProgress(int current,params string[] labels)
    {
        var strip=new Grid{Margin=new Thickness(0,0,0,12)};
        for(int i=0;i<labels.Length;i++)
        {
            strip.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
            var body=new StackPanel{Margin=new Thickness(5,6,5,6)};
            var digit=Text((i+1).ToString(),16,true,i==current?White:Ink);digit.TextAlignment=TextAlignment.Center;
            var circle=new Border{Width=30,Height=30,CornerRadius=new CornerRadius(15),Background=i==current?Ink:Soft,Child=digit,HorizontalAlignment=HorizontalAlignment.Center};
            var label=Text(labels[i],12,i==current,i==current?Ink:Muted);label.TextAlignment=TextAlignment.Center;
            var state=Text(i<current?"済":i==current?"現在":"",10,false,Muted);state.TextAlignment=TextAlignment.Center;
            Add(body,circle,label,state);var card=new Border{Child=body,Background=White,BorderBrush=i==current?Ink:Line,BorderThickness=new Thickness(i==current?1.5:1),CornerRadius=new CornerRadius(8),Margin=new Thickness(2)};
            AutomationProperties.SetName(card,(i+1)+" "+labels[i]+(i==current?" 現在の手順":""));Grid.SetColumn(card,i);strip.Children.Add(card);
        }
        return new Border{Child=strip};
    }
}
