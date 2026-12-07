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
        var encoding=new ComboBox{ItemsSource=new[]{"UTF-8 / BOM","CP932 (Shift_JIS)"},SelectedIndex=0,MinWidth=130};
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
        grid.SelectionChanged+=(_,_)=>{detail.Text=grid.SelectedItem is GenericDisplay row?string.Join(" / ",row.Candidate.Raw.Select(c=>LessonReports.ExcelColumn(c.Column)+": "+c.Value+(c.RawValue==null?"":" [生値 "+c.RawValue+"]"))):"";};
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
            try{Load(GenericRoster.ReadFile(picker.FileName,encoding.SelectedIndex==1?GenericRoster.Cp932():null));}
            catch{status.Text="読み取れません。非対応形式・破損・サイズ・文字コードを確認してください。以前のプレビューは変更していません。";}
        }
        var pasted=new TextBox{AcceptsReturn=true,AcceptsTab=true,Height=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var pastePanel=new StackPanel();Add(pastePanel,Text("OSのクリップボード履歴や同期設定にもご注意ください。",12,false,Muted),pasted,Btn("貼り付け内容を解析",()=>{try{Load(new[]{GenericRoster.ReadDelimited(pasted.Text,'\t')});pasted.Clear();}catch{status.Text="貼り付け内容を解析できません。";}}));
        var bar=new WrapPanel();Add(bar,Btn("Excel・CSV・TSVを選択",File),encoding,Text("シート"),sheet,Text("不足学年"),grade,Text("不足組"),cls,Btn("再解析",Analyze));
        Add(top,bar,new Expander{Header="TSVを貼り付け",Content=pastePanel},status);
        sheet.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;var fallback=choices.GetValueOrDefault(Current());grade.SelectedValue=fallback.Grade??"";ClassChoices(fallback.Grade??"",fallback.Class??"");setting=false;Analyze();};
        grade.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;setting=true;string g=grade.SelectedValue as string??"";ClassChoices(g);choices[Current()]=(g,"");setting=false;Analyze();};
        cls.SelectionChanged+=(_,_)=>{if(setting||Current()<0)return;choices[Current()]=(grade.SelectedValue as string??"",cls.SelectedValue as string??"");Analyze();};
        void EditRegions()
        {
            int i=Current();if(i<0)return;var current=sheets[i];var list=(regions.GetValueOrDefault(i)??GenericRoster.Detect(current)).ToList();
            var editor=Dialog("取り込み領域・列対応",900,740);editor.Owner=w;
            var p=new StackPanel{Margin=new Thickness(12)};var regionSelect=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Index"};
            var h=new TextBox{Text="1"};var first=new TextBox{Text="2"};var last=new TextBox{Text=(current.Cells.Select(c=>c.Row).DefaultIfEmpty(2).Max()).ToString()};
            var left=new TextBox{Text="A"};var right=new TextBox{Text=LessonReports.ExcelColumn(current.Cells.Select(c=>c.Column).DefaultIfEmpty(1).Max())};
            var mapPanel=new WrapPanel();var map=new Dictionary<string,ComboBox>();var note=Text("",12,false,Muted);note.TextWrapping=TextWrapping.Wrap;
            var extraName=new TextBox{MinWidth=100};var extraColumn=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=100};
            var extras=new Dictionary<string,int>();var extraList=Text("",12,false,Muted);
            Choice[] Columns()
            {
                int header=int.TryParse(h.Text,out int n)?n:0;
                return new[]{new Choice("","指定なし")}.Concat(current.Cells.Select(c=>c.Column).Distinct().Order().Select(c=>new Choice(c.ToString(),LessonReports.ExcelColumn(c)+" "+(current.Cells.FirstOrDefault(x=>x.Row==header&&x.Column==c)?.Value??"")))).ToArray();
            }
            void BuildRoles(Dictionary<string,int>? values=null)
            {
                var old=values??map.Where(x=>x.Value.SelectedValue is string id&&int.TryParse(id,out _)).ToDictionary(x=>x.Key,x=>int.Parse((string)x.Value.SelectedValue));
                map.Clear();mapPanel.Children.Clear();var cols=Columns();
                foreach(var (key,label) in new[]{("grade-number","学年番号"),("grade-name","学年名"),("class-number","組番号"),("class-name","組名"),("number","出席番号"),("name","氏名"),("surname","姓"),("given","名"),("reading","読み"),("surname-kana","姓カナ"),("given-kana","名カナ"),("student-code","学籍番号")})
                {
                    var cb=new ComboBox{ItemsSource=cols,DisplayMemberPath="Label",SelectedValuePath="Id",MinWidth=155,SelectedValue=old.TryGetValue(key,out int col)?col.ToString():""};
                    var panel=new StackPanel{Margin=new Thickness(3)};Add(panel,Text(label,12),cb);mapPanel.Children.Add(panel);map[key]=cb;
                }
                extraColumn.ItemsSource=cols;extraColumn.SelectedIndex=0;
            }
            void RefreshExtra()=>extraList.Text=string.Join(" / ",extras.Select(x=>x.Key[6..]+"="+LessonReports.ExcelColumn(x.Value)));
            void LoadRow(int index)
            {
                if(index<0||index>=list.Count){extras.Clear();RefreshExtra();BuildRoles(new());return;}
                var r=list[index];h.Text=r.Header.ToString();first.Text=r.FirstRow.ToString();last.Text=r.LastRow.ToString();left.Text=LessonReports.ExcelColumn(r.FirstColumn);right.Text=LessonReports.ExcelColumn(r.LastColumn);
                extras=r.Roles.Where(x=>x.Key.StartsWith("extra:",StringComparison.Ordinal)).ToDictionary(x=>x.Key,x=>x.Value);RefreshExtra();BuildRoles(r.Roles);
            }
            void RefreshList(int selection){regionSelect.ItemsSource=list.Select((r,n)=>new GenericSheetOption(n,$"{n+1}: {r.FirstRow}–{r.LastRow}行 {LessonReports.ExcelColumn(r.FirstColumn)}:{LessonReports.ExcelColumn(r.LastColumn)}")).ToArray();regionSelect.SelectedIndex=selection;}
            regionSelect.SelectionChanged+=(_,_)=>LoadRow(regionSelect.SelectedIndex);
            RosterRegion ReadRegion()
            {
                var roles=map.Where(x=>x.Value.SelectedValue is string s&&int.TryParse(s,out _)).ToDictionary(x=>x.Key,x=>int.Parse((string)x.Value.SelectedValue));
                foreach(var x in extras)roles.Add(x.Key,x.Value);
                return new(int.Parse(h.Text),int.Parse(first.Text),int.Parse(last.Text),GenericRoster.ColumnNumber(left.Text.Trim().ToUpperInvariant()),GenericRoster.ColumnNumber(right.Text.Trim().ToUpperInvariant()),roles);
            }
            void Validate(List<RosterRegion> candidate){var fallback=choices.GetValueOrDefault(i);GenericRoster.Analyze(source,current,candidate,fallback.Grade,fallback.Class);}
            void Change(bool add)
            {
                try{var candidate=list.ToList();int n=regionSelect.SelectedIndex;if(add)candidate.Add(ReadRegion());else if(n>=0)candidate[n]=ReadRegion();else return;Validate(candidate);list=candidate;RefreshList(add?list.Count-1:n);note.Text="領域を設定しました。";}catch{note.Text="範囲・必須列・領域重複を確認してください。";}
            }
            Add(p,Text("列を選択して領域ごとに設定",20,true),regionSelect);
            var range=new WrapPanel();foreach(var (label,control) in new[]{("見出し行（なし=0）",h),("開始行",first),("終了行",last),("開始列",left),("終了列",right)}){var field=new StackPanel{Margin=new Thickness(3)};control.MinWidth=80;Add(field,Text(label,12),control);range.Children.Add(field);}
            Add(p,range,Btn("見出しに合わせて列候補更新",()=>BuildRoles()),mapPanel,Text("任意備考（明示選択した列だけ。機微情報の登録は避けてください）",13,true));
            var extraBar=new WrapPanel();Add(extraBar,Text("項目名"),extraName,extraColumn,Btn("備考列を追加",()=>{string name=extraName.Text.Trim();if(name==""||name.Length>100||extraColumn.SelectedValue is not string v||!int.TryParse(v,out int col))return;extras["extra:"+name]=col;RefreshExtra();}),Btn("備考指定を全解除",()=>{extras.Clear();RefreshExtra();}));Add(p,extraBar,extraList);
            var actions=new WrapPanel();Add(actions,Btn("新規領域を追加",()=>Change(true)),Btn("選択領域を更新",()=>Change(false)),Btn("選択領域を削除",()=>{int n=regionSelect.SelectedIndex;if(n>=0){list.RemoveAt(n);RefreshList(Math.Min(n,list.Count-1));}}),Btn("設定を適用",()=>{try{Validate(list);regions[i]=list.ToArray();editor.Close();Analyze();}catch{note.Text="領域を確認してください。";}}),Btn("取消",editor.Close));Add(p,actions,note);
            RefreshList(list.Count>0?0:-1);if(list.Count==0)BuildRoles(new());editor.Content=PageScroll(p);editor.ShowDialog();
        }
        var manualBar=new WrapPanel();Add(manualBar,Btn("領域・列を選択して調整",EditRegions),Btn("自動判別に戻す",()=>{if(Current()>=0){regions.Remove(Current());Analyze();}}));top.Children.Add(manualBar);
        w.Content=root;w.ShowDialog();grid.ItemsSource=null;sheets=Array.Empty<RosterSheet>();pasted.Clear();detail.Text="";
    }
}
