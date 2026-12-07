using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace KomuDesk.Core;

// Numbers and names are editable metadata, never reference keys.
public abstract class MasterNamed
{
    public int? Number {get;set;}
    public List<string> Aliases {get;set;}=new();
    [JsonIgnore] public string AliasText {get=>string.Join("、",Aliases);set=>Aliases=(value??"").Split(new[]{'、',',','，',';','；','\n'},StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).ToList();}
}
public sealed class ClassTemplate : MasterNamed
{
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="";
}
public sealed record MasterResolution(string? Id,string Status);
public static class SchoolMaster
{
    public static bool HasSettings(SchoolData d)=>d.CommonClasses.Count>0||d.Grades.Any(g=>g.Number!=null||g.Aliases.Count>0||g.UseCommonClasses)||d.Classes.Any(c=>c.Number!=null||c.Aliases.Count>0||c.TemplateId!="");
    private static string Norm(string s)=>s.Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant();
    private static bool ValidNumber(int? n)=>n==null||n is >=1 and <=9999;
    private static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    private static IEnumerable<string> Names(string name,MasterNamed x)=>new[]{name}.Concat(x.Aliases).Select(Norm).Distinct();
    private static void CheckNames<T>(IEnumerable<T> input,Func<T,string> name,string label) where T:MasterNamed
    {
        var rows=input.ToArray();
        Need(rows.All(x=>ValidNumber(x.Number)&&x.Aliases.Count<=30&&x.Aliases.All(a=>!string.IsNullOrWhiteSpace(a)&&a.Length<=80)&&!string.IsNullOrWhiteSpace(name(x))&&name(x).Length<=80),label+"の名称・番号・別名を確認してください。");
        var numbered=rows.Where(x=>x.Number.HasValue).Select(x=>x.Number).ToArray();Need(numbered.Distinct().Count()==numbered.Length,label+"の管理番号が重複しています。");
        Need(!rows.SelectMany((x,i)=>Names(name(x),x).Select(n=>(n,i))).GroupBy(x=>x.n).Any(g=>g.Select(x=>x.i).Distinct().Count()>1),label+"の名称または別名が重複しています。");
    }
    public static void Validate(SchoolData d)
    {
        if(!HasSettings(d)&&d.Schema<4)return; // preserve legacy layouts until explicitly migrated
        Need(d.Schema>=4,"共通マスタの保存形式を確認してください。");
        Need(d.Grades.Count<=100&&d.Classes.Count<=10000&&d.CommonClasses.Count<=100,"学年・組の上限を超えています。");
        CheckNames(d.Grades,g=>g.Name,"学年");CheckNames(d.CommonClasses,t=>t.Name,"共通組");
        Need(d.CommonClasses.All(t=>t.Number.HasValue&&!string.IsNullOrWhiteSpace(t.Id))&&d.CommonClasses.Select(t=>t.Id).Distinct().Count()==d.CommonClasses.Count,"共通組の番号・IDを確認してください。");
        foreach(var g in d.Grades){
            var rows=d.Classes.Where(c=>c.GradeId==g.Id).ToArray();CheckNames(rows,c=>c.Name,"組");
            if(!g.UseCommonClasses){Need(rows.All(c=>c.TemplateId==""),"個別設定の組に共通IDが残っています。");continue;}
            Need(d.CommonClasses.Count>0&&rows.Length==d.CommonClasses.Count,"共通組の構成が一致しません。基本設定で調整してください。");
            foreach(var t in d.CommonClasses){var matches=rows.Where(c=>c.TemplateId==t.Id).ToArray();Need(matches.Length==1,"共通組の対応を確認してください。");var c=matches[0];Need(c.Name==t.Name&&c.Number==t.Number&&c.Aliases.SequenceEqual(t.Aliases),"共通組の名称・番号は基本設定で変更してください。");}
        }
    }
    // Existing grade/class identities are never removed or re-parented by S0.
    public static void GuardTransition(SchoolData old,SchoolData next)
    {
        if(old.YearFrom!=next.YearFrom)return; // existing explicit year migration is separate
        if(old.Schema<4&&next.Schema<4)return;
        Need(old.Grades.All(g=>next.Grades.Any(n=>n.Id==g.Id))&&old.Classes.All(c=>next.Classes.Any(n=>n.Id==c.Id&&n.GradeId==c.GradeId)),"既存の学年・組の削除や所属変更はできません。履歴保護のため個別に確認してください。");
    }
    public static void AddDefaultGrades(SchoolData d)
    {
        Need(d.Grades.Count==0,"既存学年があるため初期6学年を上書きしません。");
        string[] names={"中学1年","中学2年","中学3年","高校1年","高校2年","高校3年"};
        for(int i=0;i<names.Length;i++){int n=i%3+1;string prefix=i<3?"中":"高";string kanji=new[]{"一","二","三"}[i%3];d.Grades.Add(new Grade{Name=names[i],Number=i+1,UseCommonClasses=d.CommonClasses.Count>0,Aliases=new(){prefix+n,prefix+kanji,(i<3?"J":"H")+n}});}
    }
    public static SchoolData Plan(SchoolData source)
    {
        var d=source.Clone();d.Schema=Math.Max(d.Schema,4);
        // Validate inputs prior to matching, without relying on row position.
        CheckNames(d.Grades,g=>g.Name,"学年");CheckNames(d.CommonClasses,t=>t.Name,"共通組");
        Need(d.CommonClasses.All(t=>t.Number.HasValue&&!string.IsNullOrWhiteSpace(t.Id))&&d.CommonClasses.Select(t=>t.Id).Distinct().Count()==d.CommonClasses.Count,"共通組の番号・IDを確認してください。");
        foreach(var g in d.Grades)
        {
            var rows=d.Classes.Where(c=>c.GradeId==g.Id).ToArray();
            CheckNames(rows,c=>c.Name,"組");
            if(!g.UseCommonClasses){foreach(var c in rows)c.TemplateId="";continue;}
            Need(d.CommonClasses.Count>0,"共通組を登録してください。");
            var assignments=new Dictionary<string,SchoolClass>();
            foreach(var c in rows)
            {
                ClassTemplate? target=null;
                if(c.TemplateId!="")target=d.CommonClasses.SingleOrDefault(t=>t.Id==c.TemplateId);
                else {
                    var byNumber=c.Number.HasValue?d.CommonClasses.Where(t=>t.Number==c.Number).ToArray():Array.Empty<ClassTemplate>();
                    var byName=d.CommonClasses.Where(t=>Names(t.Name,t).Intersect(Names(c.Name,c)).Any()).ToArray();
                    Need(byNumber.Length<=1&&byName.Length<=1&&(byNumber.Length==0||byName.Length==0||byNumber[0].Id==byName[0].Id),"組番号と名称の対応が曖昧です。個別設定で確認してください。");
                    // A known number contradicting a name match requires explicit adjustment.
                    Need(c.Number==null||byName.Length==0||byName[0].Number==c.Number,"既存組番号と共通組名称が一致しません。");
                    target=byNumber.FirstOrDefault()??byName.FirstOrDefault();
                }
                Need(target!=null,"共通組に対応しない既存クラスがあります。個別設定を維持するか番号・名称を調整してください。");
                Need(assignments.TryAdd(target!.Id,c),"複数の既存クラスが同じ共通組に対応します。");
            }
            foreach(var t in d.CommonClasses)
            {
                if(!assignments.TryGetValue(t.Id,out var c)){c=new SchoolClass{GradeId=g.Id};d.Classes.Add(c);}
                c.TemplateId=t.Id;c.Number=t.Number;c.Name=t.Name;c.Aliases=t.Aliases.ToList();
            }
        }
        GuardTransition(source,d);d.Validate();return d;
    }
    private static MasterResolution Resolve<T>(IEnumerable<T> rows,Func<T,string> id,Func<T,string> name,string? number,string? label) where T:MasterNamed
    {
        var values=rows.ToArray();bool hasNumber=!string.IsNullOrWhiteSpace(number),hasName=!string.IsNullOrWhiteSpace(label);
        if(!hasNumber&&!hasName)return new(null,"未指定");
        int n=0;if(hasNumber&&(!int.TryParse(Norm(number!),NumberStyles.None,CultureInfo.InvariantCulture,out n)||!ValidNumber(n)))return new(null,"番号不正");
        var num=hasNumber?values.Where(x=>x.Number==n).ToArray():values;
        var named=hasName?values.Where(x=>Names(name(x),x).Contains(Norm(label!))).ToArray():values;
        if(hasNumber&&hasName&&(num.Length==0||named.Length==0||!num.Intersect(named).Any()))return new(null,"番号・名称不一致");
        var matches=num.Intersect(named).ToArray();
        return matches.Length==1?new(id(matches[0]),"一致"):new(null,matches.Length==0?"未登録":"要確認");
    }
    public static MasterResolution ResolveGrade(SchoolData d,string? number,string? name)=>Resolve(d.Grades,g=>g.Id,g=>g.Name,number,name);
    public static MasterResolution ResolveClass(SchoolData d,string gradeId,string? number,string? name)=>Resolve(d.Classes.Where(c=>c.GradeId==gradeId),c=>c.Id,c=>c.Name,number,name);
}
