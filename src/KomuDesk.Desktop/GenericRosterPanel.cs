using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private sealed record GenericSheetOption(int Index,string Label);
    private sealed record GenericDisplay(RosterRowCandidate Candidate,string Position,string Grade,string Class,string Number,string Name,string Status,string Reason,string Decision);
    private void GenericRosterPreview()=>GenericRosterPreview(null);
    internal void CheckGenericRosterUi()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var original=data;var roster=demoRoster;
        try
        {
            data=SchoolData.Empty(new DateTime(2026,4,1));SchoolSetup.Register(data,"架空学年","架空科目",new[]{"A"});demoRoster=new();
            GenericRosterPreviewCore(null,true);
            if(demoRoster.Count!=1||demoRoster[0].ClassId!=data.Classes[0].Id||data.Groups[0].ClassId!=demoRoster[0].ClassId)throw new InvalidOperationException("generic roster UI linkage");
        }
        finally{data=original;demoRoster=roster;}
    }
    private bool privateRosterOpen;
    private void GenericRosterPreview(Window? owner)
    {
        if(updateBusy||localGoogleBusy){MessageBox.Show(owner??management??this,"通信処理中です。終了後に名列を開いてください。");return;}
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try{GenericRosterPreviewCore(owner);}catch{MessageBox.Show(owner??management??this,"名列を開けません。既存ファイルは上書きしていません。");}finally{privateRosterOpen=previous;}
    }
    private void GenericRosterPreviewCore(Window? owner,bool smoke=false)
    {
        var w=Dialog("名列取り込み",1240,840);if(owner!=null)w.Owner=owner;
        var source=data.Clone();var sourceGeneration=System.Text.Json.JsonSerializer.Serialize(source);
        var existing=ReadRoster();var rosterGeneration=System.Text.Json.JsonSerializer.Serialize(existing);
        var decisions=new Dictionary<(string,int,int,int),string>();var overrides=new Dictionary<(string,int,int,int),RosterRowCandidate>();RosterRowCandidate[] analyzed=Array.Empty<RosterRowCandidate>();
        (string,int,int,int) Key(RosterRowCandidate r)=>(r.Sheet,r.Row,r.FirstColumn,r.LastColumn);
        string Decision(RosterRowCandidate r){var v=decisions.GetValueOrDefault(Key(r),r.Status=="candidate"?"adopt":r.Status is "header" or "blank" or "outside"?"exclude":"unresolved");return v=="adopt"&&r.Status!="candidate"?"unresolved":v;}
        RosterSheet[] sheets=Array.Empty<RosterSheet>();
        var choices=new Dictionary<int,(string Grade,string Class)>();
        var encoding=new ComboBox{ItemsSource=new[]{"UTF-8 / BOM","CP932 (Shift_JIS)"},SelectedIndex=0,MinWidth=130};
        var regions=new Dictionary<int,RosterRegion[]>();
        var root=new DockPanel{Margin=new Thickness(12)};
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        Add(top,Text("名列取り込み",22,true),Text("原本は変更しません。確定した名列だけをこのPCで暗号化保存します。外部送信は行いません。実データは校内規則に従って扱ってください。",12,false,Muted));
        var status=Text("Excel・CSV・TSVを選択してください。",12,false,Muted);status.TextWrapping=TextWrapping.Wrap;
        var sheet=new TabControl{MinHeight=34,TabStripPlacement=Dock.Bottom,Padding=new Thickness(0)};
        var sheetIndices=new List<int>();var showHidden=new CheckBox{Content="補助・非表示シートも表示"};
        var raw=new RosterSheetGrid();var rangeBox=new TextBox{Width=110,Margin=new Thickness(4,0,8,0)};
        var selectionInfo=Text("範囲を選択",12,false,Muted);
        raw.SelectionChanged+=()=>{rangeBox.Text=raw.Address;selectionInfo.Text=raw.SelectionSummary;};
        rangeBox.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){if(!raw.SelectAddress(rangeBox.Text))selectionInfo.Text="範囲を確認してください";e.Handled=true;}};
        var included=new HashSet<int>();
        
        var grade=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=140,ItemsSource=new[]{new Choice("","学年の補完なし")}.Concat(source.Grades.Select(g=>new Choice(g.Id,g.Name))).ToArray(),SelectedIndex=0};
        var cls=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=140};
        var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Extended;
        foreach(var item in new[]{("元位置","Position"),("学年","Grade"),("組","Class"),("番","Number"),("氏名","Name"),("判定","Status"),("理由","Reason"),("採否","Decision")})grid.Columns.Add(Col(item.Item1,item.Item2));
        var detail=Text("",12,false,Muted);detail.TextWrapping=TextWrapping.Wrap;
        grid.SelectionChanged+=(_,_)=>{detail.Text=grid.SelectedItem is GenericDisplay row?string.Join(" / ",row.Candidate.Raw.Select(c=>LessonReports.ExcelColumn(c.Column)+": "+c.Value+(c.RawValue==null?"":" [生値 "+c.RawValue+"]")+(c.OriginalRow.HasValue?" [元 "+LessonReports.ExcelColumn(c.OriginalColumn!.Value)+c.OriginalRow+"]":""))):"";};
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);Add(bottom,new Expander{Header="選択行の元セル",Content=new ScrollViewer{Content=detail,MaxHeight=76,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
        var workspace=new Grid();workspace.RowDefinitions.Add(new(){Height=new GridLength(3,GridUnitType.Star),MinHeight=180});workspace.RowDefinitions.Add(new(){Height=GridLength.Auto});workspace.RowDefinitions.Add(new(){Height=new GridLength(2,GridUnitType.Star),MinHeight=110});
        var sheetPane=new DockPanel();DockPanel.SetDock(sheet,Dock.Bottom);sheetPane.Children.Add(sheet);
        var rangeBar=new WrapPanel();Add(rangeBar,Text("範囲"),rangeBox,selectionInfo);DockPanel.SetDock(rangeBar,Dock.Top);sheetPane.Children.Add(rangeBar);sheetPane.Children.Add(raw);
        workspace.Children.Add(sheetPane);var splitter=new GridSplitter{Height=6,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeDirection=GridResizeDirection.Rows,ResizeBehavior=GridResizeBehavior.PreviousAndNext};Grid.SetRow(splitter,1);workspace.Children.Add(splitter);
        var resultPane=new DockPanel();var resultHeading=Text("取り込み結果",13,true);DockPanel.SetDock(resultHeading,Dock.Top);resultPane.Children.Add(resultHeading);resultPane.Children.Add(grid);Grid.SetRow(resultPane,2);workspace.Children.Add(resultPane);root.Children.Add(workspace);
        int Current()=>sheet.SelectedIndex>=0&&sheet.SelectedIndex<sheetIndices.Count?sheetIndices[sheet.SelectedIndex]:-1;
        bool setting=false;
        void ClassChoices(string g,string c="")
        {
            cls.ItemsSource=new[]{new Choice("","組の補完なし")}.Concat(source.Classes.Where(x=>x.GradeId==g).Select(x=>new Choice(x.Id,x.Name))).ToArray();
            cls.SelectedValue=c;if(cls.SelectedIndex<0)cls.SelectedIndex=0;
        }
        string Japanese(string s)=>s switch{"candidate"=>"採用候補","review"=>"要確認","outside"=>"領域外","blank"=>"空欄","header"=>"見出し",_=>s};
        string DecisionLabel(string s)=>s switch{"adopt"=>"採用","hold"=>"保留","exclude"=>"除外",_=>"未決定"};
        void Analyze(bool reset=true)
        {
            if(reset){decisions.Clear();overrides.Clear();analyzed=Array.Empty<RosterRowCandidate>();}
            try
            {
                if(Current()<0){analyzed=Array.Empty<RosterRowCandidate>();grid.ItemsSource=null;detail.Text="";status.Text="表示するシートを詳細設定から選択してください。";return;}
                var rows=new List<RosterRowCandidate>();int count=0;
                for(int i=0;i<sheets.Length;i++)
                {
                    if(!included.Contains(i)||sheets[i].ReadError!=null)continue;
                    var fallback=choices.GetValueOrDefault(i);
                    var result=GenericRoster.Analyze(source,sheets[i],regions.GetValueOrDefault(i),fallback.Grade,fallback.Class);
                    rows.AddRange(result.Rows.Where(r=>r.Status!="outside"||overrides.ContainsKey(Key(r))).Select(r=>overrides.GetValueOrDefault(Key(r),r)));count+=result.Regions.Length;
                }
                var all=RosterCommit.Classify(source,existing,GenericRoster.MarkCrossSheetDuplicates(rows));analyzed=all;var selected=sheets[Current()];
                grid.ItemsSource=all.Where(r=>r.Sheet==selected.Name).Select(r=>new GenericDisplay(r,$"{r.Row}行 {LessonReports.ExcelColumn(r.FirstColumn)}:{LessonReports.ExcelColumn(r.LastColumn)}",source.Grades.Find(g=>g.Id==r.GradeId)?.Name??"",source.Classes.Find(c=>c.Id==r.ClassId)?.Name??"",r.Number?.ToString()??"",r.Name,Japanese(r.Status),r.Reason,DecisionLabel(Decision(r)))).ToArray();
                status.Text=$"全{sheets.Length}シート / {count}領域 / 採用候補 {all.Count(x=>x.Status=="candidate")} / 要確認 {all.Count(x=>x.Status=="review")} / 領域外 {all.Count(x=>x.Status=="outside")} / 見出し・空欄 {all.Count(x=>x.Status is "header" or "blank")}";
                status.Text+=" / 採用 "+all.Count(x=>Decision(x)=="adopt")+" / 保留 "+all.Count(x=>Decision(x)=="hold")+" / 未決定 "+all.Count(x=>Decision(x)=="unresolved");
                raw.SetRegions(included.Contains(Current())?regions.GetValueOrDefault(Current())??GenericRoster.Detect(selected):Array.Empty<RosterRegion>());
                if(selected.ReadError!=null)status.Text=selected.ReadError;
                else if(!included.Contains(Current()))status.Text="シートを表示中。範囲をドラッグして「範囲を追加」、または自動判別を選択してください。";
                if(selected.Hidden||selected.HiddenRows?.Length>0||selected.HiddenColumns?.Length>0)status.Text+=" / 非表示要素あり";
                if(selected.Merges?.Length>0)status.Text+=" / 結合セルあり（値は自動補完しません）";
                if(selected.Transposed)status.Text+=" / 転置表示・元座標は選択行に表示";
                if(reset)status.Text+=" / 再解析したため行ごとの採否・修正は初期化されました。";
            }
            catch{analyzed=Array.Empty<RosterRowCandidate>();grid.ItemsSource=null;detail.Text="";status.Text="解析できません。範囲・列対応・ファイル形式を確認してください。";}
        }
        void RebuildTabs(int prefer=-1)
        {
            sheet.Items.Clear();sheetIndices.Clear();
            for(int i=0;i<sheets.Length;i++){if((sheets[i].Hidden||sheets[i].Name.Equals("SelectOption",StringComparison.OrdinalIgnoreCase))&&showHidden.IsChecked!=true)continue;sheetIndices.Add(i);sheet.Items.Add(new TabItem{Header=sheets[i].Name+(sheets[i].Hidden?"（非表示）":"")+(sheets[i].ReadError!=null?" ⚠":"")});}
            sheet.SelectedIndex=sheetIndices.Contains(prefer)?sheetIndices.IndexOf(prefer):sheetIndices.Count>0?0:-1;
        }
        void RefreshRaw(){raw.LoadSheet(Current()>=0?sheets[Current()]:null);}
        showHidden.Checked+=(_,_)=>{var i=Current();setting=true;RebuildTabs(i);setting=false;RefreshRaw();Analyze(false);};
        showHidden.Unchecked+=(_,_)=>{var i=Current();setting=true;RebuildTabs(i);setting=false;RefreshRaw();Analyze(false);};
        void Load(RosterSheet[] value)
        {
            setting=true;sheets=value;choices.Clear();regions.Clear();grid.ItemsSource=null;detail.Text="";
            included.Clear();RebuildTabs();grade.SelectedIndex=0;ClassChoices("");setting=false;
            RefreshRaw();
            if(sheets.Length==0)status.Text="シートがありません。";else if(Current()<0)status.Text="補助・非表示シートのみです。詳細設定から表示してください。";else Analyze();
        }
        void File()
        {
            var picker=new OpenFileDialog{Title="名列ファイル",Filter="Excel・CSV・TSV (*.xlsx;*.xlsm;*.csv;*.tsv)|*.xlsx;*.xlsm;*.csv;*.tsv|すべてのファイル (*.*)|*.*"};
            if(picker.ShowDialog(w)!=true)return;
            try{Load(GenericRoster.ReadFile(picker.FileName,encoding.SelectedIndex==1?GenericRoster.Cp932():null,isolateSheets:true));}
            catch(DecoderFallbackException){status.Text="文字コードが一致しません。詳細設定でCP932を選んで開き直してください。";}
            catch(InvalidDataException ex){status.Text=ex.Message+" 以前のプレビューは変更していません。";}
            catch(IOException){status.Text="ファイルを開けません。Excelを閉じるか、ローカルにコピーして再試行してください。";}
            catch{status.Text="読み取れません。形式・暗号化・ファイルの破損を確認してください。";}
        }
        var pasted=new TextBox{AcceptsReturn=true,AcceptsTab=true,Height=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var pastePanel=new StackPanel();Add(pastePanel,Text("OSのクリップボード履歴や同期設定にもご注意ください。",12,false,Muted),pasted,Btn("貼り付け内容を解析",()=>{try{Load(new[]{GenericRoster.ReadDelimited(pasted.Text,'\t')});pasted.Clear();}catch{status.Text="貼り付け内容を解析できません。";}}));
        var bar=new WrapPanel();Add(bar,Btn("ファイルを開く",File),Text("学年"),grade,Text("組"),cls);
        var advanced=new StackPanel();Add(advanced,showHidden,Text("CSV文字コード"),encoding,new Expander{Header="貼り付け",Content=pastePanel});
        Add(top,bar,new Expander{Header="詳細設定",Content=advanced},status);
        sheet.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;var fallback=choices.GetValueOrDefault(Current());grade.SelectedValue=fallback.Grade??"";ClassChoices(fallback.Grade??"",fallback.Class??"");setting=false;RefreshRaw();Analyze(false);};
        grade.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;string g=grade.SelectedValue as string??"";ClassChoices(g);choices[Current()]=(g,"");setting=false;Analyze();};
        cls.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;choices[Current()]=(grade.SelectedValue as string??"",cls.SelectedValue as string??"");Analyze();};
        void EditRegions(bool fromSelection=false)
        {
            int i=Current();if(i<0)return;var current=sheets[i];if(current.ReadError!=null)return;var list=(included.Contains(i)?regions.GetValueOrDefault(i)??GenericRoster.Detect(current):Array.Empty<RosterRegion>()).ToList();
            var editor=Dialog("取り込み領域・列対応",900,740);editor.Owner=w;
            var p=new StackPanel{Margin=new Thickness(12)};var regionSelect=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Index"};
            var h=new TextBox{Text="1"};var first=new TextBox{Text="2"};var last=new TextBox{Text=(current.Cells.Select(c=>c.Row).DefaultIfEmpty(2).Max()).ToString()};
            var left=new TextBox{Text="A"};var right=new TextBox{Text=LessonReports.ExcelColumn(current.Cells.Select(c=>c.Column).DefaultIfEmpty(1).Max())};
            var mapPanel=new WrapPanel();var advancedRoles=new WrapPanel();var map=new Dictionary<string,ComboBox>();var note=Text("",12,false,Muted);note.TextWrapping=TextWrapping.Wrap;
            var extraName=new TextBox{MinWidth=100};var extraColumn=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=100};
            var extras=new Dictionary<string,int>();var extraList=Text("",12,false,Muted);
            var rg=new ComboBox{ItemsSource=new[]{new Choice("","シート設定を使用")}.Concat(source.Grades.Select(g=>new Choice(g.Id,g.Name))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=0,MinWidth=150};
            var rc=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=150};
            void RegionClasses(string? selected=null){rc.ItemsSource=new[]{new Choice("","組の補完なし")}.Concat(source.Classes.Where(c=>c.GradeId==(rg.SelectedValue as string)).Select(c=>new Choice(c.Id,c.Name))).ToArray();rc.SelectedValue=selected??"";if(rc.SelectedIndex<0)rc.SelectedIndex=0;}
            rg.SelectionChanged+=(_,_)=>RegionClasses();RegionClasses();
            Choice[] Columns()
            {
                int header=int.TryParse(h.Text,out int n)?n:0;
                var headers=current.Cells.Where(x=>x.Row==header).ToDictionary(x=>x.Column,x=>x.Value);
                return new[]{new Choice("","指定なし")}.Concat(current.Cells.Select(c=>c.Column).Distinct().Order().Select(c=>new Choice(c.ToString(),LessonReports.ExcelColumn(c)+" "+headers.GetValueOrDefault(c,"")))).ToArray();
            }
            void BuildRoles(Dictionary<string,int>? values=null)
            {
                var old=values??map.Where(x=>x.Value.SelectedValue is string id&&int.TryParse(id,out _)).ToDictionary(x=>x.Key,x=>int.Parse((string)x.Value.SelectedValue));
                map.Clear();mapPanel.Children.Clear();advancedRoles.Children.Clear();var cols=Columns();
                foreach(var (key,label) in new[]{("grade-number","学年番号"),("grade-name","学年名"),("class-number","組番号"),("class-name","組名"),("number","出席番号"),("name","氏名"),("surname","姓"),("given","名"),("reading","読み"),("surname-kana","姓カナ"),("given-kana","名カナ"),("student-code","学籍番号")})
                {
                    var cb=new ComboBox{ItemsSource=cols,DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=155,SelectedValue=old.TryGetValue(key,out int col)?col.ToString():""};
                    var panel=new StackPanel{Margin=new Thickness(3)};Add(panel,Text(label,12),cb);if(key is "number" or "name" or "reading" or "grade-name" or "class-name" or "student-code")mapPanel.Children.Add(panel);else advancedRoles.Children.Add(panel);map[key]=cb;
                }
                extraColumn.ItemsSource=cols;extraColumn.SelectedIndex=0;
            }
            void RefreshExtra()=>extraList.Text=string.Join(" / ",extras.Select(x=>x.Key[6..]+"="+LessonReports.ExcelColumn(x.Value)));
            void LoadRow(int index)
            {
                if(index<0||index>=list.Count){extras.Clear();RefreshExtra();BuildRoles(new());rg.SelectedIndex=0;RegionClasses();return;}
                var r=list[index];h.Text=r.Header.ToString();first.Text=r.FirstRow.ToString();last.Text=r.LastRow.ToString();left.Text=LessonReports.ExcelColumn(r.FirstColumn);right.Text=LessonReports.ExcelColumn(r.LastColumn);
                extras=r.Roles.Where(x=>x.Key.StartsWith("extra:",StringComparison.Ordinal)).ToDictionary(x=>x.Key,x=>x.Value);RefreshExtra();BuildRoles(r.Roles);rg.SelectedValue=r.GradeId??"";if(rg.SelectedIndex<0)rg.SelectedIndex=0;RegionClasses(r.ClassId);
            }
            void RefreshList(int selection){regionSelect.ItemsSource=list.Select((r,n)=>new GenericSheetOption(n,$"{n+1}: {r.FirstRow}–{r.LastRow}行 {LessonReports.ExcelColumn(r.FirstColumn)}:{LessonReports.ExcelColumn(r.LastColumn)}")).ToArray();regionSelect.SelectedIndex=selection;}
            regionSelect.SelectionChanged+=(_,_)=>LoadRow(regionSelect.SelectedIndex);
            RosterRegion ReadRegion()
            {
                var roles=map.Where(x=>x.Value.SelectedValue is string s&&int.TryParse(s,out _)).ToDictionary(x=>x.Key,x=>int.Parse((string)x.Value.SelectedValue));
                foreach(var x in extras)roles.Add(x.Key,x.Value);
                return new(int.Parse(h.Text),int.Parse(first.Text),int.Parse(last.Text),GenericRoster.ColumnNumber(left.Text.Trim().ToUpperInvariant()),GenericRoster.ColumnNumber(right.Text.Trim().ToUpperInvariant()),roles,rg.SelectedValue is string g&&g!=""?g:null,rc.SelectedValue is string c&&c!=""?c:null);
            }
            void Validate(List<RosterRegion> candidate){var fallback=choices.GetValueOrDefault(i);GenericRoster.Analyze(source,current,candidate,fallback.Grade,fallback.Class);}
            void Change(bool add)
            {
                try{var candidate=list.ToList();int n=regionSelect.SelectedIndex;if(add)candidate.Add(ReadRegion());else if(n>=0)candidate[n]=ReadRegion();else return;Validate(candidate);list=candidate;RefreshList(add?list.Count-1:n);note.Text="領域を設定しました。";}catch{note.Text="範囲・必須列・領域重複を確認してください。";}
            }
            Add(p,Text(fromSelection?"選択範囲の列対応":"登録済み範囲の管理",20,true));if(!fromSelection)p.Children.Add(regionSelect);
            var range=new WrapPanel();foreach(var (label,control) in new[]{("見出し行（なし=0）",h),("開始行",first),("終了行",last),("開始列",left),("終了列",right)}){var field=new StackPanel{Margin=new Thickness(3)};control.MinWidth=80;Add(field,Text(label,12),control);range.Children.Add(field);}
            var affiliation=new WrapPanel();Add(affiliation,Text("この領域の不足学年"),rg,Text("不足組"),rc);Add(p,range,affiliation,mapPanel);var detailRoles=new StackPanel();Add(detailRoles,Btn("見出しの列名を更新",()=>BuildRoles()),advancedRoles,Text("任意備考（必要な列のみ）",13,true));
            var extraBar=new WrapPanel();Add(extraBar,Text("項目名"),extraName,extraColumn,Btn("備考列を追加",()=>{string name=extraName.Text.Trim();if(name==""||name.Length>100||extraColumn.SelectedValue is not string v||!int.TryParse(v,out int col))return;extras["extra:"+name]=col;RefreshExtra();}),Btn("備考指定を全解除",()=>{extras.Clear();RefreshExtra();}));Add(detailRoles,extraBar,extraList);p.Children.Add(new Expander{Header="詳細な列対応・備考",Content=detailRoles});
            var actions=new WrapPanel();
            if(!fromSelection)Add(actions,Btn("選択範囲を削除",()=>{int n=regionSelect.SelectedIndex;if(n>=0){list.RemoveAt(n);RefreshList(Math.Min(n,list.Count-1));}}));
            bool regionApplied=false;
            void ApplyRegion()
            {
                try{var candidate=list.ToList();if(fromSelection)candidate.Add(ReadRegion());else if(regionSelect.SelectedIndex>=0)candidate[regionSelect.SelectedIndex]=ReadRegion();Validate(candidate);regions[i]=candidate.ToArray();included.Add(i);regionApplied=true;editor.Close();Analyze();}
                catch(InvalidDataException ex){note.Text=ex.Message;}catch{note.Text="領域・列対応を確認してください。";}
            }
            Add(actions,Btn(fromSelection?"範囲を追加":"適用",ApplyRegion),Btn("取消",editor.Close));Add(p,actions,note);
            RefreshList(fromSelection?-1:list.Count>0?0:-1);
            if(fromSelection)
            {
                var r=raw.Range;h.Text=r.Top.ToString();first.Text=Math.Min(r.Top+1,r.Bottom).ToString();last.Text=r.Bottom.ToString();left.Text=LessonReports.ExcelColumn(r.Left);right.Text=LessonReports.ExcelColumn(r.Right);
                BuildRoles(GenericRoster.HeaderRoles(current,r.Top,r.Left,r.Right));
                var fallback=choices.GetValueOrDefault(i);rg.SelectedValue=fallback.Grade??"";RegionClasses(fallback.Class);
            }
            else if(list.Count==0)BuildRoles(new());
            editor.Content=PageScroll(p);
            if(smoke&&fromSelection)
                editor.Loaded+=(_,_)=>editor.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{ApplyRegion();if(!regionApplied)editor.Close();}));
            editor.ShowDialog();
            if(smoke&&fromSelection&&!regionApplied)throw new InvalidOperationException("selected range editor: "+note.Text);
        }
        var manualBar=new WrapPanel();Add(manualBar,Btn("範囲を追加",()=>EditRegions(true)),Btn("自動判別",()=>{if(Current()>=0&&sheets[Current()].ReadError==null){regions.Remove(Current());included.Add(Current());Analyze();}}),Btn("範囲・列設定",()=>EditRegions()));
        var other=new StackPanel();Add(other,Btn("行列を転置／元に戻す",()=>{try{int i=Current();if(i<0||sheets[i].ReadError!=null)return;sheets[i]=GenericRoster.Transpose(sheets[i]);regions.Remove(i);included.Remove(i);RefreshRaw();Analyze();}catch{status.Text="転置できません。行列の上限を確認してください。";}}),Btn("このシートの取り込みを解除",()=>{if(Current()>=0){included.Remove(Current());regions.Remove(Current());Analyze();}}));advanced.Children.Add(other);top.Children.Add(manualBar);
        var dateStart=new DatePicker{SelectedDate=existing.Any(s=>s.Year==source.YearFrom)?DateTime.Today.Date:SchoolData.ParseDate(source.YearFrom)};
        if(dateStart.SelectedDate<SchoolData.ParseDate(source.YearFrom))dateStart.SelectedDate=SchoolData.ParseDate(source.YearFrom);
        if(dateStart.SelectedDate>SchoolData.ParseDate(source.YearTo))dateStart.SelectedDate=SchoolData.ParseDate(source.YearTo);
        void Decide(string decision)
        {
            var selected=grid.SelectedItems.Cast<GenericDisplay>().Select(x=>x.Candidate).ToArray();
            if(decision=="adopt"&&selected.Any(r=>r.Status!="candidate")){status.Text="要確認・領域外の行は列・所属を調整してから採用してください。";return;}
            foreach(var r in selected.Where(r=>r.Status is not ("header" or "blank")))decisions[Key(r)]=decision;
            Analyze(false);
        }
        void EditRow()
        {
            if(grid.SelectedItems.Count!=1||grid.SelectedItem is not GenericDisplay selected||selected.Candidate.Status is "header" or "blank")return;
            var row=selected.Candidate;var editor=Dialog("選択行の所属・氏名・番号を確認",610,650);editor.Owner=w;
            var p=new StackPanel{Margin=new Thickness(14)};
            Add(p,Text("元セルから必要な情報を確認・入力",19,true),Text(string.Join(" / ",row.Raw.Select(c=>LessonReports.ExcelColumn(c.Column)+":"+c.Value)),12,false,Muted),Text("非表示・数式・欄外の値は手動確認が必要です。原本を修正せず、ここで登録値を明示します。",12,false,Muted));
            var g=new ComboBox{ItemsSource=source.Grades.Select(x=>new Choice(x.Id,x.Name)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=row.GradeId};
            var c=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id"};
            void Classes(){c.ItemsSource=source.Classes.Where(x=>x.GradeId==(g.SelectedValue as string)).Select(x=>new Choice(x.Id,x.Name)).ToArray();c.SelectedValue=row.ClassId;if(c.SelectedIndex<0&&c.Items.Count==1)c.SelectedIndex=0;}
            g.SelectionChanged+=(_,_)=>Classes();Classes();
            var number=new TextBox{Text=row.Number?.ToString()??""};var name=new TextBox{Text=row.Name};var reading=new TextBox{Text=row.Reading};var code=new TextBox{Text=row.StudentCode};
            Field(p,"学年",g);Field(p,"組",c);Field(p,"出席番号",number);Field(p,"氏名",name);Field(p,"フリガナ（任意）",reading);Field(p,"学籍番号（任意）",code);
            var confirm=new CheckBox{Content="元セル・所属・入力値を確認しました"};var note=Text("",12,false,Muted);p.Children.Add(confirm);
            Add(p,Btn("採用候補にする",()=>{
                if(confirm.IsChecked!=true||g.SelectedValue is not string gid||c.SelectedValue is not string cid||!int.TryParse(RosterImport.NormalizeCode(number.Text),out int n)||n is <1 or >9999||string.IsNullOrWhiteSpace(name.Text)||name.Text.Length>100||reading.Text.Length>200||code.Text.Length>80){note.Text="所属・必須項目・確認チェックを確認してください。";return;}
                var revised=row with{GradeId=gid,ClassId=cid,Number=n,Name=name.Text,Reading=reading.Text,StudentCode=code.Text,SurnameKana=reading.Text==row.Reading?row.SurnameKana:"",GivenKana=reading.Text==row.Reading?row.GivenKana:"",Status="candidate",Reason="手動確認済み"};
                overrides[Key(row)]=revised;decisions.Remove(Key(row));editor.Close();Analyze(false);
            }),Btn("取消",editor.Close),note);editor.Content=PageScroll(p);editor.ShowDialog();
        }
        void Master()
        {
            var before=System.Text.Json.JsonSerializer.Serialize(data);
            SchoolMasterSettings(w);
            if(before==System.Text.Json.JsonSerializer.Serialize(data))return;
            source=data.Clone();sourceGeneration=System.Text.Json.JsonSerializer.Serialize(source);
            setting=true;grade.ItemsSource=new[]{new Choice("","学年の補完なし")}.Concat(source.Grades.Select(g=>new Choice(g.Id,g.Name))).ToArray();
            var fallback=choices.GetValueOrDefault(Current());grade.SelectedValue=fallback.Grade??"";if(grade.SelectedIndex<0)grade.SelectedIndex=0;ClassChoices(grade.SelectedValue as string??"",fallback.Class??"");setting=false;
            Analyze();status.Text+=" / マスタ設定は先に保存されます。名列を取消しても設定は残ります。";
        }
        var decisionBar=new WrapPanel();
        Add(decisionBar,Btn("選択行を手動修正",EditRow),Btn("学年・組を設定",Master),Btn("選択行を採用",()=>Decide("adopt")),Btn("選択行を保留",()=>Decide("hold")),Btn("選択行を除外",()=>Decide("exclude")),Btn("未決定行をすべて保留",()=>{foreach(var r in analyzed.Where(r=>Decision(r)=="unresolved"))decisions[Key(r)]="hold";Analyze(false);}));
        grid.MouseDoubleClick+=(_,_)=>EditRow();
        advanced.Children.Add(new Expander{Header="行の確認・採否・学年組設定",Content=decisionBar});
        bool savedImport=false;
        void Apply()
        {
            try
            {
                if(analyzed.Length==0||dateStart.SelectedDate is not DateTime start)throw new InvalidDataException("解析と在籍開始日を確認してください。");
                if(System.Text.Json.JsonSerializer.Serialize(data)!=sourceGeneration||System.Text.Json.JsonSerializer.Serialize(ReadRoster())!=rosterGeneration)throw new InvalidDataException("編集中に設定または名列が変更されました。画面を開き直してください。");
                var plan=RosterCommit.Prepare(source,existing,analyzed.Select(r=>new RosterSelection(r,Decision(r))).ToArray(),SchoolData.Iso(start));
                var summary=$"追加 {plan.Added}人 / 既存 {plan.Existing}人 / 保留 {plan.Held}行 / 除外 {plan.Excluded}行\n担当授業のある組 {plan.LinkedClasses}組 / 名列のみ {plan.UnlinkedClasses}組\n既存の名列・出欠は削除しません。保留行は保存されません。";
                if(plan.Added==0){status.Text=summary;return;}
                if(!smoke&&MessageBox.Show(w,summary+"\n暗号化して登録しますか？","名列確定",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                SaveRoster(plan.Students);savedImport=true;w.Close();
            }
            catch(InvalidDataException ex){status.Text=ex.Message;}
            catch{status.Text="登録に失敗しました。名列ファイルと設定を確認してください。";}
        }
        var saveBar=new WrapPanel();Add(saveBar,Text("在籍開始日"),dateStart,Btn("登録",Apply),Btn("閉じる",w.Close));bottom.Children.Add(saveBar);
        w.Content=root;
        w.Closing+=(_,args)=>{if(!smoke&&analyzed.Length>0&&!savedImport&&MessageBox.Show(w,"この解析内容・保留行は保存されません。閉じますか？","未登録の名列",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)args.Cancel=true;};
        if(smoke)
        {
            Exception? failure=null;
            w.Loaded+=(_,_)=>w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                try
                {
                    Load(new[]{new RosterSheet("架空名列",new[]{new RosterCell(1,1,"架空欄外"),new RosterCell(4,2,"出席番号"),new RosterCell(4,3,"氏名"),new RosterCell(4,4,"フリガナ"),new RosterCell(5,2,"1"),new RosterCell(5,3,"架空取込甲"),new RosterCell(5,4,"カクウトリコミコウ"),new RosterCell(9,7,"架空欄外")}),new RosterSheet("SelectOption",new[]{new RosterCell(1,1,"架空補助")}),new RosterSheet("架空別シート",new[]{new RosterCell(12,5,"架空欄外")})});
                    raw.CheckCoordinateSelection();
                    if(sheet.Items.Count!=2||!raw.SelectAddress("A1:C2")||raw.Address!="A1:C2")throw new InvalidOperationException("sheet tabs/range");
                    showHidden.IsChecked=true;if(sheet.Items.Count!=3)throw new InvalidOperationException("helper tab available");showHidden.IsChecked=false;
                    sheet.SelectedIndex=1;if(raw.SheetName!="架空別シート"||!raw.SelectAddress("E12")||raw.SelectedValue!="架空欄外")throw new InvalidOperationException("sheet raw outside");
                    sheet.SelectedIndex=0;
                    grade.SelectedValue=source.Grades[0].Id;cls.SelectedValue=source.Classes[0].Id;
                    if(!raw.SelectAddress("B4:D5"))throw new InvalidOperationException("selected source range");
                    EditRegions(true);
                    if(analyzed.Count(x=>x.Status=="candidate")!=1||regions[0].Single().Header!=4||regions[0].Single().FirstColumn!=2||analyzed.Any(x=>x.Raw.Any(c=>c.Value=="架空欄外")))throw new InvalidOperationException("generic roster UI manual range candidate");
                    Apply();
                    if(!ReadRoster().Any(s=>s.Name=="架空取込甲"))throw new InvalidOperationException("generic roster UI save");
                }
                catch(Exception ex){failure=ex;w.Close();}
            }));
            w.ShowDialog();if(failure!=null)throw failure;
        }
        else w.ShowDialog();
        grid.ItemsSource=null;raw.LoadSheet(null);sheets=Array.Empty<RosterSheet>();pasted.Clear();detail.Text="";
    }
}
