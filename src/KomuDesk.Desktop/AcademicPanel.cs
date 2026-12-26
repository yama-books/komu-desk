using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using KomuDesk.Core;

namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private sealed class AcademicOverviewRow
    {
        public string Term {get;set;}="";
        public string Scope {get;set;}="";
        public string Kind {get;set;}="";
        public string Start {get;set;}="";
        public string End {get;set;}="";
        public string Status {get;set;}="";
    }
    private sealed class AcademicTitleRow
    {
        public string Title {get;set;}="";
        public string Kind {get;set;}="term-start";
    }
    private static string AcademicKindLabel(string kind)=>AcademicRules.DefaultTitles.FirstOrDefault(r=>r.Kind==kind)?.Title??"要確認";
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
            CheckScopedAcademicCachedUi();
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
                new("chosen","start","二学期期末考査開始(～11)","2026-12-07","2026-12-08",true),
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
    private void CheckScopedAcademicCachedUi()
    {
        var original=data;var originalGoogle=googleState;
        try
        {
            var date=new DateTime(2028,6,12);data=SchoolData.Empty(date);
            SchoolSetup.Register(data,"中学1年","架空科目",new[]{"A"});
            SchoolSetup.Register(data,"中学3年","架空科目",new[]{"A"});
            var g1=data.Groups.First().Id;var g3=data.Groups.Last().Id;
            data.Timetables[0].Slots.Add(new Slot{Day=1,Period=1,GroupId=g1});
            data.Timetables[0].Slots.Add(new Slot{Day=1,Period=2,GroupId=g3});
            data.Timetables[0].Slots.Add(new Slot{Day=2,Period=1,GroupId=g1});
            data.Timetables[0].Slots.Add(new Slot{Day=2,Period=2,GroupId=g3});
            var session=new KomuDesk.Calendar.CalendarSession(new("fictional-client","fictional-secret"),"fictional-token",new(){new("chosen","架空")},new(){"chosen"});
            var snapshot=new KomuDesk.Calendar.CalendarSnapshot(data.YearFrom,data.YearTo,DateTimeOffset.UtcNow,new(){
                new("chosen","early","中三以上期末考査開始(～16)","2028-06-12","2028-06-13",true),
                new("chosen","late","中一・中二期末考査開始（〜16）","2028-06-13","2028-06-14",true)});
            googleState=new GoogleState(session,snapshot);RefreshAutomaticAcademicGoogle();
            if(Rows(date,false).Count(r=>r.Source=="lesson")!=1||!DayScheduleLabel(date).Contains("一部学年")||Rows(date.AddDays(1),false).Any(r=>r.Source=="lesson"))
                throw new InvalidOperationException("scoped Google cached agenda UI failed");
            AcademicSettings(true);
        }
        finally{data=original;googleState=originalGoogle;}
    }
    private void AcademicSettings()=>AcademicSettings(false);
    private void AcademicSettings(bool smoke)
    {
        var w=Dialog("学期・考査",960,740);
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
        var root=new StackPanel{Margin=new Thickness(12)};
        Add(root,Text("学期・考査",23,true),Text("予定から自動判定。例外の設定や考査割当だけを編集します。",12,false,Muted),Text("1　自動判定と必要な設定を確認",16,true));
        var todayText=Text("",15,true);todayText.TextWrapping=TextWrapping.Wrap;
        var reasonText=Text("",12,false,Muted);reasonText.TextWrapping=TextWrapping.Wrap;
        var syncText=Text("",11,false,Muted);syncText.TextWrapping=TextWrapping.Wrap;
        var summary=new StackPanel();Add(summary,todayText,reasonText,syncText);
        root.Children.Add(CardBox(summary));
        var resume=new CheckBox{Content="始業式の翌日から授業再開",IsChecked=prior?.ResumeNextDay??source.AutoAcademicResumeNextDay,Margin=new Thickness(0,4,0,4)};
        DataGrid Grid(System.Collections.IEnumerable rows,double height,params DataGridColumn[] cols)
        {
            var g=Table();g.CanUserDeleteRows=false;g.SelectionMode=DataGridSelectionMode.Single;g.ItemsSource=rows;
            g.MaxHeight=height;g.MinHeight=56;g.MinRowHeight=30;g.Margin=new Thickness(0,4,0,8);
            foreach(var col in cols)g.Columns.Add(col);return g;
        }
        // A date is picked without opening a cell editor, so the review state follows the picker itself.
        Action? datePicked=null;void DatePicked()=>w.Dispatcher.BeginInvoke(()=>datePicked?.Invoke());
        var number=Col("学期","Number");number.IsReadOnly=true;
        var tg=Grid(terms,125,number,DateCol("授業開始 / 始業式","Start",DatePicked));
        var wg=Grid(windows,165,Col("学期番号","Term"),ComboCol("考査種類","Kind",new[]{new Choice("final","期末"),new Choice("mid","中間")},"Id","Label"),DateCol("開始日","Start",DatePicked),DateCol("終了日","End",DatePicked),ComboCol("考査時程","ProfileId",profiles,"Id","Label"));
        var windowColumn=ComboCol("考査回","ExamId",Array.Empty<Choice>(),"Id","Label");
        var eg=Grid(exams,210,windowColumn,ComboCol("担当授業","GroupId",GroupChoices(),"Id","Label"),ComboCol("実施","Status",new[]{new Choice("unset","未設定"),new Choice("none","なし"),new Choice("scheduled","あり")},"Id","Label"),DateCol("実施日","Date",DatePicked),Col("時限","Period"),ComboCol("授業数","CountMode",new[]{new Choice("default","学校既定"),new Choice("yes","入れる"),new Choice("no","入れない")},"Id","Label"));
        var output=Text("",12,false,Muted);output.TextWrapping=TextWrapping.Wrap;
        var titleRows=new ObservableCollection<AcademicTitleRow>((prior?.TitleRules??AcademicRules.DefaultTitles.ToArray()).Select(r=>new AcademicTitleRow{Title=r.Title,Kind=r.Kind}));
        var titleGrid=Grid(titleRows,220,Col("予定名","Title"),ComboCol("行事の種類","Kind",AcademicRules.DefaultTitles.Select(r=>new Choice(r.Kind,r.Title)).ToArray(),"Id","Label"));
        AcademicTitleRule[] TitleRules(){var rules=titleRows.Select(r=>new AcademicTitleRule(r.Title.Trim(),r.Kind)).ToArray();AcademicRules.ValidateTitles(rules);return rules;}
        bool End()=>new[]{tg,wg,eg,titleGrid}.All(g=>g.CommitEdit(DataGridEditingUnit.Cell,true)&&g.CommitEdit(DataGridEditingUnit.Row,true));
        void RefreshWindows()=>windowColumn.ItemsSource=windows.Where(x=>x.Start.Trim()!="").Select(x=>new Choice(x.Id,$"{x.Term}学期 {(x.Kind=="mid"?"中間":"期末")} {x.Start}")).ToArray();
        RefreshWindows();
        wg.CellEditEnding+=(_,_)=>wg.Dispatcher.BeginInvoke(new Action(RefreshWindows));
        string Fingerprint()=>JsonSerializer.Serialize(new{terms,windows,exams,resume=resume.IsChecked,rules=titleRows});
        string initial=Fingerprint(),reviewed="";Action? refreshReview=null;
        void InvalidateReview(){reviewed="";refreshReview?.Invoke();}
        var finish=ProtectDraft(w,()=>{End();return initial!=Fingerprint();});
        var cached=googleState?.Snapshot;var selectedGoogle=googleState?.Session.SelectedIds.ToHashSet()??new HashSet<string>();
        var useGoogle=new CheckBox{Content="選択済みGoogleカレンダーの保存済み予定も候補に含める",IsEnabled=cached!=null&&selectedGoogle.Count>0,IsChecked=cached!=null&&selectedGoogle.Count>0};
        var candidateText=Text("",12,false,Muted);candidateText.TextWrapping=TextWrapping.Wrap;
        var timelineRows=new ObservableCollection<AcademicOverviewRow>();
        var overview=Grid(timelineRows,310,Col("学期","Term"),Col("対象","Scope"),Col("行事","Kind"),Col("開始 / 日付","Start"),Col("終了","End"),Col("判定","Status"));
        overview.IsReadOnly=true;overview.AutoGenerateColumns=false;
        foreach(var col in overview.Columns)col.Width=new DataGridLength(1,DataGridLengthUnitType.Star);
        var markers=Array.Empty<AcademicMarker>();
        var candidates=Array.Empty<AcademicCandidate>();
        bool candidatesValid=false;
        void RefreshCandidates()
        {
            candidatesValid=false;if(!End())throw new InvalidDataException("入力を確認してください。");var rules=TitleRules();
            var events=source.Events.Select(e=>new AcademicEvent("local","local",e.Id,e.Date+"|"+e.Time,e.Date,e.Title)).ToList();
            if(useGoogle.IsChecked==true&&cached!=null)
            {
                foreach(var e in cached.Events.Where(e=>selectedGoogle.Contains(e.CalendarId)))
                {
                    var kind=AcademicRules.MatchKind(e.Title,rules);
                    if(kind==null)continue;
                    string date=AcademicRules.EventDate(e.Start,e.End,e.AllDay,kind,TimeZoneInfo.Local);
                    if(string.CompareOrdinal(date,cached.From)<0||string.CompareOrdinal(date,cached.To)>0)continue;
                    var last=AcademicRules.EventDate(e.Start,e.End,e.AllDay,"final-end",TimeZoneInfo.Local);
                    events.Add(new AcademicEvent("google",e.CalendarId,e.Id,e.Start+"|"+e.End+"|"+e.Title,date,e.Title){CalendarEndDate=last});
                }
            }
            var inspect=source.Clone();inspect.AutoGoogleSelected=selectedGoogle;inspect.AutoGoogleEvents=events.Where(e=>e.Source=="google").ToArray();
            markers=AutomaticAcademic.Inspect(inspect,events,rules);
            // Scoped events are shown and applied by the engine, not silently promoted to a school-wide saved boundary.
            candidates=AcademicRules.Candidates(source,events.Where(e=>AcademicTitleParser.Parse(e.Title,rules) is {} m&&AcademicTitleParser.IsGlobal(m)),selectedGoogle,rules);candidatesValid=true;
            timelineRows.Clear();
            foreach(var group in markers.GroupBy(m=>new{m.Date,m.Kind,m.Scope,m.EndDate}).OrderBy(g=>g.Key.Date,StringComparer.Ordinal))
            {
                var m=group.First();
                string label=m.Kind switch{"final-start"=>"期末考査","final-end"=>"期末終了","mid-start"=>"中間考査","mid-end"=>"中間終了","term-start"=>"始業式",_=>"授業開始"};
                var end=m.EndDate??(m.Kind is "final-start" or "mid-start"?markers.Where(x=>x.Resolved&&x.Kind==m.Kind.Replace("-start","-end")&&(x.Scope==m.Scope||x.GradeIds==null)&&string.CompareOrdinal(x.Date,m.Date)>=0).OrderBy(x=>x.Date,StringComparer.Ordinal).FirstOrDefault()?.Date:null);
                var term=source.Terms.SingleOrDefault(t=>string.CompareOrdinal(m.Date,t.From)>=0&&string.CompareOrdinal(m.Date,t.To)<=0)?.Name;
                timelineRows.Add(new(){Term=term??"—",Scope=m.Scope is "" or "全校"?"全校":m.Scope,Kind=label,Start=m.Date,End=end??"—",Status=!m.Resolved?"学年要確認":m.Kind.EndsWith("-end")?"終了候補":(m.Kind is "final-start" or "mid-start")&&end==null?"終了未確認":"認識済み"});
            }
            var live=LessonEngine.Day(data,DateTime.Today,DateTime.Now);
            todayText.Text="本日 · "+(live.AcademicState is "exam" or "closed"?(live.VisibleLessons.Any(l=>l.Kind=="normal"&&l.State is "remaining" or "estimated")?"一部授業休止":"授業休止 / 考査期間"):live.AcademicState=="manual"?"日別指定":live.Configured?"通常時間割":"未判定");
            reasonText.Text=!data.AutoAcademicEnabled?"自動判定はOFFです。":!data.AutoAcademicContextReady?"出欠記録を読み込めないため自動判定を保留しています。":live.AcademicNote!=""?live.AcademicNote:markers.Any(m=>m.Kind=="final-start"&&m.Resolved)?"本日に適用される考査休止はありません。":"期末考査開始の候補が見つかっていません。";
            syncText.Text=(cached==null?"Google保存予定なし":$"Google最終取得 {cached.LastSuccessUtc.ToLocalTime():M/d HH:mm}")+$"　認識した予定 {markers.Length}件　学年要確認 {markers.Count(m=>!m.Resolved)}件";
            if(markers.Any(m=>m.GradeIds!=null)&&source.Grades.Any(g=>AcademicTitleParser.GradeOrdinal(g)==null))reasonText.Text+="　学年区分を照合できない登録学年があります。";
            candidateText.Text=(cached==null?"Google予定：未取得":$"Google保存済み範囲 {cached.From} ～ {cached.To} / {cached.LastSuccessUtc.ToLocalTime():yyyy-MM-dd HH:mm} / PC時刻帯 {TimeZoneInfo.Local.DisplayName}")
              +"\n"+(markers.Length==0?"一致する候補がありません。手動設定できます。":string.Join("\n",markers.Select(m=>m.Date+"  "+m.Event.Title+" ["+(m.Event.Source=="google"?"Googleカレンダー":"このアプリ")+"]"+(m.Resolved?"":" · 学年要確認"))))
              +"\n同期範囲外・未取得を行事なしと判断しません。保存済み境界は自動変更されません。";
            if(prior!=null){var boundaries=prior.Terms.SelectMany(t=>new[]{t.Start,t.Final?.Start,t.Final?.End}.Concat(t.Midterms.SelectMany(m=>new AcademicBoundary?[]{m.Start,m.End}))).OfType<AcademicBoundary>();
                var diff=AcademicRules.CompareSources(boundaries,candidates,s=>s.Source=="local"||useGoogle.IsChecked==true&&cached!=null&&selectedGoogle.Contains(s.SourceId)&&string.CompareOrdinal(s.Date,cached.From)>=0&&string.CompareOrdinal(s.Date,cached.To)<=0);
                if(diff.Length>0)candidateText.Text+="\n\n確定済み境界との差分（自動適用なし）\n"+string.Join("\n",diff.Select(x=>AcademicKindLabel(x.Kind)+" "+x.ApprovedDate+" → "+(x.CurrentDate==""?"—":x.CurrentDate)+" "+x.Status));}
            InvalidateReview();
        }
        useGoogle.Click+=(_,_)=>{try{RefreshCandidates();}catch(Exception){candidateText.Text="保存済み予定を判定できません。Googleを含めずに再確認してください。";candidates=Array.Empty<AcademicCandidate>();InvalidateReview();}};
        void InvalidateRules(){candidatesValid=false;InvalidateReview();}
        titleGrid.CellEditEnding+=(_,_)=>InvalidateRules();titleRows.CollectionChanged+=(_,_)=>InvalidateRules();
        var ruleActions=new WrapPanel();var removeRule=Btn("選択行を削除",()=>{if(End()&&titleGrid.SelectedItem is AcademicTitleRow row&&titleRows.Count>1)titleRows.Remove(row);});
        void RuleButtons()=>removeRule.IsEnabled=titleGrid.SelectedItem is AcademicTitleRow&&titleRows.Count>1;
        titleGrid.SelectionChanged+=(_,_)=>RuleButtons();titleRows.CollectionChanged+=(_,_)=>RuleButtons();RuleButtons();
        Add(ruleActions,Btn("別名を追加",()=>{if(!End()||titleRows.Count>=100)return;var row=new AcademicTitleRow();titleRows.Add(row);titleGrid.SelectedItem=row;titleGrid.ScrollIntoView(row);titleGrid.UpdateLayout();titleGrid.CurrentCell=new DataGridCellInfo(row,titleGrid.Columns[0]);titleGrid.Focus();titleGrid.BeginEdit();}),removeRule,Btn("候補を再抽出",()=>{try{RefreshCandidates();}catch(Exception ex){output.Text=ex is InvalidDataException?ex.Message:"候補を抽出できません。";}}));
        var rulePanel=new StackPanel();Add(rulePanel,Text("予定名と対応する行事を選択します。別名も登録できます。",12,false,Muted),titleGrid,ruleActions);
        var autoOptions=new StackPanel();Add(autoOptions,resume,useGoogle,rulePanel);
        var candidateDetails=new Expander{Header="認識した予定・出所",Content=new ScrollViewer{MaxHeight=230,Content=candidateText,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        RefreshCandidates();
        Add(root,Text("年間の自動判定",16,true),overview,candidateDetails,new Expander{Header="判定ルール・オプション",Content=autoOptions});
        void FillCandidates()
        {
            if(!End())return;
            if(!candidatesValid){output.Text="行事名規則を確認し候補を再抽出してください。";return;}
            // Fill independently when the term identity and date are unambiguous. Never infer a missing boundary from duration.
            var ordered=terms.OrderBy(t=>t.Number).ToArray();
            var first=candidates.Where(c=>c.Kind=="first-start").ToArray();
            if(ordered.Length>0&&ordered[0].Start.Trim()==""&&first.Length==1)ordered[0].Start=first[0].Date;
            var starts=candidates.Where(c=>c.Kind=="term-start"&&first.Length==1&&string.CompareOrdinal(c.Date,first[0].Date)>0).ToArray();
            if(starts.Length==ordered.Length-1&&first.Length==1)
                for(int i=1;i<ordered.Length;i++)if(ordered[i].Start.Trim()=="")ordered[i].Start=starts[i-1].Date;
            for(int i=0;i<ordered.Length;i++)
            {
                var t=ordered[i];if(t.Start.Trim()=="")continue;
                var nextStart=i+1<ordered.Length?ordered[i+1].Start.Trim():"";
                if(i+1<ordered.Length&&nextStart=="")continue;
                bool InTerm(string value)=>string.CompareOrdinal(value,t.Start.Trim())>=0&&(nextStart==""||string.CompareOrdinal(value,nextStart)<0);
                foreach(var f in windows.Where(x=>x.Term==t.Number))
                {
                    var begin=candidates.Where(c=>c.Kind==f.Kind+"-start"&&InTerm(c.Date)).ToArray();
                    if(f.Start.Trim()==""&&begin.Length==1)f.Start=begin[0].Date;
                    if(f.Start.Trim()==""||f.End.Trim()!="")continue;
                    var endings=candidates.Where(c=>c.Kind==f.Kind+"-end"&&InTerm(c.Date)&&string.CompareOrdinal(c.Date,f.Start.Trim())>=0).Select(c=>c.Date)
                        .Concat(markers.Where(m=>m.GradeIds==null&&m.Kind==f.Kind+"-start"&&m.Date==f.Start.Trim()&&m.EndDate!=null).Select(m=>m.EndDate!)).Distinct().ToArray();
                    if(endings.Length==1)f.End=endings[0];
                }
            }
            tg.Items.Refresh();wg.Items.Refresh();RefreshWindows();output.Text="空欄に候補を設定しました。日付と順序をプレビューで確認してください。";
        }
        var bar1=new WrapPanel();
        Add(bar1,Btn("候補で空欄を補う",FillCandidates),Btn("学期追加",()=>{if(!End()||terms.Count>=12)return;terms.Add(new(){Number=terms.Count+1});windows.Add(new(){Term=terms.Count,ProfileId=DefaultProfile()});RefreshWindows();}),Btn("最後の学期を削除",()=>{if(!End()||terms.Count<=1)return;int n=terms.Count;var ids=windows.Where(x=>x.Term==n).Select(x=>x.Id).ToHashSet();if(exams.Any(x=>ids.Contains(x.ExamId))){output.Text="先に対応する考査割当を整理してください。";return;}foreach(var x in windows.Where(x=>x.Term==n).ToArray())windows.Remove(x);terms.RemoveAt(n-1);RefreshWindows();}));
        var manualPanel=new StackPanel();Add(manualPanel,Text("学期境界",14,true),bar1,tg);
        var bar2=new WrapPanel();
        Add(bar2,Btn("中間考査を追加",()=>{if(!End())return;windows.Add(new(){Term=(tg.SelectedItem as AcademicTermRow)?.Number??1,Kind="mid",ProfileId=DefaultProfile()});}),Btn("期末考査を追加",()=>{if(!End())return;int n=(tg.SelectedItem as AcademicTermRow)?.Number??1;if(windows.Any(x=>x.Term==n&&x.Kind=="final")){output.Text="この学期の期末考査行は登録済みです。";return;}windows.Add(new(){Term=n,ProfileId=DefaultProfile()});}),Btn("選択考査回を削除",()=>{if(!End()||wg.SelectedItem is not AcademicWindowRow row)return;if(exams.Any(x=>x.ExamId==row.Id)){output.Text="先に対応する考査割当を整理してください。";return;}windows.Remove(row);RefreshWindows();}));
        Add(manualPanel,Text("考査期間・時程",14,true),bar2,wg);
        root.Children.Add(new Expander{Header="全校共通の期間を手動調整",Content=manualPanel});
        FillCandidates();initial=Fingerprint();
        var bar3=new WrapPanel();
        Add(bar3,Btn("未設定の担当授業を一覧に追加",()=>{if(!End())return;RefreshWindows();foreach(var x in windows.Where(x=>x.Start.Trim()!=""))foreach(var g in source.Groups)if(!exams.Any(e=>e.ExamId==x.Id&&e.GroupId==g.Id))exams.Add(new(){ExamId=x.Id,GroupId=g.Id});}),Btn("実施コマ追加",()=>{if(!End())return;RefreshWindows();var old=eg.SelectedItem as AcademicExamRow;exams.Add(new(){ExamId=old?.ExamId??(wg.SelectedItem as AcademicWindowRow)?.Id??"",GroupId=old?.GroupId??"",Status="scheduled"});}),Btn("選択割当を削除",()=>{if(End()&&eg.SelectedItem is AcademicExamRow row)exams.Remove(row);}));
        var examPanel=new StackPanel();Add(examPanel,bar3,eg);
        root.Children.Add(new Expander{Header="担当授業別の考査割当（"+exams.Count+"件）",Content=examPanel});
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
            var result=new AcademicPlan{ResumeNextDay=resume.IsChecked==true,TitleRules=TitleRules()};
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
            var saved=ReadAttendance();var next=AcademicSchedule.Approve(source,Build(),saved,DateTime.Now);
            RefreshAutomaticAcademicGoogle(next);AcademicSchedule.GuardApproval(source,next,saved,DateTime.Now);
            return next;
        }
        void Preview()
        {
            try
            {
                InvalidateReview();var next=Prepare();var days=AcademicSchedule.Derive(next)!;
                var start=SchoolData.ParseDate(next.YearFrom);var end=SchoolData.ParseDate(next.YearTo);var now=DateTime.Now;
                var before=LessonEngine.Count(source,start,end,now).ToDictionary(x=>x.GroupId);
                var after=LessonEngine.Count(next,start,end,now);
                output.Text="通常期間 "+days.Days.Count(x=>x.State=="normal")+"日 / 考査期間 "+days.Days.Count(x=>x.State=="exam")+"日 / 休止 "+days.Days.Count(x=>x.State=="closed")+"日 / 未判定 "+days.Days.Count(x=>x.State=="unresolved")+"日"
                    +"\n考査の有無未設定 "+AcademicSchedule.MissingDecisions(next).Length+"件\n"
                    +string.Join("\n",days.Issues.Concat(after.Select(x=>source.GroupName(x.GroupId)+"："+before[x.GroupId].Forecast+" → "+x.Forecast+"コマ")));
                reviewed=Fingerprint();
            }catch(Exception e){output.Text=e is InvalidDataException or FormatException or ArgumentException?e.Message:"プレビューできません。保存していません。";}finally{refreshReview?.Invoke();}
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
        var reviewStep=new ImportStep(2,"変更結果をプレビュー","授業時数の差分と未判定の期間を確認します。");var saveStep=new ImportStep(3,"確認して保存","最新のプレビューが必要です。");
        var previewDetails=new Expander{Header="プレビュー結果・授業時数の差分",Content=output,IsExpanded=false};var previewButton=ImportAction("プレビュー",()=>{Preview();previewDetails.IsExpanded=true;});var reviewBody=new StackPanel();Add(reviewBody,previewButton,previewDetails);reviewStep.Body.Children.Add(reviewBody);
        var actions=new WrapPanel();var saveButton=ImportAction("確認して保存",Save);Add(actions,saveButton,ImportAction("閉じる",w.Close,false));saveStep.Body.Children.Add(actions);Add(root,reviewStep.Card,saveStep.Card);
        refreshReview=()=>{bool ready=reviewed!=""&&reviewed==Fingerprint();reviewStep.SetState(ready?"確認済み":"プレビューが必要",!ready,ready);saveStep.SetState(ready?"確認して保存":"プレビュー後",ready,false);saveButton.IsEnabled=ready;FlowActionEmphasis(saveButton,ready);FlowActionEmphasis(previewButton,!ready);};
        foreach(var g in new[]{tg,wg,eg,titleGrid})g.BeginningEdit+=(_,_)=>InvalidateReview();
        terms.CollectionChanged+=(_,_)=>InvalidateReview();windows.CollectionChanged+=(_,_)=>InvalidateReview();exams.CollectionChanged+=(_,_)=>InvalidateReview();titleRows.CollectionChanged+=(_,_)=>InvalidateReview();resume.Click+=(_,_)=>InvalidateReview();useGoogle.Click+=(_,_)=>InvalidateReview();refreshReview();datePicked=()=>{RefreshWindows();refreshReview();};
        // Show validation messages even when the detailed result is folded.
        var validation=Text("",12,false,Muted);validation.TextWrapping=TextWrapping.Wrap;
        validation.MaxHeight=38;validation.TextTrimming=TextTrimming.CharacterEllipsis;
        validation.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=output});
        root.Children.Add(validation);
        w.Content=PageScroll(root);
        if(smoke)
        {
            Exception? failure=null;
            w.Loaded+=(_,_)=>w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                try{FillCandidates();Preview();if(reviewed==""||!output.Text.Contains("未判定")||!output.Text.Contains("コマ"))throw new InvalidOperationException("academic UI preview failed");
                    if(markers.Any(m=>m.GradeIds!=null)&&(!timelineRows.Any(r=>r.Scope!="全校"&&r.End!="—")||timelineRows.Count!=2))throw new InvalidOperationException("scoped academic overview failed");}
                catch(Exception ex){failure=ex;}finally{finish();}
            }));
            w.ShowDialog();if(failure!=null)throw failure;
        }
        else w.ShowDialog();
    }
}
