using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private sealed record GenericSheetOption(int Index,string Label);
    private sealed record GenericDisplay(RosterRowCandidate Candidate,string Position,string Grade,string Class,string Number,string Name,string Status,string Reason);
    private void GenericRosterPreview()=>GenericRosterPreview(null);
    private void GenericRosterPreview(Window? owner)
    {
        var w=Dialog("汎用名列取り込み・解析プレビュー",1180,820);if(owner!=null)w.Owner=owner;
        var source=data.Clone();
        RosterSheet[] sheets=Array.Empty<RosterSheet>();
        var choices=new Dictionary<int,(string Grade,string Class)>();
        var regions=new Dictionary<int,RosterRegion[]>();
        var root=new DockPanel{Margin=new Thickness(12)};
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        Add(top,Text("汎用名列取り込み",22,true),Text("この画面は解析・確認専用です。ファイルを変更せず、名列を保存・送信しません。実データは校内規則に従って扱ってください。",12,false,Muted));
        var status=Text("Excel・CSV・TSVを選択してください。",12,false,Muted);status.TextWrapping=TextWrapping.Wrap;
        var sheet=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Index",MinWidth=200};
        var grade=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=140,ItemsSource=new[]{new Choice("","学年の補完なし")}.Concat(source.Grades.Select(g=>new Choice(g.Id,g.Name))).ToArray(),SelectedIndex=0};
        var cls=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=140};
        var grid=Table();grid.IsReadOnly=true;grid.SelectionMode=DataGridSelectionMode.Single;
        foreach(var item in new[]{("元位置","Position"),("学年","Grade"),("組","Class"),("番","Number"),("氏名","Name"),("判定","Status"),("理由","Reason")})grid.Columns.Add(Col(item.Item1,item.Item2));
        var detail=Text("",12,false,Muted);detail.TextWrapping=TextWrapping.Wrap;
        grid.SelectionChanged+=(_,_)=>{detail.Text=grid.SelectedItem is GenericDisplay row?string.Join(" / ",row.Candidate.Raw.Select(c=>LessonReports.ExcelColumn(c.Column)+": "+c.Value)):"";};
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);Add(bottom,Text("選択行の元セル（追加欄を含む）",13,true),new ScrollViewer{Content=detail,MaxHeight=100,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Btn("閉じる",w.Close));
        root.Children.Add(grid);
        int Current()=>sheet.SelectedValue is int i?i:-1;
        bool setting=false;
        void ClassChoices(string g,string c="")
        {
            cls.ItemsSource=new[]{new Choice("","組の補完なし")}.Concat(source.Classes.Where(x=>x.GradeId==g).Select(x=>new Choice(x.Id,x.Name))).ToArray();
            cls.SelectedValue=c;if(cls.SelectedIndex<0)cls.SelectedIndex=0;
        }
        string Japanese(string s)=>s switch{"candidate"=>"採用候補","review"=>"要確認","outside"=>"領域外","blank"=>"空欄","header"=>"見出し",_=>s};
        void Analyze()
        {
            try
            {
                if(Current()<0)return;
                var rows=new List<RosterRowCandidate>();int count=0;
                for(int i=0;i<sheets.Length;i++)
                {
                    var fallback=choices.GetValueOrDefault(i);
                    var result=GenericRoster.Analyze(source,sheets[i],regions.GetValueOrDefault(i),fallback.Grade,fallback.Class);
                    rows.AddRange(result.Rows);count+=result.Regions.Length;
                }
                var all=GenericRoster.MarkCrossSheetDuplicates(rows);var selected=sheets[Current()];
                grid.ItemsSource=all.Where(r=>r.Sheet==selected.Name).Select(r=>new GenericDisplay(r,$"{r.Row}行 {LessonReports.ExcelColumn(r.FirstColumn)}:{LessonReports.ExcelColumn(r.LastColumn)}",source.Grades.Find(g=>g.Id==r.GradeId)?.Name??"",source.Classes.Find(c=>c.Id==r.ClassId)?.Name??"",r.Number?.ToString()??"",r.Name,Japanese(r.Status),r.Reason)).ToArray();
                status.Text=$"全{sheets.Length}シート / {count}領域 / 採用候補 {all.Count(x=>x.Status=="candidate")} / 要確認 {all.Count(x=>x.Status=="review")} / 領域外 {all.Count(x=>x.Status=="outside")} / 見出し・空欄 {all.Count(x=>x.Status is "header" or "blank")}";
                if(selected.Hidden||selected.HiddenRows?.Length>0||selected.HiddenColumns?.Length>0)status.Text+=" / 非表示要素あり";
                if(selected.Merges?.Length>0)status.Text+=" / 結合セルあり（値は自動補完しません）";
            }
            catch{grid.ItemsSource=null;detail.Text="";status.Text="解析できません。範囲・列対応・ファイル形式を確認してください。";}
        }
        void Load(RosterSheet[] value)
        {
            setting=true;sheets=value;choices.Clear();regions.Clear();grid.ItemsSource=null;detail.Text="";
            sheet.ItemsSource=sheets.Select((s,i)=>new GenericSheetOption(i,s.Name+(s.Hidden?"（非表示）":""))).ToArray();
            sheet.SelectedIndex=sheets.Length>0?0:-1;grade.SelectedIndex=0;ClassChoices("");setting=false;
            if(sheets.Length==0)status.Text="シートがありません。";else Analyze();
        }
        void File()
        {
            var picker=new OpenFileDialog{Title="名列ファイル",Filter="対応形式 (*.xlsx;*.csv;*.tsv)|*.xlsx;*.csv;*.tsv"};
            if(picker.ShowDialog(w)!=true)return;
            try{Load(GenericRoster.ReadFile(picker.FileName));}
            catch{status.Text="読み取れません。非対応形式・破損・サイズ・文字コードを確認してください。以前のプレビューは変更していません。";}
        }
        var pasted=new TextBox{AcceptsReturn=true,AcceptsTab=true,Height=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var pastePanel=new StackPanel();Add(pastePanel,Text("OSのクリップボード履歴や同期設定にもご注意ください。",12,false,Muted),pasted,Btn("貼り付け内容を解析",()=>{try{Load(new[]{GenericRoster.ReadDelimited(pasted.Text,'\t')});pasted.Clear();}catch{status.Text="貼り付け内容を解析できません。";}}));
        var bar=new WrapPanel();Add(bar,Btn("Excel・CSV・TSVを選択",File),Text("シート"),sheet,Text("不足学年"),grade,Text("不足組"),cls,Btn("再解析",Analyze));
        Add(top,bar,new Expander{Header="TSVを貼り付け",Content=pastePanel},status);
        sheet.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;var fallback=choices.GetValueOrDefault(Current());grade.SelectedValue=fallback.Grade??"";ClassChoices(fallback.Grade??"",fallback.Class??"");setting=false;Analyze();};
        grade.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;string g=grade.SelectedValue as string??"";ClassChoices(g);choices[Current()]=(g,"");setting=false;Analyze();};
        cls.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;choices[Current()]=(grade.SelectedValue as string??"",cls.SelectedValue as string??"");Analyze();};
        var manual=new TextBox{Text="1,2,100,1,6\nnumber=1;name=2",AcceptsReturn=true,Height=60};
        var manualPanel=new StackPanel();Add(manualPanel,Text("手動領域：1行目=見出し行,開始行,終了行,開始列,終了列（見出しなしは0）。2行目=役割=列番号をセミコロン区切り。number/name/grade-number/grade-name/class-number/class-name/reading/student-code 等。",12,false,Muted),manual);
        var manualBar=new WrapPanel();
        Add(manualBar,Btn("このシートの領域を指定",()=>{try{int i=Current();if(i<0)return;var l=manual.Text.Replace("\r","").Split('\n');var n=l[0].Split(',').Select(int.Parse).ToArray();if(n.Length!=5||l.Length!=2)throw new InvalidDataException();var map=l[1].Split(';',StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Split('=')).ToDictionary(x=>x[0].Trim(),x=>int.Parse(x[1]));var r=new RosterRegion(n[0],n[1],n[2],n[3],n[4],map);var fallback=choices.GetValueOrDefault(i);GenericRoster.Analyze(source,sheets[i],new[]{r},fallback.Grade,fallback.Class);regions[i]=new[]{r};Analyze();}catch{status.Text="手動範囲・列指定が不正です。";}}),Btn("自動判別に戻す",()=>{if(Current()>=0){regions.Remove(Current());Analyze();}}));
        manualPanel.Children.Add(manualBar);top.Children.Add(new Expander{Header="領域・列の手動指定（詳細）",Content=manualPanel});
        w.Content=root;w.ShowDialog();grid.ItemsSource=null;sheets=Array.Empty<RosterSheet>();pasted.Clear();detail.Text="";
    }
}
