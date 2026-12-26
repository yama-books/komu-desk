using KomuDesk.Core;

namespace KomuDesk.Desktop;

internal static class DemoData
{
    public static SchoolData Create(DateTime today)
    {
        var d = SchoolData.Empty(today);
        var grade = new Grade { Name = "高1" }; d.Grades.Add(grade);
        var subject = new Subject { Name = "古文" }; d.Subjects.Add(subject);
        foreach (var (name,color) in new[] { ("A組","#DDE5EF"), ("B組","#EAD9D9"), ("C組","#E9DFCF") })
        {
            var c = new SchoolClass { Name=name, Color=color, GradeId=grade.Id }; d.Classes.Add(c);
            d.Groups.Add(new TeachingGroup { ClassId=c.Id, SubjectId=subject.Id });
        }
        for (int day = 1; day <= 6; day++)
        {
            d.Timetables[0].Slots.Add(new Slot { Day=day, Period=1, GroupId=d.Groups[(day-1)%3].Id });
            d.Timetables[0].Slots.Add(new Slot { Day=day, Period=3, GroupId=d.Groups[day%3].Id });
            d.Timetables[0].Slots.Add(new Slot { Day=day, Period=5, GroupId=d.Groups[(day+1)%3].Id });
        }
        d.Events.Add(new LocalEvent { Date=SchoolData.Iso(today), Title="校内行事（架空）" });
        d.Events.Add(new LocalEvent { Date=SchoolData.Iso(today), Time="15:30", Title="打ち合わせ（架空）" });
        d.Tasks.Add(new Todo { Title="配布資料の準備", Due=SchoolData.Iso(today) });
        d.Tasks.Add(new Todo { Title="教材の確認" });
        d.Validate(); return d;
    }
    // Fictional colleagues around the demo timetable.
    public static StaffBook Staff(SchoolData d)
    {
        string Class(int n)=>"1"+"ABC"[((n%3)+3)%3];
        StaffTeacher Teacher(string name,string subject,params (int Period,int Shift)[] lessons)=>new(){Name=name,Subject=subject,Slots=Enumerable.Range(1,6).SelectMany(day=>lessons.Select(l=>new StaffSlot{Day=day,Period=l.Period,Label=Class(day+l.Shift)})).ToList()};
        var me=Teacher("架空 自分","国語",(1,-1),(3,0),(5,1));me.Slots.Add(new(){Day=3,Period=4,Label="教科会",Kind="duty"});
        var book=new StaffBook{YearFrom=d.YearFrom,MeId=me.Id,Teachers=new(){me,Teacher("見本 花","数学",(2,1),(4,-1)),Teacher("見本 空","英語",(2,0),(3,1)),Teacher("見本 風","国語",(1,1),(6,0))}};
        var part=new StaffTeacher{Name="見本 海",Subject="国語",Note="火・木のみ",Slots=new(){new(){Day=2,Period=2,Label="1C"},new(){Day=4,Period=4,Label="1B"}}};
        foreach(int day in new[]{1,3,5,6})for(int n=1;n<=6;n++)part.Slots.Add(new(){Day=day,Period=n,Kind="off"});book.Teachers.Add(part);book.Validate();return book;
    }
}
