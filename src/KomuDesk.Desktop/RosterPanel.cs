using System.IO;
using System.Windows;
using System.Windows.Controls;
using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private List<RosterStudent> demoRoster=new();
    private List<RosterStudent> ReadRoster()=>demo?demoRoster.ToList():RosterVault.Load(RosterVault.PathName);
    private void SaveRoster(List<RosterStudent> rows){if(demo)demoRoster=rows;else RosterVault.Save(RosterVault.PathName,rows);}
    private sealed record RosterDisplay(string Id,string Class,int Number,string Name,string SurnameKana,string GivenKana,string Enrollment);
    private sealed record RosterDisplayPreview(int Row,string ClassCode,string Class,int Number,string Name,string Status);
    private void RosterSettings()=>RosterSettings(false);
    private void RosterSettings(bool wizard,string? initialClass=null)
    {
        if(updateBusy||localGoogleBusy){MessageBox.Show(Front(),"通信処理中です。終了後に名列を開いてください。");return;}
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try{RosterSettingsCore(wizard,initialClass);}finally{privateRosterOpen=previous;}
    }
    private void RosterSettingsCore(bool wizard,string? initialClass)
    {
        if(data.Classes.Count==0){MessageBox.Show(Front(),"先に学年とクラスを登録してください。");return;}
        try
        {
            var existing=ReadRoster();var w=Dialog("生徒名列",880,690);
            var tabs=new TabControl{Margin=new Thickness(12)};var roster=new TabItem{Header="名列"};var paste=new TabItem{Header="表を貼り付け"};tabs.Items.Add(roster);tabs.Items.Add(paste);
            var list=new DockPanel();var top=new StackPanel();
            var filter=new ComboBox{ItemsSource=new[]{new Choice("","全クラス")}.Concat(data.Classes.Select(c=>new Choice(c.Id,(data.Grades.Find(g=>g.Id==c.GradeId)?.Name??"")+" "+c.Name))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=data.Classes.Any(c=>c.Id==initialClass)?initialClass:"",MinWidth=160};
            var query=new TextBox{MinWidth=200,MinHeight=30};var currentOnly=new CheckBox{Content="本日在籍中のみ",Margin=new Thickness(4)};
            System.Windows.Automation.AutomationProperties.SetName(query,"名列氏名検索");System.Windows.Automation.AutomationProperties.SetName(filter,"名列クラス選択");
            var filters=new WrapPanel();Add(filters,filter,Text("氏名・かな・番号"),query,currentOnly);
            var status=Text("",12,false,Muted);Add(top,Text("登録済み名列",20,true),Text("年度 "+data.YearFrom+" ～ "+data.YearTo+" · この画面だけで氏名を表示",12,false,Muted),filters,status);DockPanel.SetDock(top,Dock.Top);list.Children.Add(top);
            var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Extended;grid.ClipboardCopyMode=DataGridClipboardCopyMode.None;grid.EnableRowVirtualization=true;
            foreach(var (label,key) in new[]{("組","Class"),("番","Number"),("氏名","Name"),("姓カナ","SurnameKana"),("名カナ","GivenKana"),("在籍期間","Enrollment")})grid.Columns.Add(Col(label,key));
            void Refresh()
            {
                var id=filter.SelectedValue as string??"";
                var scoped=existing.Where(r=>r.Year==data.YearFrom&&(id==""||r.ClassId==id)&&(currentOnly.IsChecked!=true||r.ActiveOn(SchoolData.Iso(DateTime.Today)))).ToArray();
                var matches=string.IsNullOrWhiteSpace(query.Text)?scoped:scoped.GroupBy(r=>r.ClassId).SelectMany(g=>Attendance.Search(g,data.YearFrom,g.Key,query.Text)).ToArray();
                string ClassLabel(string cid){var c=data.Classes.Find(x=>x.Id==cid);return c==null?"未登録クラス":(data.Grades.Find(g=>g.Id==c.GradeId)?.Name??"")+" "+c.Name;}
                var rows=matches.OrderBy(r=>ClassLabel(r.ClassId),StringComparer.CurrentCulture).ThenBy(r=>r.Number).Select(r=>new RosterDisplay(r.Id,ClassLabel(r.ClassId),r.Number,r.Name,r.SurnameKana,r.GivenKana,(r.EnrolledFrom??r.Year)+" ～ "+(r.EnrolledTo??"在籍中"))).ToArray();
                grid.ItemsSource=rows;status.Text=rows.Length+" / "+scoped.Length+"人（在籍履歴を含む場合は同一人物の複数所属あり）";
            }
            filter.SelectionChanged+=(_,_)=>Refresh();query.TextChanged+=(_,_)=>Refresh();currentOnly.Checked+=(_,_)=>Refresh();currentOnly.Unchecked+=(_,_)=>Refresh();
            var bar=new WrapPanel();var delete=Tool("trash","選択した名列を削除",()=>{
                var ids=grid.SelectedItems.Cast<RosterDisplay>().Select(r=>r.Id).ToHashSet();if(ids.Count==0)return;
                if(MessageBox.Show(w,ids.Count+"件の名列を削除しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                try{if(ReadAttendance().Any(s=>ids.Any(id=>Attendance.ReferencesStudent(new[]{s},id)))||existing.Any(p=>ids.Contains(p.Id)&&existing.Any(other=>other.Id!=p.Id&&other.StablePersonId==p.StablePersonId))){MessageBox.Show(w,"出欠履歴または転籍履歴のある生徒は削除できません。在籍終了として管理してください。");return;}var next=existing.Where(r=>!ids.Contains(r.Id)).ToList();SaveRoster(next);existing=next;Refresh();}catch{MessageBox.Show(w,"名列の保存に失敗しました。既存データを確認してください。");}
            });var edit=Tool("edit","名列を修正",()=>{
                if(grid.SelectedItems.Count!=1||grid.SelectedItem is not RosterDisplay selected)return;
                var pupil=existing.Single(s=>s.Id==selected.Id);var editor=Dialog("名列の修正",470,600);var form=new StackPanel{Margin=new Thickness(12)};
                var number=new TextBox{Text=pupil.Number.ToString()};var name=new TextBox{Text=pupil.Name};var surname=new TextBox{Text=pupil.SurnameKana};var given=new TextBox{Text=pupil.GivenKana};
                var end=new DatePicker{SelectedDate=pupil.EnrolledTo==null?null:SchoolData.ParseDate(pupil.EnrolledTo)};
                var reading=new TextBox{Text=pupil.FullReading??""};Field(form,"読み（分割なし・任意）",reading);var sourceCode=new TextBox{Text=pupil.SourceCode};Field(form,"元コード・学籍番号（任意）",sourceCode);
                var extraEditors=new Dictionary<string,TextBox>();if(pupil.Extra is {Count:>0} extra){var fields=new StackPanel();foreach(var x in extra){var input=new TextBox{Text=x.Value,AcceptsReturn=true,MinHeight=28};extraEditors[x.Key]=input;Field(fields,x.Key,input);}form.Children.Add(new Expander{Header="取り込み済み備考",Content=fields});}
                Field(form,"出席番号",number);Field(form,"氏名",name);Field(form,"姓カナ",surname);Field(form,"名カナ",given);Field(form,"在籍終了日（最終在籍日、空欄＝在籍中）",end);
                if(pupil.IdentityHistory is {Length:>0} history)form.Children.Add(new Expander{Header="氏名・出席番号の変更履歴",Content=Text(string.Join("\n",history.Reverse().Select(h=>h.ChangedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"  "+h.Number+"番 "+h.Name)),12,false,Muted)});
                var done=ProtectFields(editor);
                void Save(){
                    try
                    {
                        if(Agenda.ReadNumber(number.Text) is not int n)throw new InvalidDataException();
                        var until=end.SelectedDate is DateTime z?SchoolData.Iso(z):null;
                        if(until!=null&&string.CompareOrdinal(until,data.YearTo)>0)throw new InvalidDataException();
                        if(until!=null&&ReadAttendance().Any(s=>string.CompareOrdinal(s.Key.Date,until)>0&&Attendance.ReferencesStudent(new[]{s},pupil.Id)))throw new InvalidDataException();
                        var updated=RosterImport.ReviseIdentity(pupil,n,name.Text.Trim(),surname.Text.Trim(),given.Text.Trim(),DateTimeOffset.Now) with{EnrolledTo=until,FullReading=reading.Text.Trim()==""?null:reading.Text.Trim(),SourceCode=sourceCode.Text,Extra=extraEditors.Count==0?null:extraEditors.ToDictionary(x=>x.Key,x=>x.Value.Text)};
                        var next=existing.Select(s=>s.Id==pupil.Id?updated:s).ToList();SaveRoster(next);existing=next;Refresh();done();
                    }
                    catch{MessageBox.Show(editor,"名列・在籍期間または既存出欠記録と競合しています。元データは変更していません。");}
                }
                var actions=new WrapPanel();Add(actions,Primary("save","保存",Save),Tool("close","キャンセル",editor.Close));form.Children.Add(actions);SubmitOnEnter(form,Save);editor.Content=PageScroll(form);editor.Owner=w;editor.ShowDialog();
            });var transfer=Tool("classes","転籍",()=>{
                if(grid.SelectedItems.Count!=1||grid.SelectedItem is not RosterDisplay selected)return;
                var pupil=existing.Single(s=>s.Id==selected.Id);var editor=Dialog("転籍・クラス変更",470,390);editor.Owner=w;var form=new StackPanel{Margin=new Thickness(12)};
                var cls=new ComboBox{ItemsSource=data.Classes.Where(c=>c.Id!=pupil.ClassId).Select(c=>new Choice(c.Id,(data.Grades.Find(g=>g.Id==c.GradeId)?.Name??"")+" "+c.Name)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id"};
                var number=new TextBox{Text=pupil.Number.ToString()};var start=new DatePicker{SelectedDate=DateTime.Today};
                Field(form,"転籍先",cls);Field(form,"新しい出席番号",number);Field(form,"新しい在籍開始日",start);
                form.Children.Add(Text("旧クラスの出欠記録はそのまま保持し、同一生徒として新しい所属を登録します。",12,false,Muted));
                var done=ProtectFields(editor);
                void Save(){
                    try{if(cls.SelectedValue is not string target||Agenda.ReadNumber(number.Text) is not int n||start.SelectedDate is not DateTime d||d>SchoolData.ParseDate(data.YearTo))throw new InvalidDataException();
                        var next=RosterImport.Transfer(existing,pupil.Id,target,n,SchoolData.Iso(d),ReadAttendance());
                        if(MessageBox.Show(editor,"旧所属を前日で終了し、新所属を登録しますか？","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                        SaveRoster(next);existing=next;Refresh();done();}
                    catch{MessageBox.Show(editor,"転籍先・番号・日付または既存出欠との競合を確認してください。変更していません。");}
                }
                var actions=new WrapPanel();Add(actions,Primary("save","転籍を保存",Save),Tool("close","キャンセル",editor.Close));form.Children.Add(actions);SubmitOnEnter(form,Save);editor.Content=PageScroll(form);editor.ShowDialog();
            });
            var advanced=new WrapPanel();Add(advanced,transfer,delete);
            var footer=new StackPanel();Add(bar,Primary("spreadsheet","名列取り込み",()=>{GenericRosterPreview(w);existing=ReadRoster();Refresh();}),edit,Tool("close","閉じる",w.Close));
            Add(footer,bar,new Expander{Header="詳細・在籍履歴の操作",Content=advanced});
            void Selection(){edit.IsEnabled=transfer.IsEnabled=grid.SelectedItems.Count==1;delete.IsEnabled=grid.SelectedItems.Count>0;}
            grid.SelectionChanged+=(_,_)=>Selection();Selection();
            grid.MouseDoubleClick+=(_,e)=>{if(e.OriginalSource is DependencyObject source&&ItemsControl.ContainerFromElement(grid,source) is DataGridRow&&edit.IsEnabled&&grid.SelectedItem is RosterDisplay)edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
            DockPanel.SetDock(footer,Dock.Bottom);list.Children.Add(footer);list.Children.Add(grid);roster.Content=list;
            paste.Content=RosterPasteView(w,()=>existing,rows=>{SaveRoster(rows);existing=rows;Refresh();tabs.SelectedItem=roster;});
            Refresh();if(wizard)tabs.SelectedItem=paste;w.Content=tabs;w.ShowDialog();
        }
        catch{MessageBox.Show(Front(),"名列を読み込めませんでした。既存ファイルは上書きしていません。");}
    }
    private void CheckRosterWorkspace(Button open,string classId)
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var previous=demoRoster;
        demoRoster=new List<RosterStudent>{
            new(Guid.NewGuid().ToString("N"),data.YearFrom,classId,1,"架空 甲","カクウ","コウ",""),
            new(Guid.NewGuid().ToString("N"),data.YearFrom,classId,2,"架空 乙","カクウ","オツ","")
        };
        Exception? failure=null;bool checkedDialog=false;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=Application.Current.Windows.OfType<Window>().FirstOrDefault(x=>x.Title=="生徒名列");
            try
            {
                if(w==null||!privateRosterOpen)throw new InvalidOperationException("roster dialog privacy guard");
                w.UpdateLayout();
                IEnumerable<DependencyObject> Walk(DependencyObject node){yield return node;for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++)foreach(var child in Walk(System.Windows.Media.VisualTreeHelper.GetChild(node,i)))yield return child;}
                T Find<T>(string name) where T:FrameworkElement=>Walk(w).OfType<T>().First(x=>System.Windows.Automation.AutomationProperties.GetName(x)==name);
                var filter=Find<ComboBox>("名列クラス選択");var query=Find<TextBox>("名列氏名検索");var table=Walk(w).OfType<DataGrid>().Single();
                if((string?)filter.SelectedValue!=classId||table.Items.Count!=2||table.ClipboardCopyMode!=DataGridClipboardCopyMode.None)throw new InvalidOperationException("roster scope");
                var edit=Find<Button>("名列を修正");if(edit.IsEnabled)throw new InvalidOperationException("roster edit without selection");
                query.Text="かくうこう";w.UpdateLayout();if(table.Items.Count!=1||((RosterDisplay)table.Items[0]).Number!=1)throw new InvalidOperationException("roster kana query");
                table.SelectedIndex=0;if(!edit.IsEnabled)throw new InvalidOperationException("roster edit selection");
                query.Clear();w.UpdateLayout();if(table.Items.Count!=2)throw new InvalidOperationException("roster query reset");
                checkedDialog=true;
            }
            catch(Exception ex){failure=ex;}
            finally{w?.Close();}
        }));
        try{open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(failure!=null)throw failure;if(!checkedDialog||privateRosterOpen)throw new InvalidOperationException("roster guard lifetime");}
        finally{demoRoster=previous;}
    }
    private FrameworkElement RosterPasteView(Window owner,Func<List<RosterStudent>> current,Action<List<RosterStudent>> saved)
    {
        var root=new DockPanel();var top=new StackPanel();
        var stepLabel=Text("",12,true,Muted);Add(top,Text("生徒登録ウィザード",20,true),stepLabel);
        var gradePage=new StackPanel();var pastePage=new StackPanel();var mappingPage=new StackPanel();
        var grade=new ComboBox{ItemsSource=data.Grades.Select(g=>new Choice(g.Id,g.Name)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=data.Grades.Count==1?0:-1};Field(gradePage,"対象学年",grade);
        var yearStart=SchoolData.ParseDate(data.YearFrom);var yearEnd=SchoolData.ParseDate(data.YearTo);
        var enrolledFrom=new DatePicker{SelectedDate=current().Any(s=>s.Year==data.YearFrom)?(DateTime.Today<yearStart?yearStart:DateTime.Today>yearEnd?yearEnd:DateTime.Today):yearStart};
        Field(pastePage,"追加生徒の在籍開始日（初回名列は年度初日、転入は実際の日付）",enrolledFrom);
        var input=new TextBox{AcceptsReturn=true,AcceptsTab=true,Height=85,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};Add(pastePage,Text("元Excel「名列貼り付け」のA:FまたはB:Fをコピーしてください。空欄氏名は除外します。",12,false,Muted));Field(pastePage,"貼り付け欄",input);
        var manualClass=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id"};
        var manualNumber=new TextBox();var manualName=new TextBox();var manualSurname=new TextBox();var manualGiven=new TextBox();
        var manual=new StackPanel();Field(manual,"登録先クラス",manualClass);Field(manual,"出席番号",manualNumber);Field(manual,"氏名",manualName);Field(manual,"姓のカナ（任意）",manualSurname);Field(manual,"名のカナ（任意）",manualGiven);
        var manualCodes=new Dictionary<string,string>();
        var mapping=new WrapPanel();var mappings=new Dictionary<string,ComboBox>();var status=Text("対象学年を選び、Excelの範囲を貼り付けてください。",12,false,Muted);
        var grid=Table();grid.IsReadOnly=true;foreach(var (label,key) in new[]{("元行","Row"),("元の組","ClassCode"),("登録先","Class"),("番","Number"),("氏名","Name"),("判定","Status")})grid.Columns.Add(Col(label,key));
        RosterParse? parsed=null;IReadOnlyList<RosterPreview>? plan=null;Button? apply=null;
        void Invalidate(){plan=null;grid.ItemsSource=null;if(apply!=null)apply.IsEnabled=false;}
        void Reset(){Invalidate();parsed=null;mappings.Clear();mapping.Children.Clear();status.Text="組の対応を確認してください。";}
        void Parse()
        {
            Reset();
            try
            {
                parsed=RosterImport.Parse(input.Text);var classes=data.Classes.Where(c=>c.GradeId==(grade.SelectedValue as string)).ToArray();
                if(classes.Length==0){status.Text="対象学年・クラスを登録してください。";return;}
                foreach(var code in parsed.Rows.Select(r=>r.ClassCode).Distinct().Order())
                {
                    var cb=new ComboBox{ItemsSource=classes.Select(c=>new Choice(c.Id,c.Name)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",Width=110};
                    var match=classes.Where(c=>RosterImport.NormalizeCode(c.Name)==code).ToArray();if(manualCodes.TryGetValue(code,out var manualId)&&classes.Any(c=>c.Id==manualId))cb.SelectedValue=manualId;else if(match.Length==1)cb.SelectedValue=match[0].Id;
                    cb.SelectionChanged+=(_,_)=>Invalidate();mappings.Add(code,cb);
                    var item=new StackPanel{Margin=new Thickness(3)};Field(item,"元の組 "+code,cb);mapping.Children.Add(item);
                }
                status.Text=$"氏名あり {parsed.Rows.Count}行 / 空欄 {parsed.BlankRows}行 / 形式エラー {parsed.InvalidRows.Count}行。組の対応を指定してプレビュー。";
            }
            catch{status.Text="貼り付け形式を確認してください。";}
        }
        void Preview()
        {
            Invalidate();if(parsed==null)return;
            try
            {
                var map=mappings.ToDictionary(k=>k.Key,k=>k.Value.SelectedValue as string??"");
                plan=RosterImport.Preview(data,grade.SelectedValue as string??"",parsed,map,current());
                grid.ItemsSource=plan.Select(p=>new RosterDisplayPreview(p.Input.Row,p.Input.ClassCode,p.ClassName,p.Input.Number,p.Input.Name,p.Status)).ToArray();
                status.Text=$"追加 {plan.Count(p=>p.Status=="追加")} / 既存 {plan.Count(p=>p.Status=="既存")} / 要確認 {plan.Count(p=>p.Status.Contains("要確認"))+parsed.InvalidRows.Count}。差異は自動上書きしません。";
                if(parsed.InvalidRows.Count>0)status.Text+=" 形式エラー行: "+string.Join(", ",parsed.InvalidRows.Take(10));
                if(apply!=null)apply.IsEnabled=plan.Any(p=>p.Status=="追加");
            }
            catch{status.Text="元の組と登録先クラスを一対一で指定してください。";}
        }
        grade.SelectionChanged+=(_,_)=>{Reset();manualCodes.Clear();manualClass.ItemsSource=data.Classes.Where(c=>c.GradeId==(grade.SelectedValue as string)).Select(c=>new Choice(c.Id,c.Name)).ToArray();manualClass.SelectedIndex=-1;};input.TextChanged+=(_,_)=>Reset();
        manualClass.ItemsSource=data.Classes.Where(c=>c.GradeId==(grade.SelectedValue as string)).Select(c=>new Choice(c.Id,c.Name)).ToArray();
        manual.Children.Add(Tool("add","追加する生徒を入力欄に入れる",()=>{
            var id=manualClass.SelectedValue as string;var cls=data.Classes.Find(c=>c.Id==id&&c.GradeId==(grade.SelectedValue as string));
            if(cls==null||Agenda.ReadNumber(manualNumber.Text) is not int n||n<1||n>9999||string.IsNullOrWhiteSpace(manualName.Text)){status.Text="クラス・出席番号・氏名を入力してください。";return;}
            if(new[]{manualName.Text,manualSurname.Text,manualGiven.Text}.Any(t=>t.Contains('\t')||t.Contains('\r')||t.Contains('\n'))){status.Text="氏名・カナには改行やタブを入れないでください。";return;}
            var code=RosterImport.NormalizeCode(cls.Name);
            if(string.IsNullOrWhiteSpace(code)||code.Contains('\t')||code.Contains('\r')||code.Contains('\n')){status.Text="クラス名を確認してください。";return;}
            manualCodes[code]=cls.Id;
            var row=string.Join("\t",new[]{code,n.ToString(System.Globalization.CultureInfo.InvariantCulture),manualName.Text.Trim(),manualSurname.Text.Trim(),manualGiven.Text.Trim()});
            // Keep a single path through parse, class mapping and duplicate review.
            input.Text=(string.IsNullOrWhiteSpace(input.Text)?"":input.Text.TrimEnd('\r','\n')+"\n")+row;
            manualNumber.Clear();manualName.Clear();manualSurname.Clear();manualGiven.Clear();status.Text="入力欄に追加しました。次へ進むと組の対応と重複を確認できます。";
        }));
        var manualScroll=new ScrollViewer{Content=manual,MaxHeight=280,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        pastePage.Children.Add(new Expander{Header="生徒を1人ずつ追加する",Content=manualScroll,Margin=new Thickness(0,8,0,0)});
        pastePage.Children.Add(Tool("spreadsheet","クリップボードから貼付",()=>{try{input.Text=System.Windows.Clipboard.GetText();}catch{status.Text="クリップボードを読み込めませんでした。";}}));
        Add(mappingPage,Text("元の組コードを登録先クラスに対応付けます。",12,false,Muted),new ScrollViewer{Content=mapping,MaxHeight=240,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Add(top,gradePage,pastePage,mappingPage,status);DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        int step=0;
        var back=Tool("chevron-left","戻る",()=>{});
        var nextButton=Primary("chevron-right","次へ",()=>{});
        void ShowStep()
        {
            stepLabel.Text=(step+1)+"/4   学年  ›  Excel貼付  ›  組対応  ›  確認";
            gradePage.Visibility=step==0?Visibility.Visible:Visibility.Collapsed;
            pastePage.Visibility=step==1?Visibility.Visible:Visibility.Collapsed;
            mappingPage.Visibility=step==2?Visibility.Visible:Visibility.Collapsed;
            grid.Visibility=step==3?Visibility.Visible:Visibility.Collapsed;
            back.IsEnabled=step>0;nextButton.Visibility=step<3?Visibility.Visible:Visibility.Collapsed;
            if(apply!=null)apply.Visibility=step==3?Visibility.Visible:Visibility.Collapsed;
            if(step==0)status.Text="対象の学年を選択してください。";
            if(step==1)status.Text="Excelの名列を貼り付けるか、生徒を1人ずつ追加してください。";
        }
        back.Click+=(_,_)=>{if(step>0){step--;ShowStep();}};
        nextButton.Click+=(_,_)=>{
            if(step==0){if(grade.SelectedValue==null){status.Text="学年を指定してください。";return;}step=1;}
            else if(step==1){Parse();if(parsed==null||parsed.Rows.Count==0||mappings.Count==0){status.Text="有効な名列と登録済みクラスを確認してください。";return;}step=2;}
            else if(step==2){Preview();if(plan==null)return;step=3;}
            ShowStep();
        };
        var footer=new StackPanel();var actions=new WrapPanel();
        apply=Primary("save","追加する",()=>{
            if(plan==null)return;
            if(MessageBox.Show(owner,"追加対象だけを登録します。既存の氏名を変更・削除しません。","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{if(enrolledFrom.SelectedDate is not DateTime start||start<yearStart||start>yearEnd)throw new InvalidDataException();var next=RosterImport.Add(data.YearFrom,current(),plan,SchoolData.Iso(start));saved(next);input.Clear();manualCodes.Clear();Reset();step=0;ShowStep();}catch{status.Text="保存に失敗しました。元の名列は変更していません。";}
        });apply.IsEnabled=false;Add(actions,back,nextButton,apply,Tool("close","最初から",()=>{input.Clear();Reset();step=0;ShowStep();}));
        Add(footer,Text("名列はWindowsユーザーに紐づく暗号化ファイルに保存。通常のバックアップ・Google連携・帳票には含めません。",11,false,Muted),actions);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(grid);ShowStep();return root;
    }
    internal void CheckRosterVault()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var root=Path.Combine(Path.GetTempPath(),"komu-roster-"+Guid.NewGuid().ToString("N"));var path=Path.Combine(root,"roster.bin");
        try
        {
            var list=new List<RosterStudent>{new(Guid.NewGuid().ToString("N"),"2026-04-01","fictional-class",1,"架空名列テスト","カクウ","テスト","101")};
            RosterVault.Save(path,list);if(!RosterVault.Load(path).SequenceEqual(list))throw new Exception("roster roundtrip");
            if(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(list[0].Name))throw new Exception("plaintext roster");
            string moved=PrivateVaultLocation.Resolve(root,"roster.bin",p=>{_=RosterVault.Load(p);});
            if(!File.Exists(path)||!RosterVault.Load(moved).SequenceEqual(list)||Path.GetDirectoryName(moved)==root)throw new Exception("private directory migration");
            PrivateVaultLocation.VerifyDirectory(Path.GetDirectoryName(moved)!);
            var rich=list.Select(s=>s with{FullReading="架空読みカナリア",Extra=new(){{"架空項目","架空備考カナリア"}}}).ToList();RosterVault.Save(path,rich);
            var loaded=RosterVault.Load(path).Single();if(loaded.FullReading!=rich[0].FullReading||loaded.Extra?["架空項目"]!="架空備考カナリア"||!File.Exists(path+".previous"))throw new Exception("private fields roundtrip");
            if(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("架空備考カナリア"))throw new Exception("plaintext extra");
            File.WriteAllText(path,"invalid-fictional-vault");try{RosterVault.Save(path,rich);throw new Exception("unreadable vault overwritten");}catch(System.Security.Cryptography.CryptographicException){}if(File.ReadAllText(path)!="invalid-fictional-vault")throw new Exception("vault changed on failure");
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
