using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private void ClassSetupWizard()
    {
        var w=Dialog("クラス登録ウィザード",550,520,false);
        var root=new DockPanel{Margin=new Thickness(16)};
        var steps=new ContentControl();
        DockPanel.SetDock(steps,Dock.Top);root.Children.Add(steps);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var back=Tool("chevron-left","戻る",()=>{});
        var next=ImportAction("次へ",()=>{});
        Add(actions,Tool("close","キャンセル",w.Close),back,next);DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
        var host=new ContentControl();root.Children.Add(host);
        var grade=new ComboBox{IsEditable=true,ItemsSource=data.Grades.Select(g=>g.Name).Distinct().ToArray()};
        var classes=new TextBox{AcceptsReturn=true,MinHeight=90,TextWrapping=TextWrapping.Wrap};
        var subject=new ComboBox{IsEditable=true,ItemsSource=data.Subjects.Select(s=>s.Name).Distinct().ToArray()};
        var registerSubject=new CheckBox{Content="担当科目も登録する",IsChecked=true};
        registerSubject.Checked+=(_,_)=>subject.IsEnabled=true;registerSubject.Unchecked+=(_,_)=>subject.IsEnabled=false;
        int step=0;var error=Text("",12,false,LateTone.Accent);
        string[] Names()=>classes.Text.Split(new[]{'、',',','，','\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x!="").Distinct().ToArray();
        void Show()
        {
            // Detach reused controls before moving to a new step.
            if(host.Content is ScrollViewer sv&&sv.Content is StackPanel old)old.Children.Clear();
            var p=new StackPanel();steps.Content=StepProgress(step,"学年","クラス","科目","確認");
            error.Text="";back.IsEnabled=step>0;next.Content=step==3?"登録":"次へ";
            AutomationProperties.SetName(next,step==3?"登録":"次へ");
            if(step==0){Add(p,Text("対象の学年",20,true),Text("既存の学年を選ぶか、新しい学年名を入力してください。",12,false,Muted));Field(p,"学年",grade);var choices=new WrapPanel();foreach(var g in new[]{"中1","中2","中3","高1","高2","高3"})choices.Children.Add(WidgetButton(g,g,()=>grade.Text=g));p.Children.Add(choices);}
            else if(step==1){Add(p,Text("クラスを登録",20,true),Text(grade.Text,13,true));Field(p,"クラス名",classes,"読点・カンマ・改行で区切ります。");var choices=new WrapPanel();foreach(var names in new[]{"A、B、C、D、E","E、W、C、S、N","1、2、3、4、5"})choices.Children.Add(WidgetButton(names,names,()=>classes.Text=names));p.Children.Add(choices);}
            else if(step==2){Add(p,Text("担当科目（任意）",20,true),registerSubject);Field(p,"科目",subject,"名列だけを登録する場合はチェックを外してください。");}
            else {Add(p,Text("登録内容の確認",20,true),Text(grade.Text+" · "+Names().Length+"クラス",14,true));foreach(var name in Names())p.Children.Add(CardBox(Text(name+(registerSubject.IsChecked==true?" · "+subject.Text:""),14)));p.Children.Add(Text("既存の同名クラス・担当授業は再利用します。",12,false,Muted));}
            p.Children.Add(error);if(!demo&&step<3){Control first=step==0?grade:step==1?classes:subject;Dispatcher.BeginInvoke(()=>first.Focus(),System.Windows.Threading.DispatcherPriority.Loaded);}host.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        back.Click+=(_,_)=>{if(step>0){step--;Show();}};
        next.Click+=(_,_)=>{
            if(step==0&&string.IsNullOrWhiteSpace(grade.Text)){error.Text="学年を入力してください。";return;}
            if(step==1&&(Names().Length==0||Names().Length>100)){error.Text="クラス名を1〜100件入力してください。";return;}
            if(step==2&&registerSubject.IsChecked==true&&string.IsNullOrWhiteSpace(subject.Text)){error.Text="科目名を入力するか、チェックを外してください。";return;}
            if(step<3){step++;Show();return;}
            try{var draft=data.Clone();SchoolSetup.RegisterClasses(draft,grade.Text,Names());if(registerSubject.IsChecked==true)SchoolSetup.Register(draft,grade.Text,subject.Text,Names());if(Commit(draft))w.Close();}catch(Exception ex){Error(ex);}
        };
        SubmitOnEnter(root,()=>next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));Show();w.Content=root;w.ShowDialog();
    }
}
