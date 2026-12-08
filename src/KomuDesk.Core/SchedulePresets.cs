namespace KomuDesk.Core;
public static class SchedulePresets
{
    private static List<Bell> Make(params (int n,string a,string z)[] values)=>
        values.Select(v=>new Bell{Number=v.n,Start=v.a,End=v.z}).ToList();
    public static void Apply(SchoolData data)
    {
        // Explicit caller action (or first launch only); do not silently change existing stores.
        var normal=Make((1,"08:25","09:15"),(2,"09:30","10:20"),(3,"10:30","11:20"),(4,"11:30","12:20"),(5,"13:10","14:00"),(6,"14:10","15:00"));
        var thursday=Make((1,"08:25","09:15"),(2,"09:30","10:20"),(3,"10:30","11:20"),(4,"11:30","12:20"),(5,"13:20","14:10"),(6,"14:20","15:10"));
        var exam=Make((2,"09:30","10:20"),(3,"10:35","11:35"),(4,"11:40","12:30"));
        // Keep extra periods if the existing schedule has them; validation rejects overlap.
        var extras=data.Bells.Where(b=>b.Number>6).ToList();
        normal.AddRange(extras);thursday.AddRange(extras.Select(b=>new Bell{Number=b.Number,Start=b.Start,End=b.End,Countable=b.Countable}));
        string Add(string name,List<Bell> bells,bool examOnly)
        {
            bool Same(BellProfile p)=>p.ExamOnly==examOnly&&p.Bells.Count==bells.Count&&p.Bells.OrderBy(b=>b.Number).Zip(bells.OrderBy(b=>b.Number)).All(x=>x.First.Number==x.Second.Number&&x.First.Start==x.Second.Start&&x.First.End==x.Second.End&&x.First.Countable==x.Second.Countable);
            var match=data.BellProfiles.FirstOrDefault(p=>(p.Name==name||p.Name.StartsWith(name+"（標準",StringComparison.Ordinal))&&Same(p));
            if(match!=null)return match.Id;
            string label=name;int i=1;while(data.BellProfiles.Any(p=>p.Name==label))label=name+"（標準"+i+++"）";
            var profile=new BellProfile{Name=label,ExamOnly=examOnly,Bells=bells};data.BellProfiles.Add(profile);return profile.Id;
        }
        data.Bells=normal;data.WeekdayProfiles[4]=Add("木曜時程",thursday,false);
        Add("考査",exam,true);data.Schema=3;data.Validate();
    }
}
