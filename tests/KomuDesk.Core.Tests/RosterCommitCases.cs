using KomuDesk.Core;
internal static class RosterCommitCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool b,string name){if(!b)throw new Exception(name);Console.WriteLine("PASS "+name);passed++;}
        void Reject(Action a,string name){try{a();}catch(InvalidDataException){Check(true,name);return;}throw new Exception(name);}
        var d=SchoolData.Empty(new DateTime(2026,4,1));SchoolSetup.Register(d,"架空","国語",new[]{"A","B"});
        var grade=d.Grades[0].Id;var cls=d.Classes[0].Id;
        var sheet=GenericRoster.ReadDelimited("番号\t氏名\tフリガナ\t備考\n1\t架空甲\tカクウコウ\t架空カナリア", '\t');
        var region=new RosterRegion(1,2,2,1,4,new(){{"number",1},{"name",2},{"reading",3},{"extra:備考",4}});
        var row=GenericRoster.Analyze(d,sheet,new[]{region},grade,cls).Rows.Single(r=>r.Status=="candidate");
        var selections=new[]{new RosterSelection(row,"adopt")};
        var before=System.Text.Json.JsonSerializer.Serialize(d);
        var plan=RosterCommit.Prepare(d,Array.Empty<RosterStudent>(),selections,d.YearFrom);
        Check(plan.Added==1&&plan.LinkedClasses==1&&plan.Students.Single().Extra!["備考"]=="架空カナリア","roster commit explicit extras and group linkage");
        Check(Attendance.Search(plan.Students,d.YearFrom,cls,"かくうこう").Length==1,"roster commit full reading search");
        Check(RosterCommit.Classify(d,plan.Students,new[]{row}).Single().Reason=="登録済み・変更なし","roster preview existing identical");
        Check(RosterCommit.Classify(d,plan.Students,new[]{row with{Name="架空別人"}}).Single().Status=="review","roster preview existing difference");
        Check(RosterCommit.Prepare(d,plan.Students,selections,d.YearFrom).Existing==1,"roster commit idempotent");
        Check(System.Text.Json.JsonSerializer.Serialize(d)==before&&!before.Contains("架空カナリア"),"roster commit no school data leakage");
        Reject(()=>RosterCommit.Prepare(d,plan.Students,new[]{new RosterSelection(row with{Name="架空別人"},"adopt")},d.YearFrom),"roster commit existing difference refused");
        Reject(()=>RosterCommit.Prepare(d,Array.Empty<RosterStudent>(),new[]{new RosterSelection(row,"unresolved")},d.YearFrom),"roster commit unresolved refused");
        Reject(()=>RosterCommit.Prepare(d,Array.Empty<RosterStudent>(),new[]{new RosterSelection(row with{Status="review"},"adopt")},d.YearFrom),"roster commit review cannot adopt");
        var held=RosterCommit.Prepare(d,Array.Empty<RosterStudent>(),new[]{new RosterSelection(row,"hold")},d.YearFrom);
        Check(held.Held==1&&held.Students.Count==0,"roster commit held not persisted");
        Reject(()=>RosterCommit.Prepare(d,Array.Empty<RosterStudent>(),selections,"2026-03-31"),"roster commit enrollment out of year");
        Check(RosterCommit.Prepare(d,plan.Students,new[]{new RosterSelection(row,"exclude")},d.YearFrom).Students.Single().Id==plan.Students.Single().Id,"roster commit exclusion does not delete existing");
        var removed=d.Clone();removed.Classes.RemoveAll(x=>x.Id==cls);Reject(()=>RosterCommit.GuardMaster(d,removed,plan.Students),"roster master referenced class deletion blocked");
        var renamed=d.Clone();renamed.Classes.Single(x=>x.Id==cls).Name="改称";RosterCommit.GuardMaster(d,renamed,plan.Students);Check(true,"roster master rename retains identity");
        return passed;
    }
}
