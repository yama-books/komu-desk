using KomuDesk.Core;
internal static class AcademicCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        void Reject(Action a,string label){try{a();}catch(InvalidDataException){Check(true,label);return;}throw new Exception(label);}
        var d=SchoolData.Empty(new DateTime(2026,4,1));
        var p=new BellProfile{Name="架空考査",ExamOnly=true,Bells=new(){new Bell{Number=2,Start="09:30",End="10:20"}}};d.BellProfiles.Add(p);
        AcademicEvent Event(string date,string title,string id,string source="local",string sourceId="local")=>new(source,sourceId,id,"r1",date,title);
        var inputs=new[]{Event("2026-04-07"," 授業 開始 ","a"),Event("2026-04-07","授業開始","b","google","chosen"),Event("2026-04-08","授業開始","c","google","not-chosen"),Event("2026-04-09","授業開始予定","d"),Event("2026-04-01","始業式","e")};
        var candidates=AcademicRules.Candidates(d,inputs,new HashSet<string>{"chosen"});
        Check(candidates.Length==2,"academic exact titles and selected source");
        Check(candidates.Single(c=>c.Kind=="first-start").Sources.Length==2,"academic duplicate provenance");
        Check(AcademicRules.Candidates(d,inputs,new HashSet<string>()).Single(c=>c.Kind=="first-start").Sources.Length==1,"academic offline local only");
        AcademicBoundary B(string date,string kind)=>new(date,kind,Array.Empty<AcademicEvent>());
        AcademicExamWindow W(string id,string start,string? end,bool final=true)=>new(id,B(start,final?"final-start":"mid-start"),end==null?null:B(end,final?"final-end":"mid-end"),p.Id);
        var first=AcademicRules.Confirm(candidates.Single(c=>c.Kind=="first-start"));
        var t1=new AcademicTermPlan(first,W("f1","2026-07-01","2026-07-04"),new[]{W("m1","2026-05-20","2026-05-22",false)});
        var t2=new AcademicTermPlan(B("2026-09-01","term-start"),W("f2","2026-12-01","2026-12-04"),Array.Empty<AcademicExamWindow>());
        var t3=new AcademicTermPlan(B("2027-01-08","term-start"),W("f3","2027-03-01","2027-03-04"),Array.Empty<AcademicExamWindow>());
        var snapshot=System.Text.Json.JsonSerializer.Serialize(d);
        var preview=AcademicRules.Preview(d,new[]{t1,t2,t3});
        string State(AcademicPreview v,string date)=>v.Days.Single(x=>x.Date==date).State;
        Check(State(preview,"2026-04-06")=="closed"&&State(preview,"2026-04-07")=="normal","academic first teaching day inclusive");
        Check(State(preview,"2026-05-20")=="exam"&&State(preview,"2026-05-22")=="exam"&&State(preview,"2026-05-23")=="normal","academic midterm no extended closure");
        Check(State(preview,"2026-07-01")=="exam"&&State(preview,"2026-07-04")=="exam"&&State(preview,"2026-07-05")=="closed","academic final inclusive");
        Check(State(preview,"2026-08-31")=="closed"&&State(preview,"2026-09-01")=="normal","academic resume same day");
        var delayed=AcademicRules.Preview(d,new[]{t1,t2,t3},true);
        Check(State(delayed,"2026-09-01")=="closed"&&State(delayed,"2026-09-02")=="normal","academic resume next day");
        Check(State(preview,"2027-03-31")=="closed"&&preview.Days.Length==365,"academic year end");
        var missing=AcademicRules.Preview(d,new[]{t1 with{Final=W("f1","2026-07-01",null)},t2,t3});
        Check(State(missing,"2026-07-01")=="unresolved"&&State(missing,"2026-08-01")=="unresolved"&&missing.Issues.Length>0,"academic missing end not closed");
        var noStart=AcademicRules.Preview(d,new[]{t1 with{Start=null},t2,t3});
        Check(State(noStart,"2026-04-01")=="unresolved"&&State(noStart,"2026-07-01")=="unresolved","academic missing first start not inferred");
        var noNext=AcademicRules.Preview(d,new[]{t1,t2 with{Start=null},t3});
        Check(State(noNext,"2026-07-05")=="unresolved","academic missing next start not closed");
        Reject(()=>AcademicRules.Preview(d,new[]{t1 with{Start=B("2026-04-01","term-start")},t2,t3}),"academic April ceremony not first teaching");
        Reject(()=>AcademicRules.Preview(d,new[]{t1 with{Final=W("f1","2026-07-05","2026-07-01")},t2,t3}),"academic reversed exam refused");
        Reject(()=>AcademicRules.Preview(d,new[]{t1 with{Final=W("f1","2026-07-01","2026-09-01")},t2,t3}),"academic exam next term conflict");
        Reject(()=>AcademicRules.Preview(d,new[]{t1 with{Midterms=new[]{W("m1","2026-05-20","2026-05-22",false),W("m2","2026-05-21","2026-05-23",false)}},t2,t3}),"academic overlapping exams refused");
        Reject(()=>AcademicRules.Preview(d,new[]{t1 with{Final=W("f1","2027-01-08","2027-01-09")},t2 with{Start=null,Final=null},t3}),"academic nonadjacent term conflict");
        Reject(()=>AcademicRules.Preview(d,new[]{t1 with{Final=W("f1","2026-04-07","2026-04-07"),Midterms=Array.Empty<AcademicExamWindow>()}}),"academic same day start and stop refused");
        Check(AcademicRules.EventDate("2026-07-01","2026-07-05",true,"final-end",TimeZoneInfo.Utc)=="2026-07-04","academic exclusive all-day end");
        var japan=TimeZoneInfo.CreateCustomTimeZone("JST-test",TimeSpan.FromHours(9),"JST","JST");
        Check(AcademicRules.EventDate("2026-04-06T23:00:00Z","2026-04-07T01:00:00Z",false,"first-start",japan)=="2026-04-07","academic timed event school date");
        var custom=AcademicRules.ParseTitles("通常授業初日\tfirst-start");
        Check(AcademicRules.Candidates(d,new[]{Event("2026-04-07","通常授業初日","z")},new HashSet<string>(),custom).Length==1,"academic custom title");
        Reject(()=>AcademicRules.ParseTitles("授業開始\tfirst-start\n授業 開始\tterm-start"),"academic duplicate normalized title rejected");
        var moved=AcademicRules.Candidates(d,new[]{Event("2026-04-08","授業開始","a")},new HashSet<string>());
        var diffs=AcademicRules.CompareSources(new[]{first},moved,s=>s.Source=="local");
        Check(diffs.Any(x=>x.CurrentDate=="2026-04-08"&&x.Status=="変更候補")&&diffs.Any(x=>x.Status=="未取得・対象外"),"academic moved source and unavailable source distinguished");
        Check(AcademicRules.CompareSources(new[]{first},Array.Empty<AcademicCandidate>(),s=>false).All(x=>x.Status=="未取得・対象外"),"academic unavailable not deletion");
        Check(System.Text.Json.JsonSerializer.Serialize(d)==snapshot,"academic preview no school data mutation");
        return passed;
    }
}
