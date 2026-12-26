using System.Windows;
using System.Windows.Controls;
using System.Collections.ObjectModel;
using System.Windows.Automation;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private FrameworkElement BuildBasicSettingsPage(Action<Action> modal)
    {
        var p=new StackPanel();Add(p,Text("学校・年度の基本設定",24,true));
        void Section(string title,string status,params (string Icon,string Label,Action Open)[] items){var body=new StackPanel();if(status!="")body.Children.Add(Text(status,12,false,Muted));var bar=new WrapPanel();foreach(var item in items)bar.Children.Add(Tool(item.Icon,item.Label,()=>modal(item.Open)));body.Children.Add(bar);p.Children.Add(new Expander{Header=title,Content=body,IsExpanded=true,Margin=new Thickness(2,5,2,5)});}
        Section("年度・学期","年度 "+data.YearFrom+" ～ "+data.YearTo,("calendar","年度を設定",Year),("calendar","新年度を開始",NextYear),("notebook","過年度の記録",YearHistory));
        Section("学年・組",data.Grades.Count+"学年 · "+data.Classes.Count+"組 · 番号未設定 "+(data.Grades.Count(g=>g.Number==null)+data.Classes.Count(c=>c.Number==null))+"件",("classes","学年・組をまとめて設定",SchoolMasterSettings));
        Section("担当授業",data.Groups.Count+"件登録",("classes","担当授業を登録",RegisterGroups),("notebook","科目を登録",Subjects),("classes","担当授業詳細",Groups),("classes","クラス登録ウィザード",ClassSetupWizard));
        Section("時間割・時程",data.Timetables.Count+"版",("timetable","週間時間割",PaintWeekly),("bell","特別時程",SpecialProfiles),("spreadsheet","Excel時間割",ImportWeeklyFile),("bell","通常時程",Bells),("bell","標準時程を適用",ApplyStandardSchedule),("timetable","時間割の版",Versions));
        Section("学期・考査",data.Academic==null?"未設定":"設定済み · 考査判断未設定 "+AcademicSchedule.MissingDecisions(data).Length+"件",("calendar","学期・考査の一括設定",AcademicSettings),("calendar-day",DayEditorTitle,()=>EditDay(DateTime.Today)),("calendar","予定連動ルール",RuleSettings),("calendar","変更候補",ScheduleReview));
        Section("生徒名列（任意）","",("classes","生徒名列へ",()=>OpenManagement("roster")));
        return PageScroll(p);
    }
    private void SchoolMasterSettings()=>SchoolMasterSettings(null);
    private void SchoolMasterSettings(Window? owner)
    {
        var w=Dialog("学年・組の共通設定",1000,800);if(owner!=null)w.Owner=owner;var source=data;string generation=System.Text.Json.JsonSerializer.Serialize(source);
        w.Content=BuildSchoolMasterEditor(source,plan=>{
            // Recheck the generation, not a silent overwrite of another editor's data.
            if(System.Text.Json.JsonSerializer.Serialize(data)!=generation){MessageBox.Show(w,"編集中に校務データが変更されました。既存変更を保護するため保存を中止しました。画面を開き直してください。");return false;}
            if(MessageBox.Show(w,"表示した学年・組の変更を保存しますか？既存の授業・名列IDは維持します。","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            return Commit(plan);
        },out var dirty,out var accepted);
        var finish=ProtectDraft(w,dirty);accepted.Changed+=(_,_)=>finish();w.ShowDialog();
    }
    private sealed class MasterAccepted { public event EventHandler? Changed;public void Raise()=>Changed?.Invoke(this,EventArgs.Empty); }
    private FrameworkElement BuildSchoolMasterEditor(SchoolData source,Func<SchoolData,bool> save,out Func<bool> dirty,out MasterAccepted accepted)
    {
        var draft=source.Clone();
        var grades=new ObservableCollection<Grade>(draft.Grades);
        var templates=new ObservableCollection<ClassTemplate>(draft.CommonClasses);
        var classes=new ObservableCollection<SchoolClass>(draft.Classes);
        var notifier=new MasterAccepted();accepted=notifier;
        var p=new StackPanel{Margin=new Thickness(12)};
        Add(p,Text("学年・組の共通設定",22,true),Text("「共通組」のチェックを外した学年は、3で組を個別に設定できます。",12,false,Muted));
        DataGrid MakeGrid(string label,object rows,double height,params DataGridColumn[] columns){
            var grid=Table();grid.CanUserDeleteRows=false;grid.ItemsSource=(System.Collections.IEnumerable)rows;grid.Height=height;grid.Margin=new Thickness(0,3,0,5);grid.SelectionMode=DataGridSelectionMode.Single;grid.SelectionUnit=DataGridSelectionUnit.FullRow;
            AutomationProperties.SetName(grid,label);foreach(var c in columns)grid.Columns.Add(c);return grid;}
        var gg=MakeGrid("学年一覧",grades,262,Col("学年番号","Number"),Col("学年名","Name"),Col("別名（読点区切り）","AliasText"),CheckCol("共通組","UseCommonClasses"),ColorCol("色","Color"));
        var tg=MakeGrid("共通組一覧",templates,150,Col("組番号","Number"),Col("組名称","Name"),Col("別名","AliasText"));
        var cg=MakeGrid("個別組一覧",classes,195,Col("組番号","Number"),Col("組名称","Name"),Col("別名","AliasText"),ColorCol("色","Color"));
        var selected=Text("学年行を選択すると、下にその学年の組が表示されます。",12,false,Muted);
        var output=Text("",12,false,Muted);output.TextWrapping=TextWrapping.Wrap;
        SchoolData Snapshot(){var copy=draft.Clone();copy.Grades=grades.ToList();copy.CommonClasses=templates.ToList();copy.Classes=classes.ToList();return copy.Clone();}
        bool End()=>new[]{gg,tg,cg}.All(g=>g.CommitEdit(DataGridEditingUnit.Cell,true)&&g.CommitEdit(DataGridEditingUnit.Row,true));
        string Fingerprint()=>System.Text.Json.JsonSerializer.Serialize(Snapshot());var initial=Fingerprint();dirty=()=>{End();return initial!=Fingerprint();};
        void RefreshClasses(){if(gg.SelectedItem is Grade g){selected.Text=g.Name+(g.UseCommonClasses?"（共通組を使用）":"（個別設定）");cg.ItemsSource=classes.Where(c=>c.GradeId==g.Id).ToArray();cg.IsReadOnly=false;foreach(var col in cg.Columns)col.IsReadOnly=g.UseCommonClasses&&((string?)col.Header)!="色";}else{cg.ItemsSource=Array.Empty<SchoolClass>();cg.IsReadOnly=true;}}
        cg.BeginningEdit+=(_,e)=>{if(gg.SelectedItem is Grade g&&g.UseCommonClasses&&((string?)e.Column.Header)!="色")e.Cancel=true;};
        gg.SelectionChanged+=(_,_)=>RefreshClasses();gg.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,new RoutedEventHandler((_,e)=>{if(e.OriginalSource is CheckBox{DataContext:Grade g}){gg.SelectedItem=g;RefreshClasses();}}));gg.CellEditEnding+=(_,_)=>gg.Dispatcher.BeginInvoke(new Action(RefreshClasses));
        int Next(IEnumerable<int?> numbers){var used=numbers.Where(n=>n.HasValue).Select(n=>n!.Value).ToHashSet();return Enumerable.Range(1,9999).First(n=>!used.Contains(n));}
        void AddDefault(){if(!End())return;try{var s=Snapshot();SchoolMaster.AddDefaultGrades(s);foreach(var g in s.Grades)grades.Add(g);gg.SelectedIndex=0;}catch(Exception ex){output.Text=ex.Message;}}
        void AddGrade(){if(!End())return;int n=Next(grades.Select(g=>g.Number));var g=new Grade{Number=n,Name=n+"年生",UseCommonClasses=true};grades.Add(g);gg.SelectedItem=g;gg.ScrollIntoView(g);}
        void AddTemplate(){if(!End())return;int n=Next(templates.Select(t=>t.Number));var t=new ClassTemplate{Number=n,Name=n.ToString()};templates.Add(t);tg.SelectedItem=t;}
        void Preset(string[] names){if(!End())return;if(templates.Count!=0){output.Text="既存の共通組を直接編集してください。初期候補は空のときだけ追加します。";return;}for(int i=0;i<names.Length;i++)templates.Add(new ClassTemplate{Number=i+1,Name=names[i]});}
        void AddClass(){if(!End()||gg.SelectedItem is not Grade g)return;if(g.UseCommonClasses){output.Text="共通組に追加するか、学年の共通組チェックを外してください。";return;}int n=Next(classes.Where(c=>c.GradeId==g.Id).Select(c=>c.Number));var c=new SchoolClass{GradeId=g.Id,Number=n,Name=n+"組"};classes.Add(c);RefreshClasses();cg.SelectedItem=c;}
        void RemoveTemplate(){if(!End()||tg.SelectedItem is not ClassTemplate t)return;templates.Remove(t);output.Text="この組をすでに使っている場合は、保存する前に止めてお知らせします。";}
        SchoolData? Preview(){if(!End())return null;try{var plan=SchoolMaster.Plan(Snapshot());SchoolMaster.GuardTransition(source,plan);var lines=new List<string>();foreach(var g in plan.Grades){var rows=plan.Classes.Where(c=>c.GradeId==g.Id).ToArray();lines.Add((g.Number?.ToString()??"未割当")+" "+g.Name+" · "+(g.UseCommonClasses?"共通":"個別")+" · "+string.Join(" / ",rows.Select(c=>(c.Number?.ToString()??"未割当")+":"+c.Name+(source.Classes.FirstOrDefault(x=>x.Id==c.Id) is SchoolClass old?old.Name!=c.Name||old.Number!=c.Number?"（旧 "+(old.Number?.ToString()??"未割当")+":"+old.Name+"）":"":"（追加）"))));}output.Text="保存候補："+plan.Grades.Count+"学年・"+plan.Classes.Count+"組\n"+string.Join("\n",lines);return plan;}catch(Exception ex){output.Text=ex.Message;return null;}}
        var gradeBar=new WrapPanel();Add(gradeBar,Btn("初期6学年",AddDefault),Btn("学年追加",AddGrade),Btn("全学年を共通設定に",()=>{if(!End())return;foreach(var g in grades)g.UseCommonClasses=true;gg.Items.Refresh();RefreshClasses();}));
        var tempBar=new WrapPanel();Add(tempBar,Btn("英字 A〜C",()=>Preset(new[]{"A","B","C"})),Btn("数字 1〜3",()=>Preset(new[]{"1","2","3"})),Btn("組追加",AddTemplate),Btn("選択した共通組を除く",RemoveTemplate));
        Add(p,Text("1  学年一覧",15,true),gradeBar,gg,Text("2  全学年共通の組",15,true),Text("名前を変えると、共通組を使うすべての学年に反映します。",12,false,Muted),tempBar,tg,Text("3  学年別の組（必要な場合だけ）",15,true),selected,Btn("個別組を追加",AddClass),cg);
        var footer=new WrapPanel();Add(footer,Btn("変更をプレビュー",()=>Preview()),Primary("save","確認して保存",()=>{var plan=Preview();if(plan!=null&&save(plan))notifier.Raise();}));Add(p,footer,output);gg.SelectedIndex=grades.Count>0?0:-1;RefreshClasses();return PageScroll(p);
    }
    internal void CheckSchoolMasterUi()
    {
        if(!demo)throw new InvalidOperationException("demo only");var d=SchoolData.Empty(DateTime.Today);SchoolData? saved=null;
        Content=BuildSchoolMasterEditor(d,p=>{saved=p;return true;},out var dirty,out _);UpdateLayout();
        IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(System.Windows.Media.VisualTreeHelper.GetChild(node,i)))yield return child;}
        void Click(string label){var b=Walk(this).OfType<Button>().First(x=>AutomationProperties.GetName(x)==label||x.Content as string==label);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();}
        Click("初期6学年");Click("英字 A〜C");Click("変更をプレビュー");if(!dirty()||d.Grades.Count!=0)throw new InvalidOperationException("master draft isolation");
        var color=Walk(this).OfType<ComboBox>().First(x=>AutomationProperties.GetName(x)=="色");color.SelectedValue="#EAD9D9";
        Click("確認して保存");if(saved==null||saved.Schema!=4||saved.Grades.Count!=6||saved.Classes.Count!=18||saved.Classes.Select(c=>c.Id).Distinct().Count()!=18)throw new InvalidOperationException("master UI save");
        if(saved.Grades[0].Color!="#EAD9D9"||saved.Grades[1].Color!="#D9E8D8")throw new InvalidOperationException("color choice");
        // A colour typed by hand in an earlier version is shown and kept.
        saved.Grades[0].Color="#123456";Content=BuildSchoolMasterEditor(saved,_=>true,out var kept,out _);UpdateLayout();
        if(Walk(this).OfType<ComboBox>().First(x=>AutomationProperties.GetName(x)=="色").SelectedItem is not Swatch{Id:"#123456"}||kept())throw new InvalidOperationException("custom color kept");
    }
}
