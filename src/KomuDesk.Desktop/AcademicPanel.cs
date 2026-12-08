using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private sealed class AcademicTermRow
    {
        public int Number {get;set;}
        public string Start {get;set;}="";
    }
    private sealed class AcademicWindowRow
    {
        public string Id {get;set;}=Guid.NewGuid().ToString("N");
        public int Term {get;set;}=1;
        public string Kind {get;set;}="final";
        public string Start {get;set;}="";
        public string End {get;set;}="";
        public string ProfileId {get;set;}="";
    }
    private sealed class AcademicExamRow
    {
        public string ExamId {get;set;}="";
        public string GroupId {get;set;}="";
        public string Status {get;set;}="unset";
        public string Date {get;set;}="";
        public int? Period {get;set;}
        public string CountMode {get;set;}="default";
    }
    internal void CheckAcademicUi()
    {
        if(!demo)throw new InvalidOperationException("demo only");
        var original=data;
        try
        {
            var date=new DateTime(2026,4,1);data=SchoolData.Empty(date);
            SchoolSetup.Register(data,"架空学年","架空科目",new[]{"A"});
            data.Terms.Add(new SchoolTerm{Name="架空学期",From=data.YearFrom,To=data.YearTo});
            data.BellProfiles.Add(new BellProfile{Name="架空考査",ExamOnly=true,Bells=new(){new Bell{Number=2,Start="09:30",End="10:20"}}});
            data.Events.AddRange(new[]{new LocalEvent{Date="2026-04-07",Title="授業開始"},new LocalEvent{Date="2027-03-01",Title="期末考査開始"},new LocalEvent{Date="2027-03-05",Title="期末考査終了"}});
            AcademicSettings(true);if(data.Academic!=null)throw new InvalidOperationException("academic preview mutated data");
            CheckAutomaticAcademicCachedUi();
        }
        finally{data=original;}
    }
    private void CheckAutomaticAcademicCachedUi()
    {
        var original=data;var originalGoogle=googleState;
        try
        {
            var start=new DateTime(2026,12,7);var next=new DateTime(2027,1,8);
            data=SchoolData.Empty(start);
            SchoolSetup.Register(data,"架空学年","架空科目",new[]{"A"});
            var group=data.Groups.Single().Id;
            data.Timetables[0].Slots.Add(new Slot{Day=1,Period=1,GroupId=group});
            data.Timetables[0].Slots.Add(new Slot{Day=5,Period=1,GroupId=group});
            var session=new KomuDesk.Calendar.CalendarSession(new("fictional-client","fictional-secret"),"fictional-token",new(){new("chosen","架空"),new("ignored","架空別")},new(){"chosen"});
            var snapshot=new KomuDesk.Calendar.CalendarSnapshot(data.YearFrom,data.YearTo,DateTimeOffset.UtcNow,new(){
                new("chosen","start","二学期期末考査開始","2026-12-07","2026-12-08",true),
                new("chosen","end","期末考査終了","2026-12-11","2026-12-12",true),
                new("chosen","resume","第三学期始業式","2027-01-08","2027-01-09",true),
                new("ignored","other","始業式","2026-12-08","2026-12-09",true)});
            googleState=new GoogleState(session,snapshot);
            RefreshAutomaticAcademicGoogle();
            if(Rows(start,false).Any(r=>r.Source=="lesson")||!DayScheduleLabel(start).Contains("自動")||!Rows(start,false).Any(r=>r.Source=="google"))
                throw new InvalidOperationException("cached Google academic agenda suppression failed");
            if(LessonEngine.Day(data,start.AddDays(4),start).AcademicState!="exam"||!Rows(next,false).Any(r=>r.Source=="lesson"))
                throw new InvalidOperationException("cached Google academic resume or selected-source isolation failed");
            data.AutoAcademicEnabled=false;
            if(!Rows(start,false).Any(r=>r.Source=="lesson"))throw new InvalidOperationException("cached Google academic opt out failed");
        }
        finally{data=original;googleState=originalGoogle;}
    }
    private void AcademicSettings()=>AcademicSettings(false);
    private void AcademicSettings(bool smoke)
    {
        var w=Dialog("学期・考査の一括設定",1120,900);
        var source=data.Clone();string generation=JsonSerializer.Serialize(data);
        var prior=source.Academic;
        var terms=new ObservableCollection<AcademicTermRow>();
        var windows=new ObservableCollection<AcademicWindowRow>();
        var exams=new ObservableCollection<AcademicExamRow>();
        var profiles=source.BellProfiles.Where(p=>p.ExamOnly).Select(p=>new Choice(p.Id,p.Name)).ToArray();
        string DefaultProfile()=>profiles.Length==1?profiles[0].Id:"";
        if(prior!=null)
        {
            for(int i=0;i<prior.Terms.Length;i++)
            {
                var t=prior.Terms[i];terms.Add(new(){Number=i+1,Start=t.Start?.Date??""});
                void AddWindow(AcademicExamWindow x,string kind)=>windows.Add(new(){Id=x.Id,Term=i+1,Kind=kind,Start=x.Start.Date,End=x.End?.Date??"",ProfileId=x.ProfileId});
                if(t.Final!=null)AddWindow(t.Final,"final");
                foreach(var m in t.Midterms)AddWindow(m,"mid");
            }
            foreach(var e in prior.Exams)exams.Add(new(){ExamId=e.ExamId,GroupId=e.GroupId,Status=e.Status,Date=e.Date,Period=e.Period,CountMode=e.Count==null?"default":e.Count.Value?"yes":"no"});
        }
        else for(int i=1;i<=Math.Clamp(source.Terms.Count==0?3:source.Terms.Count,1,12);i++)
        {
            terms.Add(new(){Number=i});windows.Add(new(){Term=i,ProfileId=DefaultProfile()});
        }
        var root=new StackPanel{Margin=new Thickness(16)};
        Add(root,Text("学期・考査の一括設定",23,true),Text("行事候補を確認して日付を指定し、考査の担当授業を設定します。プレビュー後に確定します。日付は yyyy-MM-dd。空欄は未確定です。",12,false,Muted));
        var resume=new CheckBox{Content="第2学期以降は始業式の翌日から授業を開始",IsChecked=prior?.ResumeNextDay==true};root.Children.Add(resume);
        DataGrid Grid(System.Collections.IEnumerable rows,double height,params DataGridColumn[] cols)
        {
            var g=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,SelectionMode=DataGridSelectionMode.Single,ItemsSource=rows,Height=height,Margin=new Thickness(0,3,0,7)};
            foreach(var col in cols)g.Columns.Add(col);return g;
        }
        var number=Col("学期","Number");number.IsReadOnly=true;
        var tg=Grid(terms,125,number,Col("授業開始 / 始業式","Start"));
        var wg=Grid(windows,165,Col("学期番号","Term"),ComboCol("考査種類","Kind",new[]{new Choice("final","期末"),new Choice("mid","中間")},"Id","Label"),Col("開始日","Start"),Col("終了日","End"),ComboCol("考査時程","ProfileId",profiles,"Id","Label"));
        var windowColumn=ComboCol("考査回","ExamId",Array.Empty<Choice>(),"Id","Label");
        var eg=Grid(exams,210,windowColumn,ComboCol("担当授業","GroupId",GroupChoices(),"Id","Label"),ComboCol("実施","Status",new[]{new Choice("unset","未設定"),new Choice("none","なし"),new Choice("scheduled","あり")},"Id","Label"),Col("実施日","Date"),Col("時限","Period"),ComboCol("算入","CountMode",new[]{new Choice("default","学校既定"),new Choice("yes","する"),new Choice("no","しない")},"Id","Label"));
        var output=Text("",12,false,Muted);output.TextWrapping=TextWrapping.Wrap;
        bool End()=>new[]{tg,wg,eg}.All(g=>g.CommitEdit(DataGridEditingUnit.Cell,true)&&g.CommitEdit(DataGridEditingUnit.Row,true));
        void RefreshWindows()=>windowColumn.ItemsSource=windows.Where(x=>x.Start.Trim()!="").Select(x=>new Choice(x.Id,$"{x.Term}学期 {(x.Kind=="mid"?"中間":"期末")} {x.Start}")).ToArray();
        RefreshWindows();
        wg.CellEditEnding+=(_,_)=>wg.Dispatcher.BeginInvoke(new Action(RefreshWindows));
        var titleBox=new TextBox{Text=string.Join("\n",(prior?.TitleRules??AcademicRules.DefaultTitles.ToArray()).Select(r=>r.Title+"\t"+r.Kind)),AcceptsReturn=true,AcceptsTab=true,Height=125,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        string Fingerprint()=>JsonSerializer.Serialize(new{terms,windows,exams,resume=resume.IsChecked,rules=titleBox.Text});
        string initial=Fingerprint(),reviewed="";
        var finish=ProtectDraft(w,()=>{End();return initial!=Fingerprint();});
        var cached=googleState?.Snapshot;var selectedGoogle=googleState?.Session.SelectedIds.ToHashSet()??new HashSet<string>();
        var useGoogle=new CheckBox{Content="選択済みGoogleカレンダーの保存済み予定も候補に含める",IsEnabled=cached!=null&&selectedGoogle.Count>0,IsChecked=cached!=null&&selectedGoogle.Count>0};
        var candidateText=Text("",12,false,Muted);candidateText.TextWrapping=TextWrapping.Wrap;
        var candidates=Array.Empty<AcademicCandidate>();
        bool candidatesValid=false;
        void RefreshCandidates()
        {
            candidatesValid=false;var rules=AcademicRules.ParseTitles(titleBox.Text);
            var events=source.Events.Select(e=>new AcademicEvent("local","local",e.Id,e.Date+"|"+e.Time,e.Date,e.Title)).ToList();
            if(useGoogle.IsChecked==true&&cached!=null)
            {
                foreach(var e in cached.Events.Where(e=>selectedGoogle.Contains(e.CalendarId)))
                {
                    var kind=AcademicRules.MatchKind(e.Title,rules);
                    if(kind==null)continue;
                    string date=AcademicRules.EventDate(e.Start,e.End,e.AllDay,kind,TimeZoneInfo.Local);
                    if(string.CompareOrdinal(date,cached.From)<0||string.CompareOrdinal(date,cached.To)>0)continue;
                    events.Add(new("google",e.CalendarId,e.Id,e.Start+"|"+e.End+"|"+e.Title,date,e.Title));
                }
            }
            candidates=AcademicRules.Candidates(source,events,selectedGoogle,rules);candidatesValid=true;
            candidateText.Text=(cached==null?"Google予定：未取得":$"Google保存済み範囲 {cached.From} ～ {cached.To} / {cached.LastSuccessUtc.ToLocalTime():yyyy-MM-dd HH:mm} / PC時刻帯 {TimeZoneInfo.Local.DisplayName}")
              +"\n"+(candidates.Length==0?"一致する候補がありません。手動設定できます。":string.Join("\n",candidates.Select(c=>c.Date+"  "+c.Sources[0].Title+" ["+string.Join(" / ",c.Sources.Select(s=>s.Source).Distinct())+"]")))
              +"\n同期範囲外・未取得を行事なしと判断しません。保存済み境界は自動変更されません。";
            if(prior!=null){var boundaries=prior.Terms.SelectMany(t=>new[]{t.Start,t.Final?.Start,t.Final?.End}.Concat(t.Midterms.SelectMany(m=>new AcademicBoundary?[]{m.Start,m.End}))).OfType<AcademicBoundary>();
                var diff=AcademicRules.CompareSources(boundaries,candidates,s=>s.Source=="local"||useGoogle.IsChecked==true&&cached!=null&&selectedGoogle.Contains(s.SourceId)&&string.CompareOrdinal(s.Date,cached.From)>=0&&string.CompareOrdinal(s.Date,cached.To)<=0);
                if(diff.Length>0)candidateText.Text+="\n\n確定済み境界との差分（自動適用なし）\n"+string.Join("\n",diff.Select(x=>x.Kind+" "+x.ApprovedDate+" → "+(x.CurrentDate==""?"—":x.CurrentDate)+" "+x.Status));}
            reviewed="";
        }
        useGoogle.Click+=(_,_)=>{try{RefreshCandidates();}catch(Exception){candidateText.Text="保存済み予定を判定できません。Googleを含めずに再確認してください。";candidates=Array.Empty<AcademicCandidate>();reviewed="";}};
        titleBox.TextChanged+=(_,_)=>{candidatesValid=false;reviewed="";};
        var rulePanel=new StackPanel();Add(rulePanel,Text("行事名＋タブ＋種類。種類は first-start / term-start / final-start / final-end / mid-start / mid-end。別名は行を追加。",12,false,Muted),titleBox,Btn("候補を再抽出",()=>{try{RefreshCandidates();}catch(Exception ex){output.Text=ex is InvalidDataException?ex.Message:"候補を抽出できません。";}}));
        root.Children.Add(new Expander{Header="行事名規則（詳細）",Content=rulePanel});
        RefreshCandidates();root.Children.Add(useGoogle);
        root.Children.Add(new Expander{Header="年間予定の境界候補",Content=candidateText,IsExpanded=true});
        void FillCandidates()
        {
            if(!End())return;
            if(!candidatesValid){output.Text="行事名規則を確認し候補を再抽出してください。";return;}
            var first=candidates.Where(c=>c.Kind=="first-start").ToArray();
            var starts=candidates.Where(c=>c.Kind=="term-start"&&first.Length==1&&string.CompareOrdinal(c.Date,first[0].Date)>0).ToArray();
            var finalStarts=candidates.Where(c=>c.Kind=="final-start").ToArray();
            var finalEnds=candidates.Where(c=>c.Kind=="final-end").ToArray();
            if(first.Length!=1||starts.Length!=terms.Count-1||finalStarts.Length!=terms.Count||finalEnds.Length!=terms.Count||
                windows.Count(x=>x.Kind=="final")!=terms.Count||terms.Any(t=>windows.Count(x=>x.Term==t.Number&&x.Kind=="final")!=1))
            {output.Text="候補数と学期数が一致しません。候補を参照して手動設定してください（4月の始業式は授業開始と区別します）。";return;}
            // Blank cells only; explicit preview is still required before applying.
            for(int i=0;i<terms.Count;i++)
            {
                var t=terms[i];var f=windows.Single(x=>x.Term==t.Number&&x.Kind=="final");
                if(t.Start.Trim()=="")t.Start=i==0?first[0].Date:starts[i-1].Date;
                if(f.Start.Trim()=="")f.Start=finalStarts[i].Date;
                if(f.End.Trim()=="")f.End=finalEnds[i].Date;
            }
            tg.Items.Refresh();wg.Items.Refresh();RefreshWindows();output.Text="空欄に候補を設定しました。日付と順序をプレビューで確認してください。";
        }
        var bar1=new WrapPanel();
        Add(bar1,Btn("候補で空欄を補う",FillCandidates),Btn("学期追加",()=>{if(!End()||terms.Count>=12)return;terms.Add(new(){Number=terms.Count+1});windows.Add(new(){Term=terms.Count,ProfileId=DefaultProfile()});RefreshWindows();}),Btn("最後の学期を削除",()=>{if(!End()||terms.Count<=1)return;int n=terms.Count;var ids=windows.Where(x=>x.Term==n).Select(x=>x.Id).ToHashSet();if(exams.Any(x=>ids.Contains(x.ExamId))){output.Text="先に対応する考査割当を整理してください。";return;}foreach(var x in windows.Where(x=>x.Term==n).ToArray())windows.Remove(x);terms.RemoveAt(n-1);RefreshWindows();}));
        Add(root,Text("1. 学期境界",16,true),bar1,tg);
        var bar2=new WrapPanel();
        Add(bar2,Btn("中間考査を追加",()=>{if(!End())return;windows.Add(new(){Term=(tg.SelectedItem as AcademicTermRow)?.Number??1,Kind="mid",ProfileId=DefaultProfile()});}),Btn("期末考査を追加",()=>{if(!End())return;int n=(tg.SelectedItem as AcademicTermRow)?.Number??1;if(windows.Any(x=>x.Term==n&&x.Kind=="final")){output.Text="この学期の期末考査行は登録済みです。";return;}windows.Add(new(){Term=n,ProfileId=DefaultProfile()});}),Btn("選択考査回を削除",()=>{if(!End()||wg.SelectedItem is not AcademicWindowRow row)return;if(exams.Any(x=>x.ExamId==row.Id)){output.Text="先に対応する考査割当を整理してください。";return;}windows.Remove(row);RefreshWindows();}));
        Add(root,Text("2. 考査期間・時程",16,true),bar2,wg);
        var bar3=new WrapPanel();
        Add(bar3,Btn("未設定の担当授業を一覧に追加",()=>{if(!End())return;RefreshWindows();foreach(var x in windows.Where(x=>x.Start.Trim()!=""))foreach(var g in source.Groups)if(!exams.Any(e=>e.ExamId==x.Id&&e.GroupId==g.Id))exams.Add(new(){ExamId=x.Id,GroupId=g.Id});}),Btn("実施コマ追加",()=>{if(!End())return;RefreshWindows();var old=eg.SelectedItem as AcademicExamRow;exams.Add(new(){ExamId=old?.ExamId??(wg.SelectedItem as AcademicWindowRow)?.Id??"",GroupId=old?.GroupId??"",Status="scheduled"});}),Btn("選択割当を削除",()=>{if(End()&&eg.SelectedItem is AcademicExamRow row)exams.Remove(row);}));
        Add(root,Text("3. 担当授業別の考査",16,true),bar3,eg);
        AcademicPlan Build()
        {
            AcademicBoundary? Boundary(string value,string kind)
            {
                var date=value.Trim();if(date=="")return null;
                var old=prior?.Terms.SelectMany(t=>new[]{t.Start,t.Final?.Start,t.Final?.End}.Concat(t.Midterms.SelectMany(m=>new AcademicBoundary?[]{m.Start,m.End}))).FirstOrDefault(b=>b?.Date==date&&b.Kind==kind);
                if(old!=null)return old;
                var candidate=candidates.SingleOrDefault(c=>c.Date==date&&c.Kind==kind);
                return candidate==null?new(date,kind,Array.Empty<AcademicEvent>()):AcademicRules.Confirm(candidate);
            }
            if(windows.Any(x=>x.Term<1||x.Term>terms.Count||x.Kind is not ("final" or "mid")))throw new InvalidDataException("考査回の学期番号・種類を確認してください。");
            if(!candidatesValid)RefreshCandidates();
            var result=new AcademicPlan{ResumeNextDay=resume.IsChecked==true,TitleRules=AcademicRules.ParseTitles(titleBox.Text)};
            result.Terms=terms.Select(t=>{
                var rows=windows.Where(x=>x.Term==t.Number).ToArray();
                if(rows.Count(x=>x.Kind=="final")>1)throw new InvalidDataException("同じ学期に期末考査が複数あります。");
                AcademicExamWindow? Make(AcademicWindowRow row)
                {
                    var start=Boundary(row.Start,row.Kind+"-start");var end=Boundary(row.End,row.Kind+"-end");
                    if(start==null){if(end!=null)throw new InvalidDataException("考査開始日を入力してください。");return null;}
                    return new(row.Id,start,end,row.ProfileId);
                }
                var final=rows.SingleOrDefault(x=>x.Kind=="final");
                return new AcademicTermPlan(Boundary(t.Start,t.Number==1?"first-start":"term-start"),final==null?null:Make(final),rows.Where(x=>x.Kind=="mid").Select(Make).OfType<AcademicExamWindow>().ToArray());
            }).ToArray();
            result.Exams=exams.Select(e=>new ExamDecision{ExamId=e.ExamId,GroupId=e.GroupId,Status=e.Status,Date=e.Date.Trim(),Period=e.Period,Count=e.CountMode=="yes"?true:e.CountMode=="no"?false:null}).ToList();
            return result;
        }
        SchoolData Prepare()
        {
            if(!End())throw new InvalidDataException("入力中の値を確認してください。");
            if(JsonSerializer.Serialize(data)!=generation)throw new InvalidDataException("編集中に元データが変わりました。画面を開き直してください。");
            return AcademicSchedule.Approve(source,Build(),ReadAttendance(),DateTime.Now);
        }
        void Preview()
        {
            try
            {
                reviewed="";var next=Prepare();var days=AcademicSchedule.Derive(next)!;
                var start=SchoolData.ParseDate(next.YearFrom);var end=SchoolData.ParseDate(next.YearTo);var now=DateTime.Now;
                var before=LessonEngine.Count(source,start,end,now).ToDictionary(x=>x.GroupId);
                var after=LessonEngine.Count(next,start,end,now);
                output.Text="通常期間 "+days.Days.Count(x=>x.State=="normal")+"日 / 考査期間 "+days.Days.Count(x=>x.State=="exam")+"日 / 休止 "+days.Days.Count(x=>x.State=="closed")+"日 / 未判定 "+days.Days.Count(x=>x.State=="unresolved")+"日"
                    +"\n考査の有無未設定 "+AcademicSchedule.MissingDecisions(next).Length+"件\n"
                    +string.Join("\n",days.Issues.Concat(after.Select(x=>source.GroupName(x.GroupId)+"："+before[x.GroupId].Forecast+" → "+x.Forecast+"コマ")));
                reviewed=Fingerprint();
            }catch(Exception e){output.Text=e is InvalidDataException or FormatException or ArgumentException?e.Message:"プレビューできません。保存していません。";}
        }
        void Save()
        {
            try
            {
                var next=Prepare();if(reviewed==""||reviewed!=Fingerprint()){output.Text="最新の編集内容をプレビューしてください。";return;}
                if(MessageBox.Show(w,"表示した学期・考査設定を確定しますか？未判定期間は従来の時間割を暫定表示します。","確認",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                if(Commit(next))finish();
            }catch(Exception e){output.Text=e is InvalidDataException or FormatException or ArgumentException?e.Message:"保存できません。";}
        }
        var actions=new WrapPanel();Add(actions,Btn("プレビュー",Preview),Btn("確認して保存",Save),Btn("閉じる",w.Close));
        Add(root,actions,output);
        w.Content=PageScroll(root);
        if(smoke)
        {
            Exception? failure=null;
            w.Loaded+=(_,_)=>w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                try{FillCandidates();Preview();if(reviewed==""||!output.Text.Contains("未判定")||!output.Text.Contains("コマ"))throw new InvalidOperationException("academic UI preview failed");}
                catch(Exception ex){failure=ex;}finally{finish();}
            }));
            w.ShowDialog();if(failure!=null)throw failure;
        }
        else w.ShowDialog();
    }
}
