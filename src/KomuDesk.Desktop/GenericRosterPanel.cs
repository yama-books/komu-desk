using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using Microsoft.Win32;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private sealed record GenericSheetOption(int Index,string Label);
    private sealed record GenericDisplay(RosterRowCandidate Candidate,string Position,string Grade,string Class,string Number,string Name,string Code,string Status,string Reason,string Decision);
    // Shared step header: a single visual hierarchy and button treatment for guided import flows.
    private sealed class ImportStep
    {
        internal readonly Border Card, Number;
        internal readonly TextBlock State, Digit, Help;
        private readonly string number;
        private readonly string accessibleTitle;
        internal readonly DockPanel Body=new();
        internal ImportStep(int number,string title,string help)
        {
            accessibleTitle=number+" "+title;this.number=number.ToString();
            Digit=Text(number.ToString(),15,true,White);Digit.TextAlignment=TextAlignment.Center;
            Number=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(14),Background=Ink,Child=Digit,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)};Digit.VerticalAlignment=VerticalAlignment.Center;
            State=Text("",12,true,Muted);State.Margin=new Thickness(12,0,0,0);State.VerticalAlignment=VerticalAlignment.Top;
            var header=new DockPanel{Margin=new Thickness(0,0,0,10)};
            DockPanel.SetDock(Number,Dock.Left);DockPanel.SetDock(State,Dock.Right);Add(header,Number,State);
            var labels=new StackPanel();labels.VerticalAlignment=VerticalAlignment.Center;Help=Text(help,12,false,Muted);State.Visibility=Visibility.Collapsed;Add(labels,Text(title,16,true),Help);labels.ToolTip=help;header.Children.Add(labels);
            var inner=new DockPanel();DockPanel.SetDock(header,Dock.Top);Add(inner,header,Body);
            Card=new Border{Background=White,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(14,12,14,12),Margin=new Thickness(0,0,0,8),Child=inner};
        }
        internal void SetState(string state,bool active,bool done)
        {
            // The number, the check mark and the dark frame show where you are; words are for screen readers.
            State.Text=state;Digit.Text=done?"✓":number;Help.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            AutomationProperties.SetName(Card,accessibleTitle+" "+state);
            Number.Background=active?Ink:Soft;Digit.Foreground=active?White:Ink;
            Card.BorderBrush=active?Ink:Line;Card.BorderThickness=new Thickness(active?1.5:1);
        }
    }
    private static Button ImportAction(string label,Action action,bool primary=true)
    {
        var b=WidgetButton(label,label,action);
        b.MinHeight=primary?42:30;b.MinWidth=primary?156:0;b.FontSize=primary?15:12;
        b.Padding=primary?new Thickness(18,9,18,9):new Thickness(9,4,9,4);
        b.Margin=new Thickness(0,0,8,0);b.FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal;
        b.Background=primary?Ink:White;b.Foreground=primary?White:Muted;b.BorderBrush=primary?Ink:Line;
        return b;
    }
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
        if(updateBusy||localGoogleBusy){MessageBox.Show(owner??Front(),"通信処理中です。終了後に名列を開いてください。");return;}
        bool previous=privateRosterOpen;privateRosterOpen=true;
        try{GenericRosterPreviewCore(owner);}catch{MessageBox.Show(owner??Front(),"名列を開けません。既存ファイルは上書きしていません。");}finally{privateRosterOpen=previous;}
    }
    private void GenericRosterPreviewCore(Window? owner,bool smoke=false)
    {
        var w=Dialog("名列取り込み",1240,840,false);if(owner!=null)w.Owner=owner;
        var source=data.Clone();var sourceGeneration=System.Text.Json.JsonSerializer.Serialize(source);
        var existing=ReadRoster();var rosterGeneration=System.Text.Json.JsonSerializer.Serialize(existing);
        var decisions=new Dictionary<(string,int,int,int),string>();var overrides=new Dictionary<(string,int,int,int),RosterRowCandidate>();RosterRowCandidate[] analyzed=Array.Empty<RosterRowCandidate>();
        (string,int,int,int) Key(RosterRowCandidate r)=>(r.Sheet,r.Row,r.FirstColumn,r.LastColumn);
        string Decision(RosterRowCandidate r){var v=decisions.GetValueOrDefault(Key(r),r.Status=="candidate"?"adopt":r.Status is "header" or "blank" or "outside"?"exclude":"unresolved");return v=="adopt"&&r.Status!="candidate"?"unresolved":v;}
        RosterSheet[] sheets=Array.Empty<RosterSheet>();
        var choices=new Dictionary<int,(string Grade,string Class)>();
        var encoding=new ComboBox{ItemsSource=new[]{"UTF-8 / BOM","CP932 (Shift_JIS)"},SelectedIndex=0,MinWidth=130};
        var regions=new Dictionary<int,RosterRegion[]>();
        var root=new DockPanel{Margin=new Thickness(18)};
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        top.Margin=new Thickness(0,0,0,10);Add(top,Text("名列取り込み",25,true),Text("3つの手順で登録できます。原本は変更せず、このPC内に暗号化保存します。",12,false,Muted));
        var status=Text("Excel・CSV・TSVを選択してください。",12,false,Muted);status.TextWrapping=TextWrapping.Wrap;
        var sheet=new TabControl{MinHeight=34,TabStripPlacement=Dock.Bottom,Padding=new Thickness(0)};
        var sheetIndices=new List<int>();
        var raw=new RosterSheetGrid();var rangeBox=new TextBox{Width=110,Margin=new Thickness(4,0,8,0)};
        var selectionInfo=Text("範囲を選択",12,false,Muted);
        raw.SelectionChanged+=()=>{rangeBox.Text=raw.Address;selectionInfo.Text=raw.SelectionSummary;};
        rangeBox.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){if(!raw.SelectAddress(rangeBox.Text))selectionInfo.Text="範囲を確認してください";e.Handled=true;}};
        var included=new HashSet<int>();
        
        var grade=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=140,ItemsSource=new[]{new Choice("","学年の補完なし")}.Concat(source.Grades.Select(g=>new Choice(g.Id,g.Name))).ToArray(),SelectedIndex=0};
        var cls=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=140};
        var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Extended;
        var sourceSheetColumn=Col("シート","Candidate.Sheet");grid.Columns.Add(sourceSheetColumn);
        foreach(var item in new[]{("ID","Code"),("学年","Grade"),("組","Class"),("番号","Number"),("氏名","Name"),("判定","Status"),("理由","Reason"),("採否","Decision"),("元位置","Position")})grid.Columns.Add(Col(item.Item1,item.Item2));
        var detail=Text("",12,false,Muted);detail.TextWrapping=TextWrapping.Wrap;
        grid.SelectionChanged+=(_,_)=>{detail.Text=grid.SelectedItem is GenericDisplay row?string.Join(" / ",row.Candidate.Raw.Select(c=>LessonReports.ExcelColumn(c.Column)+": "+c.Value+(c.OriginalRow.HasValue?" [元 "+LessonReports.ExcelColumn(c.OriginalColumn!.Value)+c.OriginalRow+"]":""))):"";};
        var bottom=new DockPanel{Margin=new Thickness(0,4,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var workspace=new Grid();workspace.RowDefinitions.Add(new(){Height=GridLength.Auto});workspace.RowDefinitions.Add(new(){Height=GridLength.Auto});workspace.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var step1=new ImportStep(1,"元データを読み込む","Excelで表をコピー（Ctrl+C）し、「Excelから貼り付け」を押すか、下の表をクリックして Ctrl+V。見出しはなくても構いません。");
        var step2=new ImportStep(2,"列を対応させる","自動判別したID・氏名などの列を確認します。");
        var step3=new ImportStep(3,"読み込み結果を確認する","内容を確認して登録します。");
        workspace.Children.Add(step1.Card);Grid.SetRow(step2.Card,1);workspace.Children.Add(step2.Card);Grid.SetRow(step3.Card,2);workspace.Children.Add(step3.Card);
        var flowScroll=new ScrollViewer{Content=workspace,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
        root.Children.Add(flowScroll);
        double minFlowHeight=560;
        void FitFlow(){double height=Math.Max(minFlowHeight,flowScroll.ActualHeight);if(double.IsNaN(workspace.Height)||Math.Abs(workspace.Height-height)>0.5)workspace.Height=height;}
        flowScroll.SizeChanged+=(_,_)=>FitFlow();
        var sheetPane=new DockPanel{MinHeight=160};DockPanel.SetDock(sheet,Dock.Bottom);sheetPane.Children.Add(sheet);
        var rangeBar=new WrapPanel();Add(rangeBar,Text("範囲",12,false,Muted),rangeBox,selectionInfo);
        var rangeDetails=new Expander{Header="範囲を指定（任意）",Content=rangeBar,FontSize=12};DockPanel.SetDock(rangeDetails,Dock.Top);sheetPane.Children.Add(rangeDetails);sheetPane.Children.Add(raw);
        var stepTwo=new StackPanel{IsEnabled=false};step2.Body.Children.Add(stepTwo);
        var resultPane=new DockPanel();var resultHint=Text("列の対応を確定すると、ここに登録候補が表示されます。",12,false,Muted);resultHint.TextWrapping=TextWrapping.Wrap;
        DockPanel.SetDock(resultHint,Dock.Top);resultPane.Children.Add(resultHint);
        var resultFooter=new StackPanel{Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(resultFooter,Dock.Bottom);resultPane.Children.Add(resultFooter);
        resultPane.Children.Add(grid);step3.Body.Children.Add(resultPane);
        Button? openAction=null,pasteAction=null,mapAction=null,registerAction=null;
        void Emphasize(Button? button,bool primary)
        {if(button==null)return;button.Background=primary?Ink:White;button.Foreground=primary?White:Ink;button.BorderBrush=primary?Ink:Line;}
        void RefreshStages()
        {
            bool loaded=Current()>=0&&sheets[Current()].ReadError==null;
            bool mapped=loaded&&included.Contains(Current())&&regions.ContainsKey(Current());
            bool review=analyzed.Any(r=>r.Status is not ("header" or "blank"));
            int pending=analyzed.Count(r=>Decision(r)=="unresolved"),adopt=analyzed.Count(r=>Decision(r)=="adopt");
            step1.SetState(loaded?"読み込み済み":"最初にここから",!loaded,loaded);
            step2.SetState(mapped?"対応済み":loaded?"次の操作":"読み込み後",loaded&&!mapped,mapped);
            step3.SetState(review?(mapped?"確認・登録":"対応済みシートの確認"):"列の確定後",review&&mapped,false);
            stepTwo.IsEnabled=loaded;
            sheetPane.Visibility=Visibility.Visible;
            sheet.Visibility=Current()>=0?Visibility.Visible:Visibility.Collapsed;
            rangeDetails.Visibility=loaded?Visibility.Visible:Visibility.Collapsed;
            sourceSheetColumn.Visibility=sheetIndices.Count>1?Visibility.Visible:Visibility.Collapsed;
            grid.Visibility=review?Visibility.Visible:Visibility.Collapsed;
            resultFooter.Visibility=review?Visibility.Visible:Visibility.Collapsed;
            workspace.RowDefinitions[0].Height=new GridLength(review?2:1,GridUnitType.Star);
            workspace.RowDefinitions[2].Height=review?new GridLength(3,GridUnitType.Star):GridLength.Auto;
            minFlowHeight=review?760:560;FitFlow();
            resultHint.Text=review?$"対応済み {included.Count}シート / 採用 {adopt} 人 / 要確認 {pending} 行 / 保留 {analyzed.Count(r=>Decision(r)=="hold")} 行（全シートの結果）": "列の対応を確定すると、ここに登録候補が表示されます。";
            if(review&&(UnmappedCount()>0||UnreadableCount()>0))resultHint.Text+=$"\n未対応 {UnmappedCount()} / 読取不可 {UnreadableCount()} シートは登録されません。必要なシートは②で列を確定してください。";
            Emphasize(openAction,!loaded);Emphasize(pasteAction,!loaded);Emphasize(mapAction,loaded&&!mapped);Emphasize(registerAction,review&&pending==0&&adopt>0);
            if(registerAction!=null)registerAction.IsEnabled=review&&pending==0&&adopt>0;
        }
        int Current()=>sheet.SelectedIndex>=0&&sheet.SelectedIndex<sheetIndices.Count?sheetIndices[sheet.SelectedIndex]:-1;
        int UnmappedCount()=>sheetIndices.Count(i=>sheets[i].ReadError==null&&!included.Contains(i));
        int UnreadableCount()=>sheetIndices.Count(i=>sheets[i].ReadError!=null);
        bool setting=false;
        void ClassChoices(string g,string c="")
        {
            cls.ItemsSource=new[]{new Choice("","組の補完なし")}.Concat(source.Classes.Where(x=>x.GradeId==g).Select(x=>new Choice(x.Id,x.Name))).ToArray();
            cls.SelectedValue=c;if(cls.SelectedIndex<0)cls.SelectedIndex=0;
        }
        string Japanese(string s)=>s switch{"candidate"=>"採用候補","review"=>"要確認","outside"=>"領域外","blank"=>"空欄","header"=>"見出し",_=>s};
        string DecisionLabel(string s)=>s switch{"adopt"=>"採用","hold"=>"保留","exclude"=>"除外",_=>"未決定"};
        void Analyze(bool reset=true,string? changedSheet=null)
        {
            bool hadRowEdits=reset&&(changedSheet==null?decisions.Count>0||overrides.Count>0:decisions.Keys.Any(k=>k.Item1==changedSheet)||overrides.Keys.Any(k=>k.Item1==changedSheet));
            if(reset){if(changedSheet==null){decisions.Clear();overrides.Clear();}else{foreach(var k in decisions.Keys.Where(k=>k.Item1==changedSheet).ToArray())decisions.Remove(k);foreach(var k in overrides.Keys.Where(k=>k.Item1==changedSheet).ToArray())overrides.Remove(k);}analyzed=Array.Empty<RosterRowCandidate>();}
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
                grid.ItemsSource=all.Where(r=>r.Status is not ("header" or "blank")).Select(r=>new GenericDisplay(r,$"{r.Row}行 {LessonReports.ExcelColumn(r.FirstColumn)}:{LessonReports.ExcelColumn(r.LastColumn)}",source.Grades.Find(g=>g.Id==r.GradeId)?.Name??"",source.Classes.Find(c=>c.Id==r.ClassId)?.Name??"",r.Number?.ToString()??"",r.Name,r.StudentCode,Japanese(r.Status),r.Reason,DecisionLabel(Decision(r)))).ToArray();
                status.Text=all.Any(r=>Decision(r)=="unresolved")?"要確認の行は、列対応または個別修正・保留から確認してください。":"";
                raw.SetRegions(included.Contains(Current())?regions.GetValueOrDefault(Current())??GenericRoster.Detect(selected):Array.Empty<RosterRegion>());
                if(selected.ReadError!=null)status.Text=selected.ReadError;
                else if(!included.Contains(Current()))status.Text="元データを表示しました。②「列の対応を確認」で取り込み列を確定してください。";
                if(selected.Hidden||selected.HiddenRows?.Length>0||selected.HiddenColumns?.Length>0)status.Text+=" / 非表示要素あり";
                if(selected.Merges?.Length>0)status.Text+=" / 結合セルあり（値は自動補完しません）";
                if(selected.Transposed)status.Text+=" / 転置表示・元座標は選択行に表示";
                if(reset&&hadRowEdits)status.Text+=changedSheet==null?" / 行ごとの修正・採否は初期化されました。":" / 変更したシートの修正・採否だけを初期化しました。";
            }
            catch{analyzed=Array.Empty<RosterRowCandidate>();grid.ItemsSource=null;detail.Text="";status.Text="解析できません。範囲・列対応・ファイル形式を確認してください。";}
            finally{RefreshStages();}
        }
        void RebuildTabs(int prefer=-1)
        {
            sheet.Items.Clear();sheetIndices.Clear();
            for(int i=0;i<sheets.Length;i++){if(sheets[i].Hidden||sheets[i].Name.Equals("SelectOption",StringComparison.OrdinalIgnoreCase))continue;sheetIndices.Add(i);sheet.Items.Add(new TabItem{Header=sheets[i].Name+(sheets[i].Hidden?"（非表示）":"")+(sheets[i].ReadError!=null?" ⚠":"")});}
            sheet.SelectedIndex=sheetIndices.Contains(prefer)?sheetIndices.IndexOf(prefer):sheetIndices.Count>0?0:-1;
        }
        void RefreshRaw(){raw.LoadSheet(Current()>=0?sheets[Current()]:null);}
        bool Load(RosterSheet[] value)
        {
            if(value.Length==0||!value.Any(s=>s.ReadError==null&&s.Cells.Any(c=>!string.IsNullOrWhiteSpace(c.Value)||c.Invalid))){status.Text="読み込める表がありません。現在のプレビューは変更していません。";return false;}
            if(!smoke&&(included.Count>0||decisions.Count>0||overrides.Count>0)&&MessageBox.Show(w,"現在の列対応・採否を取り消して、新しい表を読み込みますか？","元データの入れ替え",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){status.Text="現在のプレビューを維持しました。";return false;}
            setting=true;sheets=value;choices.Clear();regions.Clear();grid.ItemsSource=null;detail.Text="";decisions.Clear();overrides.Clear();analyzed=Array.Empty<RosterRowCandidate>();
            included.Clear();RebuildTabs();grade.SelectedIndex=0;ClassChoices("");setting=false;
            RefreshRaw();stepTwo.IsEnabled=Current()>=0&&sheets[Current()].ReadError==null;
            if(sheets.Length==0)status.Text="シートがありません。";else if(Current()<0)status.Text="表示対象のシートがありません。Excelで表示シートを確認してください。";else Analyze();
            RefreshStages();return true;
        }
        void File()
        {
            var picker=new OpenFileDialog{Title="名列ファイル",Filter="Excel・CSV・TSV (*.xlsx;*.xlsm;*.csv;*.tsv)|*.xlsx;*.xlsm;*.csv;*.tsv|すべてのファイル (*.*)|*.*"};
            if(picker.ShowDialog(w)!=true)return;
            try{Load(GenericRoster.ReadFile(picker.FileName,encoding.SelectedIndex==1?GenericRoster.Cp932():null,isolateSheets:true,visibleOnly:true));}
            catch(DecoderFallbackException){status.Text="文字コードが一致しません。詳細設定でCP932を選んで開き直してください。";}
            catch(InvalidDataException ex){status.Text=ex.Message+" 以前のプレビューは変更していません。";}
            catch(IOException){status.Text="ファイルを開けません。Excelを閉じるか、ローカルにコピーして再試行してください。";}
            catch{status.Text="読み取れません。形式・暗号化・ファイルの破損を確認してください。";}
        }
        var pasted=new TextBox{AcceptsReturn=true,AcceptsTab=true,Height=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var pastePanel=new StackPanel();Add(pastePanel,Text("OSのクリップボード履歴や同期設定にもご注意ください。",12,false,Muted),pasted,Btn("貼り付け内容を解析",()=>{try{if(Load(new[]{GenericRoster.ReadDelimited(pasted.Text,'\t')}))pasted.Clear();}catch{status.Text="貼り付け内容を解析できません。";}}));
        void Paste()
        {
            try
            {
                if(!Clipboard.ContainsText(TextDataFormat.UnicodeText)){status.Text="Excelで表を選び、Ctrl+C でコピーしてから「Excelから貼り付け」を押してください。";return;}
                var value=Clipboard.GetText(TextDataFormat.UnicodeText);
                if(string.IsNullOrWhiteSpace(value)){status.Text="貼り付ける表がありません。";return;}
                Load(new[]{GenericRoster.ReadDelimited(value,'\t') with{Name="貼り付けた表"}});
            }
            catch{status.Text="貼り付けられません。Excelで表を選択してコピーし直してください。";}
        }
        raw.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.V&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){Paste();e.Handled=true;}};
        var bar=new WrapPanel{Margin=new Thickness(0,0,0,8)};openAction=ImportAction("ファイルを開く",File);pasteAction=ImportAction("Excelから貼り付け",Paste);Add(bar,openAction,pasteAction);
        var advanced=new StackPanel();var fallbackBar=new WrapPanel();Add(fallbackBar,Text("不足する学年"),grade,Text("不足する組"),cls);
        Add(advanced,fallbackBar,Text("CSV文字コード"),encoding,new Expander{Header="テキストから貼り付け",Content=pastePanel});
        var sourceTools=new StackPanel();Add(sourceTools,bar,new Expander{Header="読み込みの詳細設定（任意）",Content=new ScrollViewer{Content=advanced,MaxHeight=145,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},FontSize=12,Margin=new Thickness(0,0,0,6)});DockPanel.SetDock(sourceTools,Dock.Top);Add(step1.Body,sourceTools,sheetPane);
        var closeButton=ImportAction("閉じる",w.Close,false);DockPanel.SetDock(closeButton,Dock.Right);Add(bottom,closeButton,status);
        sheet.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;var fallback=choices.GetValueOrDefault(Current());grade.SelectedValue=fallback.Grade??"";ClassChoices(fallback.Grade??"",fallback.Class??"");setting=false;RefreshRaw();stepTwo.IsEnabled=sheets[Current()].ReadError==null;Analyze(false);};
        grade.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;string g=grade.SelectedValue as string??"";ClassChoices(g);choices[Current()]=(g,"");setting=false;Analyze(changedSheet:sheets[Current()].Name);};
        cls.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;choices[Current()]=(grade.SelectedValue as string??"",cls.SelectedValue as string??"");Analyze(changedSheet:sheets[Current()].Name);};
        void EditRegions(bool fromSelection=false,bool testMulti=false)
        {
            int i=Current();if(i<0)return;var current=sheets[i];if(current.ReadError!=null)return;var list=(included.Contains(i)?regions.GetValueOrDefault(i)??GenericRoster.Detect(current):fromSelection?Array.Empty<RosterRegion>():GenericRoster.Propose(current)).ToList();
            // An unrecognized table still receives a visible, editable range proposal; never register without confirmation.
            if(!fromSelection&&list.Count==0&&current.Cells.Length>0)
            {
                var nonempty=current.Cells.Where(c=>!string.IsNullOrWhiteSpace(c.Value)||c.Invalid).ToArray();
                if(nonempty.Length==0)return;
                int firstRow=nonempty.Min(c=>c.Row),lastRow=nonempty.Max(c=>c.Row),leftCol=nonempty.Min(c=>c.Column),rightCol=nonempty.Max(c=>c.Column);
                var proposed=GenericRoster.HeaderRoles(current,firstRow,leftCol,rightCol);
                int header=proposed.Count>0&&lastRow>firstRow?firstRow:0;
                list.Add(new(header,header==0?firstRow:firstRow+1,lastRow,leftCol,rightCol,proposed));
            }
            var editor=Dialog("② 列の対応を確認",900,740,false);editor.Owner=w;
            var p=new StackPanel{Margin=new Thickness(12)};var regionSelect=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Index"};
            var h=new TextBox{Text="1"};var first=new TextBox{Text="2"};var last=new TextBox{Text=(current.Cells.Select(c=>c.Row).DefaultIfEmpty(2).Max()).ToString()};
            var left=new TextBox{Text="A"};var right=new TextBox{Text=LessonReports.ExcelColumn(current.Cells.Select(c=>c.Column).DefaultIfEmpty(1).Max())};
            var mapPanel=new WrapPanel{Margin=new Thickness(0,6,0,8)};var advancedRoles=new WrapPanel();var map=new Dictionary<string,ComboBox>();var note=Text("",12,false,Muted);note.TextWrapping=TextWrapping.Wrap;
            var extraName=new TextBox{MinWidth=100};var extraColumn=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=100};
            var extras=new Dictionary<string,int>();var extraList=Text("",12,false,Muted);
            var rg=new ComboBox{ItemsSource=new[]{new Choice("","学年の補完なし／シート設定")}.Concat(source.Grades.Select(g=>new Choice(g.Id,g.Name))).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedIndex=0,MinWidth=150};
            var rc=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=150};
            void RegionClasses(string? selected=null){rc.ItemsSource=new[]{new Choice("","組の補完なし")}.Concat(source.Classes.Where(c=>c.GradeId==(rg.SelectedValue as string)).Select(c=>new Choice(c.Id,c.Name))).ToArray();rc.SelectedValue=selected??"";if(rc.SelectedIndex<0)rc.SelectedIndex=0;}
            rg.SelectionChanged+=(_,_)=>RegionClasses();RegionClasses();
            Choice[] Columns()
            {
                int header=Agenda.ReadNumber(h.Text)??0;
                var headers=current.Cells.Where(x=>x.Row==header).ToDictionary(x=>x.Column,x=>x.Value);
                if(header==0){int firstData=Agenda.ReadNumber(first.Text)??1;int sample=current.Cells.Where(x=>x.Row>=firstData&&!string.IsNullOrWhiteSpace(x.Value)).Select(x=>x.Row).DefaultIfEmpty(firstData).Min();headers=current.Cells.Where(x=>x.Row==sample).ToDictionary(x=>x.Column,x=>x.Value); }
                return new[]{new Choice("","指定なし")}.Concat(current.Cells.Select(c=>c.Column).Distinct().Order().Select(c=>new Choice(c.ToString(),LessonReports.ExcelColumn(c)+(header==0?" 例: ":" ")+headers.GetValueOrDefault(c,"")))).ToArray();
            }
            void BuildRoles(Dictionary<string,int>? values=null)
            {
                var old=values??map.Where(x=>x.Value.SelectedValue is string id&&int.TryParse(id,out _)).ToDictionary(x=>x.Key,x=>int.Parse((string)x.Value.SelectedValue));
                map.Clear();mapPanel.Children.Clear();advancedRoles.Children.Clear();var cols=Columns();
                foreach(var (key,label) in new[]{("student-code","ID・学籍番号"),("grade-number","学年番号"),("grade-name","学年名"),("class-number","組番号"),("class-name","組名"),("number","出席番号"),("name","氏名"),("surname","姓"),("given","名"),("reading","読み"),("surname-kana","姓カナ"),("given-kana","名カナ")})
                {
                    var cb=new ComboBox{ItemsSource=cols,DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=155,SelectedValue=old.TryGetValue(key,out int col)?col.ToString():""};
                    var panel=new DockPanel{Width=370,Margin=new Thickness(0,4,12,4)};var fieldLabel=Text(label,13,true);fieldLabel.Width=110;DockPanel.SetDock(fieldLabel,Dock.Left);cb.MinHeight=38;AutomationProperties.SetName(cb,label);Add(panel,fieldLabel,cb);if(key is "number" or "name" or "reading" or "grade-name" or "class-name" or "student-code"||old.ContainsKey(key))mapPanel.Children.Add(panel);else advancedRoles.Children.Add(panel);map[key]=cb;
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
            bool changingRegion=false;int editingRegion=-1;
            void RefreshList(int selection){changingRegion=true;regionSelect.ItemsSource=list.Select((r,n)=>new GenericSheetOption(n,$"{n+1}: {r.FirstRow}–{r.LastRow}行 {LessonReports.ExcelColumn(r.FirstColumn)}:{LessonReports.ExcelColumn(r.LastColumn)}")).ToArray();regionSelect.SelectedIndex=selection;editingRegion=selection;changingRegion=false;LoadRow(selection);}
            regionSelect.SelectionChanged+=(_,_)=>{if(changingRegion)return;int target=regionSelect.SelectedIndex;if(target<0||target==editingRegion)return;try{if(editingRegion>=0&&editingRegion<list.Count){var revised=ReadRegion();Validate(new(){revised});list[editingRegion]=revised;}RefreshList(target);note.Text="前の範囲の設定を保持しました。最後に列の対応を確定してください。";}catch{changingRegion=true;regionSelect.SelectedIndex=editingRegion;changingRegion=false;note.Text="現在の範囲の列・行を確認してから切り替えてください。";}};
            RosterRegion ReadRegion()
            {
                var roles=map.Where(x=>x.Value.SelectedValue is string s&&int.TryParse(s,out _)).ToDictionary(x=>x.Key,x=>int.Parse((string)x.Value.SelectedValue));
                foreach(var x in extras)roles.Add(x.Key,x.Value);
                int l=GenericRoster.ColumnNumber(left.Text.Trim().ToUpperInvariant()),r=GenericRoster.ColumnNumber(right.Text.Trim().ToUpperInvariant());
                // Explicit selection of a column in a single ordinary sheet expands the proposal.
                // A manually selected region or multiple regions retain strict bounds.
                if(!fromSelection&&list.Count==1&&roles.Count>0){l=Math.Min(l,roles.Values.Min());r=Math.Max(r,roles.Values.Max());}
                static int Line(TextBox box)=>Agenda.ReadNumber(box.Text)??throw new InvalidDataException("見出し行・開始行・終了行は数字で入力してください。");
                return new(Line(h),Line(first),Line(last),l,r,roles,rg.SelectedValue is string g&&g!=""?g:null,rc.SelectedValue is string c&&c!=""?c:null);
            }
            void Validate(List<RosterRegion> candidate){var fallback=choices.GetValueOrDefault(i);GenericRoster.Analyze(source,current,candidate,fallback.Grade,fallback.Class);}
            void Change(bool add)
            {
                try{var candidate=list.ToList();int n=regionSelect.SelectedIndex;if(add)candidate.Add(ReadRegion());else if(n>=0)candidate[n]=ReadRegion();else return;Validate(candidate);list=candidate;RefreshList(add?list.Count-1:n);note.Text="領域を設定しました。";}catch{note.Text="範囲・必須列・領域重複を確認してください。";}
            }
            Add(p,Text("2  列の対応を確認",24,true),Text("左の項目に対し、右で元データの列を選びます。見出しがない表は詳細設定の見出し行を0にします。IDは出席番号とは別です。",13,false,Muted));if(!fromSelection&&list.Count>1)Add(p,Text("範囲を切り替えると、その範囲の入力を保持します。最後にまとめて確定します。",12,false,Muted),regionSelect);
            var range=new WrapPanel();foreach(var (label,control) in new[]{("見出し行（なし=0）",h),("開始行",first),("終了行",last),("開始列",left),("終了列",right)}){var field=new StackPanel{Margin=new Thickness(3)};control.MinWidth=80;Add(field,Text(label,12),control);range.Children.Add(field);}
            var affiliation=new WrapPanel();Add(affiliation,Text("学年"),rg,Text("組"),rc);Add(p,mapPanel);var detailRoles=new StackPanel();Add(p,Text("表に学年・組の列がない場合は、ここで指定してください。",12,false,Muted),affiliation);Add(detailRoles,range,Btn("見出しの列名を更新",()=>BuildRoles()),advancedRoles,Text("任意備考（必要な列のみ）",13,true));
            var extraBar=new WrapPanel();Add(extraBar,Text("項目名"),extraName,extraColumn,Btn("備考列を追加",()=>{string name=extraName.Text.Trim();if(name==""||name.Length>100||extraColumn.SelectedValue is not string v||!int.TryParse(v,out int col))return;extras["extra:"+name]=col;RefreshExtra();}),Btn("備考指定を全解除",()=>{extras.Clear();RefreshExtra();}));Add(detailRoles,extraBar,extraList);p.Children.Add(new Expander{Header="詳細な列対応・備考",Content=detailRoles});
            var actions=new WrapPanel();
            if(!fromSelection&&list.Count>1)Add(detailRoles,Btn("選択範囲を削除",()=>{int n=regionSelect.SelectedIndex;if(n>=0){list.RemoveAt(n);RefreshList(Math.Min(n,list.Count-1));}}));
            bool regionApplied=false;
            void ApplyRegion()
            {
                try{var candidate=list.ToList();if(fromSelection)candidate.Add(ReadRegion());else if(regionSelect.SelectedIndex>=0)candidate[regionSelect.SelectedIndex]=ReadRegion();Validate(candidate);regions[i]=candidate.ToArray();included.Add(i);regionApplied=true;editor.Close();Analyze(changedSheet:current.Name);}
                catch(InvalidDataException ex){note.Text=ex.Message;}catch{note.Text="領域・列対応を確認してください。";}
            }
            actions.Margin=new Thickness(0,16,0,0);Add(actions,ImportAction("列の対応を確定",ApplyRegion),ImportAction("戻る",editor.Close,false));Add(p,actions,note);
            RefreshList(fromSelection?-1:list.Count>0?0:-1);
            if(fromSelection)
            {
                var r=raw.Range;h.Text=r.Top.ToString();first.Text=Math.Min(r.Top+1,r.Bottom).ToString();last.Text=r.Bottom.ToString();left.Text=LessonReports.ExcelColumn(r.Left);right.Text=LessonReports.ExcelColumn(r.Right);
                var suggested=GenericRoster.HeaderRoles(current,r.Top,r.Left,r.Right);if(!suggested.ContainsKey("number")||!(suggested.ContainsKey("name")||suggested.ContainsKey("surname")&&suggested.ContainsKey("given"))){h.Text="0";first.Text=r.Top.ToString();suggested.Clear();}BuildRoles(suggested);
                var fallback=choices.GetValueOrDefault(i);rg.SelectedValue=fallback.Grade??"";RegionClasses(fallback.Class);
            }
            else if(list.Count==0)BuildRoles(new());
            editor.Content=PageScroll(p);
            if(smoke)
                editor.Loaded+=(_,_)=>editor.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{if(testMulti){try{if(list.Count!=2)throw new InvalidOperationException("expected two regions");rg.SelectedValue=source.Grades[0].Id;RegionClasses(source.Classes[0].Id);regionSelect.SelectedIndex=1;if(editingRegion!=1||list[0].GradeId!=source.Grades[0].Id||list[0].ClassId!=source.Classes[0].Id)throw new InvalidOperationException("first region draft lost");h.Text="invalid";regionSelect.SelectedIndex=0;if(editingRegion!=1||regionSelect.SelectedIndex!=1)throw new InvalidOperationException("invalid region switch");h.Text=list[1].Header.ToString();rg.SelectedValue=source.Grades[0].Id;RegionClasses(source.Classes[0].Id);regionSelect.SelectedIndex=0;if(editingRegion!=0||(string?)rc.SelectedValue!=source.Classes[0].Id)throw new InvalidOperationException("region draft roundtrip");}catch(Exception ex){note.Text=ex.Message;editor.Close();return;}}ApplyRegion();if(!regionApplied)editor.Close();}));
            editor.ShowDialog();
            if(smoke&&!regionApplied)throw new InvalidOperationException("selected range editor: "+note.Text);
        }
        var manualBar=new WrapPanel();mapAction=ImportAction("列の対応を確認",()=>EditRegions());Add(manualBar,mapAction,ImportAction("選択範囲のみ（任意）",()=>EditRegions(true),false));Add(stepTwo,manualBar);
        var other=new StackPanel();Add(other,Btn("行列を転置／元に戻す",()=>{try{int i=Current();if(i<0||sheets[i].ReadError!=null)return;sheets[i]=GenericRoster.Transpose(sheets[i]);regions.Remove(i);included.Remove(i);RefreshRaw();Analyze(changedSheet:sheets[i].Name);}catch{status.Text="転置できません。行列の上限を確認してください。";}}),Btn("このシートの取り込みを解除",()=>{if(Current()>=0){included.Remove(Current());regions.Remove(Current());Analyze(changedSheet:sheets[Current()].Name);}}));advanced.Children.Add(other);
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
            Add(p,Text("元セルから必要な情報を確認・入力",19,true),Text(string.Join(" / ",row.Raw.Select(c=>LessonReports.ExcelColumn(c.Column)+":"+c.Value)),12,false,Muted),Text("表示値のエラー・未計算・欄外の値は手動確認が必要です。原本を修正せず、ここで登録値を明示します。",12,false,Muted));
            var g=new ComboBox{ItemsSource=source.Grades.Select(x=>new Choice(x.Id,x.Name)).ToArray(),DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=row.GradeId};
            var c=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id"};
            void Classes(){c.ItemsSource=source.Classes.Where(x=>x.GradeId==(g.SelectedValue as string)).Select(x=>new Choice(x.Id,x.Name)).ToArray();c.SelectedValue=row.ClassId;if(c.SelectedIndex<0&&c.Items.Count==1)c.SelectedIndex=0;}
            g.SelectionChanged+=(_,_)=>Classes();Classes();
            var number=new TextBox{Text=row.Number?.ToString()??""};var name=new TextBox{Text=row.Name};var reading=new TextBox{Text=row.Reading};var code=new TextBox{Text=row.StudentCode};
            Field(p,"学年",g);Field(p,"組",c);Field(p,"出席番号",number);Field(p,"氏名",name);Field(p,"フリガナ（任意）",reading);Field(p,"学籍番号（任意）",code);
            var confirm=new CheckBox{Content="元セル・所属・入力値を確認しました"};var note=Text("",12,false,Muted);p.Children.Add(confirm);
            var done=ProtectFields(editor);
            void Accept(){
                if(confirm.IsChecked!=true||g.SelectedValue is not string gid||c.SelectedValue is not string cid||!int.TryParse(RosterImport.NormalizeCode(number.Text),out int n)||n is <1 or >9999||string.IsNullOrWhiteSpace(name.Text)||name.Text.Length>100||reading.Text.Length>200||code.Text.Length>80){note.Text="所属・必須項目・確認チェックを確認してください。";return;}
                var revised=row with{GradeId=gid,ClassId=cid,Number=n,Name=name.Text,Reading=reading.Text,StudentCode=code.Text,SurnameKana=reading.Text==row.Reading?row.SurnameKana:"",GivenKana=reading.Text==row.Reading?row.GivenKana:"",Status="candidate",Reason="手動確認済み"};
                overrides[Key(row)]=revised;decisions.Remove(Key(row));done();Analyze(false);
            }
            SubmitOnEnter(p,Accept);var actions=new WrapPanel();Add(actions,Primary("check","採用候補にする",Accept),Tool("close","キャンセル",editor.Close));Add(p,actions,note);editor.Content=PageScroll(p);editor.ShowDialog();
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
        grid.MouseDoubleClick+=(_,_)=>EditRow();grid.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;EditRow();}};
        var reviewTools=new Expander{Header="個別修正・保留・学年組設定（任意）",Content=new ScrollViewer{Content=decisionBar,MaxHeight=70,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},FontSize=12};
        var rowDetails=new Expander{Header="選択行の元セル（任意）",Content=new ScrollViewer{Content=detail,MaxHeight=64,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},FontSize=12};
        bool savedImport=false;
        void Apply()
        {
            try
            {
                if(analyzed.Length==0||dateStart.SelectedDate is not DateTime start)throw new InvalidDataException("解析と在籍開始日を確認してください。");
                if(System.Text.Json.JsonSerializer.Serialize(data)!=sourceGeneration||System.Text.Json.JsonSerializer.Serialize(ReadRoster())!=rosterGeneration)throw new InvalidDataException("編集中に設定または名列が変更されました。画面を開き直してください。");
                var plan=RosterCommit.Prepare(source,existing,analyzed.Select(r=>new RosterSelection(r,Decision(r))).ToArray(),SchoolData.Iso(start));
                var summary=$"追加 {plan.Added}人 / 既存 {plan.Existing}人 / 保留 {plan.Held}行 / 除外 {plan.Excluded}行\n担当授業のある組 {plan.LinkedClasses}組 / 名列のみ {plan.UnlinkedClasses}組\n既存の名列・出欠は削除しません。保留行は保存されません。";
                if(UnmappedCount()>0||UnreadableCount()>0)summary+=$"\n未対応 {UnmappedCount()} / 読取不可 {UnreadableCount()} シートは登録対象外です。";
                if(plan.Added==0){status.Text=summary;return;}
                if(!smoke&&MessageBox.Show(w,summary+"\n暗号化して登録しますか？","名列確定",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                SaveRoster(plan.Students);savedImport=true;w.Close();
            }
            catch(InvalidDataException ex){status.Text=ex.Message;}
            catch{status.Text="登録に失敗しました。名列ファイルと設定を確認してください。";}
        }
        var saveBar=new WrapPanel{Margin=new Thickness(0,6,0,0)};registerAction=ImportAction("確認して登録",Apply);Add(saveBar,registerAction,Text("在籍開始日",12,false,Muted),dateStart);Add(resultFooter,reviewTools,rowDetails,saveBar);
        w.Content=root;RefreshRaw();RefreshStages();
        TrackDraft(w,()=>!smoke&&sheets.Length>0&&!savedImport);w.Closing+=(_,args)=>{if(!smoke&&sheets.Length>0&&!savedImport&&MessageBox.Show(w,"この解析内容・保留行は保存されません。閉じますか？","未登録の名列",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)args.Cancel=true;};
        if(smoke)
        {
            Exception? failure=null;
            w.Loaded+=(_,_)=>w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                try
                {
                    if(stepTwo.IsEnabled||registerAction.IsEnabled||sheetPane.Visibility!=Visibility.Visible||raw.SheetName!=""||raw.SelectedValue!=""||rangeDetails.Visibility!=Visibility.Collapsed||sheet.Visibility!=Visibility.Collapsed||step1.State.Text!="最初にここから")throw new InvalidOperationException("initial import step hierarchy");
                    Load(new[]{GenericRoster.ReadDelimited("ID\t出席番号\t氏名\r\n00042\t1\t架空ID甲",'\t') with{Name="架空貼付表"},GenericRoster.ReadDelimited("ID\t出席番号\t氏名\r\n00043\t2\t架空ID乙",'\t') with{Name="未対応シート"}});
                    if(!stepTwo.IsEnabled||analyzed.Length!=0||registerAction.IsEnabled||step2.State.Text!="次の操作")throw new InvalidOperationException("source preview before column confirmation");
                    grade.SelectedValue=source.Grades[0].Id;cls.SelectedValue=source.Classes[0].Id;
                    EditRegions();
                    if(!registerAction.IsEnabled||step3.State.Text!="確認・登録"||grid.Visibility!=Visibility.Visible||analyzed.Count(x=>x.Status=="candidate")!=1||analyzed.Single(x=>x.Status=="candidate").StudentCode!="00042")throw new InvalidOperationException("three step automatic ID mapping");
                    sheet.SelectedIndex=1;if(!registerAction.IsEnabled||grid.Visibility!=Visibility.Visible||grid.Items.Count!=1||step2.State.Text!="次の操作")throw new InvalidOperationException("multi-sheet review remains visible");sheet.SelectedIndex=0;
                    var idPlan=RosterCommit.Prepare(source,existing,analyzed.Select(r=>new RosterSelection(r,Decision(r))).ToArray(),source.YearFrom);
                    if(idPlan.Students.Single().SourceCode!="00042")throw new InvalidOperationException("source ID persisted in registration plan");
                    var heldKey=Key(analyzed.Single(x=>x.Status=="candidate"));decisions[heldKey]="hold";Analyze(false);sheet.SelectedIndex=1;
                    grade.SelectedValue=source.Grades[0].Id;cls.SelectedValue=source.Classes[0].Id;
                    if(!decisions.TryGetValue(heldKey,out string? held)||held!="hold"||registerAction.IsEnabled||!resultHint.Text.Contains("未対応 1"))throw new InvalidOperationException("other-sheet mapping preserves hold and skipped-sheet notice");
                    EditRegions();if(!decisions.TryGetValue(heldKey,out held)||held!="hold"||!registerAction.IsEnabled||grid.Items.Count!=2||included.Count!=2)throw new InvalidOperationException("second confirmed sheet preserves first hold");
                    if(Load(new[]{new RosterSheet("空欄",Array.Empty<RosterCell>())})||grid.Items.Count!=2||included.Count!=2)throw new InvalidOperationException("empty replacement preserves preview");
                    sheet.SelectedIndex=0;decisions.Remove(heldKey);Analyze(false);if(!registerAction.IsEnabled)throw new InvalidOperationException("review can resume");
                    Load(new[]{GenericRoster.ReadDelimited("出席番号\t氏名\t出席番号\t氏名\r\n1\t架空領域甲\t2\t架空領域乙",'\t') with{Name="二領域"}});
                    EditRegions(testMulti:true);if(regions[0].Length!=2||regions[0].Any(r=>r.ClassId!=source.Classes[0].Id)||analyzed.Count(x=>x.Status=="candidate")!=2)throw new InvalidOperationException("multiple region draft save");
                    Load(new[]{new RosterSheet("架空名列",new[]{new RosterCell(1,1,"架空欄外"),new RosterCell(4,2,"出席番号"),new RosterCell(4,3,"氏名"),new RosterCell(4,4,"フリガナ"),new RosterCell(5,2,"1"),new RosterCell(5,3,"架空取込甲"),new RosterCell(5,4,"カクウトリコミコウ"),new RosterCell(9,7,"架空欄外")}),new RosterSheet("SelectOption",new[]{new RosterCell(1,1,"架空補助")}),new RosterSheet("架空別シート",new[]{new RosterCell(12,5,"架空欄外")})});
                    raw.CheckCoordinateSelection();
                    if(sheet.Items.Count!=2||!raw.SelectAddress("A1:C2")||raw.Address!="A1:C2")throw new InvalidOperationException("sheet tabs/range");
                    if(sheet.Items.Count!=2)throw new InvalidOperationException("helper tab excluded");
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
