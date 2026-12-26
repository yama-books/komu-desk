using System.IO.Compression;
using KomuDesk.Core;

// Fictional names and classes only.
internal static class StaffSwapCases
{
    private static int passed;
    private static void Equal<T>(T actual,T expected,string label)
    {
        if(!EqualityComparer<T>.Default.Equals(actual,expected))throw new Exception($"{label}: expected {expected}, got {actual}");
        Console.WriteLine("PASS "+label);passed++;
    }
    private static void Refuse<T>(Action action,string label) where T:Exception
    {
        try{action();}catch(T){Console.WriteLine("PASS "+label);passed++;return;}
        throw new Exception("Expected refusal: "+label);
    }
    // Rows of text; "#" is an empty grey cell. Styles: 0 plain, 1 grey, 2 white fill.
    private static string Sheet(string[][] rows,params string[] merges)
    {
        var xml=new System.Text.StringBuilder("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for(int r=0;r<rows.Length;r++)
        {
            xml.Append($"<row r=\"{r+1}\">");
            for(int c=0;c<rows[r].Length;c++){var at=LessonReports.ExcelColumn(c+1)+(r+1);var v=rows[r][c];xml.Append(v=="#"?$"<c r=\"{at}\" s=\"1\"/>":v==""?$"<c r=\"{at}\" s=\"2\"/>":$"<c r=\"{at}\" t=\"inlineStr\"><is><t>{v}</t></is></c>");}
            xml.Append("</row>");
        }
        xml.Append("</sheetData>");if(merges.Length>0)xml.Append("<mergeCells>"+string.Concat(merges.Select(m=>$"<mergeCell ref=\"{m}\"/>"))+"</mergeCells>");
        return xml.Append("</worksheet>").ToString();
    }
    private static string Workbook(string dir,params (string Name,string Xml)[] sheets)
    {
        var path=Path.Combine(dir,Guid.NewGuid().ToString("N")+".xlsx");using var zip=ZipFile.Open(path,ZipArchiveMode.Create);
        void Put(string name,string text){using var w=new StreamWriter(zip.CreateEntry(name).Open());w.Write(text);}
        const string m="xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"",r="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        Put("xl/workbook.xml",$"<workbook {m} xmlns:r=\"{r}\"><sheets>"+string.Concat(sheets.Select((s,i)=>$"<sheet name=\"{s.Name}\" sheetId=\"{i+1}\" r:id=\"r{i+1}\"/>"))+"</sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"+string.Concat(sheets.Select((s,i)=>$"<Relationship Id=\"r{i+1}\" Type=\"{r}/worksheet\" Target=\"worksheets/sheet{i+1}.xml\"/>"))+"</Relationships>");
        Put("xl/styles.xml",$"<styleSheet {m}><fills><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF808080\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor theme=\"0\"/></patternFill></fill></fills><cellXfs><xf numFmtId=\"0\" fillId=\"0\"/><xf numFmtId=\"0\" fillId=\"2\"/><xf numFmtId=\"0\" fillId=\"3\"/></cellXfs></styleSheet>");
        for(int i=0;i<sheets.Length;i++)Put($"xl/worksheets/sheet{i+1}.xml",sheets[i].Xml);return path;
    }
    // Subject, role, name, then Monday to Friday with four periods, then a remark.
    private static string[] Row(string subject,string role,string name,string note,params string[] days)=>new[]{subject,role,name}.Concat(days.SelectMany(d=>d.Split(','))).Append(note).ToArray();
    private static string[][] Table(params string[][] teachers)
    {
        var days=new[]{"","",""}.Concat(new[]{"月曜日","火曜日","水曜日","木曜日","金曜日"}.SelectMany(d=>new[]{d,"","",""})).Append("備考").ToArray();
        return new[]{new[]{"架空の授業時間割"},days,new[]{"","",""}.Concat(Enumerable.Range(0,20).Select(i=>(i%4+1).ToString())).ToArray()}.Concat(teachers).ToArray();
    }
    private static readonly string[] Merges={"D2:G2","H2:K2","L2:O2","P2:S2","T2:W2"};
    private static readonly string[][] Staff=
    {
        Row("国語","ⅠA","架空 自分","","ⅠA,,ⅠB,","ⅠA,,ⅠB,","ⅠA,教課会,ⅠB,","ⅠA,,ⅠB,","ⅠA,,ⅠB,"),
        Row("数学","-","架空 花子","","ⅠB,,,","ⅠC,ⅠA,,","#,#,#,#",",IA,,",",,,ⅠA"),
        Row("国語","主任","架空 太郎","放課後は会議","ⅠC,,ⅠC,","ⅠC,,,",",,,ⅠHR",",,,",",,,"),
        Row("英語","-","架空 次郎","",",,,",",,,","ⅠC,,,ⅠＡ",",,,",",,,"),
        Row("養護","-","架空 三子","",",,,",",,,",",,,",",,,",",,,")
    };
    public static int Run()
    {
        passed=0;var dir=Path.Combine(Path.GetTempPath(),"komu-staff-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{Labels();var book=Import(dir);Exchange(book);Three();Large();}finally{Directory.Delete(dir,true);}
        return passed;
    }
    private static void Labels()
    {
        Equal(ClassLabel.Same("ⅡE","Ⅱ E")&&ClassLabel.Same("ⅡE","IIE")&&ClassLabel.Same("ⅡＥ","ⅡE")&&ClassLabel.Same("1年A組","1-A"),true,"class written in several ways");
        Equal(ClassLabel.Same("ⅡE","ⅢE")||ClassLabel.Same("ⅠE","ⅡE")||ClassLabel.Same("ⅡE","ⅡE理")||ClassLabel.Same("一E","二E"),false,"different classes stay different");
        Equal(string.Join(",",new[]{"ⅠA","三者会","ⅠHR","社会","×","三道徳","研究日"}.Select(StaffImport.KindOf)),"lesson,duty,duty,lesson,off,lesson,off","kinds of cells");
    }
    private static StaffBook Import(string dir)
    {
        var sheets=StaffImport.Read(Workbook(dir,("専任",Sheet(Table(Staff),Merges)),("説明",Sheet(new[]{new[]{"架空の説明"}}))));
        Equal(sheets.Length,1,"only the timetable sheet is read");Equal((sheets[0].NameColumn,sheets[0].SubjectColumn,sheets[0].RoleColumn),(3,1,2),"name, subject and role columns");
        var built=StaffImport.Build(sheets,"2026-04-01");var book=built.Book;var me=book.Teachers[0];
        Equal(book.Teachers.Count,5,"every teacher is read");Equal(string.Join(",",me.Slots.Where(s=>s.Day==3).Select(s=>s.Period+s.Label+s.Kind)),"1ⅠAlesson,2教課会duty,3ⅠBlesson","periods under merged day names");
        Equal(book.Teachers[1].Slots.Count(s=>s.Day==3&&s.Kind=="off"),4,"grey cells are unavailable");Equal(book.Teachers[3].Slots.Count(s=>s.Kind=="off"),0,"white cells are free");Equal(book.Teachers[2].Note,"放課後は会議","remark column");
        Refuse<InvalidDataException>(()=>book.Validate(),"own name is required");book.MeId=me.Id;book.Validate();
        Equal(StaffImport.Build(sheets,"2026-04-01",shadedOff:false).Book.Teachers[1].Slots.Any(s=>s.Kind=="off"),false,"grey cells can be ignored");
        Equal(StaffImport.Build(sheets,"2026-04-01",kinds:new Dictionary<string,string>{["教課会"]="lesson"}).Book.Teachers[0].Slots.Count(s=>s.Kind=="duty"),0,"kind can be corrected");

        // Two printed pages: headings repeat, and part-time teachers follow on another sheet.
        var pages=StaffImport.Read(Workbook(dir,("一",Sheet(Table(Staff[..2]).Concat(Table(Staff[2..4])).ToArray(),Merges)),("二",Sheet(Table(Staff[4..]),Merges))));
        var again=StaffImport.Build(pages,"2026-04-01",previous:book).Book;Equal(again.Teachers.Count,5,"repeated headings and a second sheet");Equal(again.MeId,me.Id,"the same person is recognised in a new table");
        var titled=Table(Staff[..2]).Concat(Table(Staff[2..])).ToArray();Equal(StaffImport.Build(StaffImport.Read(Workbook(dir,("一",Sheet(titled,Merges.Append("A6:X6").ToArray())))),"2026-04-01").Book.Teachers.Count,5,"a title merged across the page is not a teacher");
        var other=Staff[1].ToArray();other[3]="ⅠC";Refuse<InvalidDataException>(()=>StaffImport.Build(StaffImport.Read(Workbook(dir,("一",Sheet(Table(Staff),Merges)),("二",Sheet(Table(other),Merges)))),"2026-04-01"),"two versions of one teacher");
        Refuse<InvalidDataException>(()=>StaffImport.Read(Workbook(dir,("一",Sheet(new[]{new[]{"架空"}})))),"workbook without a timetable");
        return book;
    }
    private static void Exchange(StaffBook book)
    {
        var monday=new DateTime(2026,5,11);var d=SchoolData.Empty(monday);SchedulePresets.Apply(d);
        var grade=new Grade{Name="Ⅰ"};var a=new SchoolClass{Name="A",GradeId=grade.Id};var b=new SchoolClass{Name="B",GradeId=grade.Id};var subject=new Subject{Name="架空国語"};
        d.Grades.Add(grade);d.Classes.AddRange(new[]{a,b});d.Subjects.Add(subject);d.Groups.AddRange(new[]{new TeachingGroup{ClassId=a.Id,SubjectId=subject.Id},new TeachingGroup{ClassId=b.Id,SubjectId=subject.Id}});
        for(int day=1;day<=5;day++)foreach(var (p,g) in new[]{(1,0),(3,1)})d.Timetables[0].Slots.Add(new Slot{Day=day,Period=p,GroupId=d.Groups[g].Id});d.Validate();
        var now=monday.AddHours(7);var board=new SwapBoard(d,book,now);string Show(IEnumerable<SwapOption> x)=>string.Join(" ",x.Select(o=>o.Partner.Name[^2..]+(o.ToDate is DateTime t?(int)t.DayOfWeek:0)+"-"+o.ToPeriod+(o.Blocked==""?"":"x")));

        // Tuesday 1, class A. Hanako teaches C then; Jiro has A on Wednesday 4.
        Equal(Show(board.Swaps(monday.AddDays(1),1,monday)),"花子2-2x 次郎3-4 花子4-2x 花子5-4x","periods of the same class");
        Equal(Show(board.Swaps(monday,1,monday)),"花子2-2x 次郎3-4 花子4-2x 花子5-4x","partner busy at the first period");
        Equal(Show(board.Swaps(monday.AddDays(3),1,monday)),"花子2-2 次郎3-4 花子4-2 花子5-4","every free exchange, also on the same day");
        Equal(board.Swaps(monday.AddDays(1),2,monday).Length,0,"an empty period cannot be moved");Equal(board.WhyNotMovable(monday.AddDays(2),2)!=null,true,"a meeting cannot be moved");
        Equal(string.Join(",",board.Covers(monday.AddDays(3),1).Select(o=>o.Partner.Name[^2..])),"花子,太郎,次郎","covers: at school that day, same subject, same class, then the lighter day");
        Equal(string.Join(",",board.Covers(monday.AddDays(2),1).Select(o=>o.Partner.Name[^2..])),"太郎","unavailable, busy and non-teaching people are left out");
        var choices=board.Swaps(monday.AddDays(3),1,monday);Equal(choices[0].Cautions.Count,0,"no caution on a working day");Equal(choices[1].Cautions.Single().Contains("出勤日"),true,"caution on a day without lessons");

        // Thursday 1 against Hanako's Tuesday 2.
        var plan=board.Plan(choices[0]);string Counts(SwapPlan p)=>string.Join(" ",p.Counts.Take(3).Select(c=>$"{c.Title}:{c.Before[0]}>{c.After[0]},{c.Before[1]}>{c.After[1]}"));
        Equal(Counts(plan),"5/12:2>3,2>1 5/14:2>1,1>2 5/11の週:10>10,5>5","lessons of both teachers before and after");
        var term=plan.Counts[^1];Equal(term.Title.EndsWith("のⅠA")&&term.Before.SequenceEqual(term.After)&&term.Before[0]>20&&term.Before[1]>10,true,"an exchange keeps the lessons of the class");
        string State(SchoolData x,int day,int p)=>LessonEngine.Day(x,monday.AddDays(day),now).Lessons.SingleOrDefault(l=>l.Period==p)?.State??"-";
        Equal(State(plan.Data,3,1)+State(plan.Data,1,2)+State(d,3,1)+State(d,1,2),"cancelledremainingremaining-","own timetable follows the exchange");plan.Data.Validate();plan.Book.Validate();
        Equal(System.Text.Json.JsonSerializer.Serialize(plan.Data).Contains("架空 花子"),false,"no colleague's name in the ordinary data");
        var next=new SwapBoard(plan.Data,plan.Book,now);var hanako=plan.Book.Teachers[1];
        Equal(next.At(hanako,monday.AddDays(3),1)?.Label,"ⅠA","partner has the lesson now");Equal(next.At(hanako,monday.AddDays(1),2),null,"partner's period is free now");Equal(next.At(hanako,monday.AddDays(8),2)?.Label,"ⅠA","other weeks are unchanged");
        Equal(next.Swaps(monday.AddDays(4),1,monday).Any(o=>o.Partner.Id==hanako.Id&&o.ToDate==monday.AddDays(1)),false,"an exchanged period is not offered again");

        // The received period moves on once more; the first exchange waits for the second to be undone.
        var second=next.Plan(next.Swaps(monday.AddDays(1),2,monday).Single(o=>o.Partner.Name.EndsWith("次郎")));
        Refuse<InvalidOperationException>(()=>SwapBoard.Undo(second.Data,second.Book,plan.Swap.Id),"undo in order");
        var back=SwapBoard.Undo(second.Data,second.Book,second.Swap.Id);back=SwapBoard.Undo(back.Data,back.Book,plan.Swap.Id);
        Equal(System.Text.Json.JsonSerializer.Serialize(back.Data),System.Text.Json.JsonSerializer.Serialize(d),"undo restores the timetable");Equal(back.Book.Swaps.Count,0,"undo removes the record");
        var edited=plan.Data.Clone();edited.Changes.RemoveAll(c=>c.Date==SchoolData.Iso(monday.AddDays(1)));Refuse<InvalidOperationException>(()=>SwapBoard.Undo(edited,plan.Book,plan.Swap.Id),"undo never overwrites a later change");
        var held=plan.Data.Clone();LessonEngine.Confirm(held,LessonEngine.Day(held,monday.AddDays(1),monday.AddDays(2)).Lessons.Single(l=>l.Period==2),true,"");Refuse<InvalidOperationException>(()=>SwapBoard.Undo(held,plan.Book,plan.Swap.Id),"undo never removes a record");
        Equal(new SwapBoard(held,plan.Book,now).WhyNotMovable(monday.AddDays(1),2)!=null,true,"a recorded lesson cannot be moved");

        var cover=board.Plan(board.Covers(monday.AddDays(3),1).Single(o=>o.Partner.Name.EndsWith("太郎")));Equal(Counts(cover).StartsWith("5/14:2>1,0>1 5/11の週:10>9,3>4"),true,"a cover adds to the other teacher");Equal((cover.Counts[^1].Before[0]-cover.Counts[^1].After[0],cover.Counts[^1].After[1]),(1,1),"a cover changes the lessons of the class");
        Equal(SwapBoard.Slip(new[]{plan.Swap,cover.Swap}).Rows.Count,3,"rows of the change slip");Equal(SwapBoard.Message(plan.Swap).Split('\n').Length,3,"message to the partner");

        // The school calendar applies to everyone.
        var closed=d.Clone();closed.Days.Add(new DayChange{Date=SchoolData.Iso(monday.AddDays(2)),Closed=true});var quiet=new SwapBoard(closed,book,now);
        Equal(Show(quiet.Swaps(monday,1,monday)),"花子2-2x 花子4-2x 花子5-4x","closed day has no lessons");
        var moved=d.Clone();moved.Days.Add(new DayChange{Date=SchoolData.Iso(monday.AddDays(2)),Weekday=4});Equal(new SwapBoard(moved,book,now).At(hanako,monday.AddDays(2),2)?.Label,"IA","a day that runs on another weekday's timetable");

        // On a day away nothing comes back to me, and a lesson ahead is not exchanged for one already over.
        var gone=book.Clone();gone.Away.Add(SchoolData.Iso(monday.AddDays(1)));Equal(Show(new SwapBoard(d,gone,now).Swaps(monday.AddDays(3),1,monday)),"花子2-2x 次郎3-4 花子4-2 花子5-4","no exchange into a day away");
        Equal(string.Join(" ",new SwapBoard(d,gone,now).Uncovered().Select(x=>(int)x.Date.DayOfWeek+"-"+x.Period+x.Label)),"2-1ⅠA 2-3ⅠB","lessons left on a day away");Equal(new SwapBoard(d,gone,now.AddDays(2)).Uncovered().Length,0,"a day away that is over");
        Equal(Show(new SwapBoard(d,book,now.AddDays(2)).Swaps(monday.AddDays(3),1,monday)),"次郎3-4 花子4-2 花子5-4","past days are not offered");
        // Without an own timetable only the record is kept.
        var empty=d.Clone();empty.Timetables[0].Slots.Clear();var bare=new SwapBoard(empty,book,now);var only=bare.Plan(bare.Swaps(monday.AddDays(3),1,monday)[0]);
        Equal(only.InTimetable||only.Data.Changes.Count>0,false,"no change without an own timetable");Equal(Counts(only),Counts(plan),"counts come from the staff timetable");Equal(SwapBoard.Undo(only.Data,only.Book,only.Swap.Id).Book.Swaps.Count,0,"record alone can be undone");
    }
    // As many people as a real school: every candidate must hold when it is checked as a whole.
    private static void Large()
    {
        var monday=new DateTime(2026,5,11);var now=monday.AddHours(7);var random=new Random(34);var d=SchoolData.Empty(monday);SchedulePresets.Apply(d);
        var teachers=Enumerable.Range(0,80).Select(i=>new StaffTeacher{Name="架空"+i,Subject="教科"+i%9}).ToArray();
        for(int day=1;day<=5;day++)for(int p=1;p<=6;p++){var free=teachers.OrderBy(_=>random.Next()).ToArray();for(int c=0;c<30;c++)free[c].Slots.Add(new StaffSlot{Day=day,Period=p,Label="Ⅰ"+(char)('A'+c%10)+(c/10+1)});foreach(var t in free.Skip(30).Take(8))t.Slots.Add(new StaffSlot{Day=day,Period=p,Kind="off"});}
        var book=new StaffBook{YearFrom=d.YearFrom,MeId=teachers[0].Id,Teachers=teachers.ToList()};book.Validate();var board=new SwapBoard(d,book,now);
        var clock=System.Diagnostics.Stopwatch.StartNew();int lessons=0,swaps=0,trios=0,checkedPlans=0;
        foreach(var s in board.Me.Slots.Where(s=>s.Kind=="lesson"))
        {
            var date=monday.AddDays(s.Day-1);var (start,length)=board.Around(date);var one=board.Swaps(date,s.Period,start,length).Where(o=>o.Blocked=="").ToArray();var three=board.Trios(date,s.Period,start,length);lessons++;swaps+=one.Length;trios+=three.Length;
            var direct=one.Select(o=>o.Partner.Id).ToHashSet();Equal(three.All(o=>o.Moves.All(m=>m.FromId!=m.ToId)&&o.Moves.GroupBy(m=>(m.ToId,m.Date,m.Period)).All(g=>g.Count()==1)),true,"nobody receives two lessons at once");
            Equal(three.All(o=>o.Moves.GroupBy(m=>m.FromId).All(g=>g.Count()==o.Moves.Count(m=>m.ToId==g.Key))),true,"everyone gives as many lessons as they receive");
            foreach(var o in one.Take(1).Concat(three.Take(2)).Concat(board.Covers(date,s.Period).Take(1))){var plan=board.Plan(o);plan.Book.Validate();checkedPlans++;}
        }
        Console.WriteLine($"80 teachers: {lessons} lessons, {swaps} exchanges, {trios} of three, {checkedPlans} plans in {clock.ElapsedMilliseconds}ms");Equal(lessons>5&&trios>lessons&&checkedPlans>lessons*2,true,"a real-size school has candidates");
    }
    // Three small schools in which no single partner is enough.
    private static void Three()
    {
        var monday=new DateTime(2026,5,11);var now=monday.AddHours(7);
        (SchoolData Data,StaffBook Book) School(string mine,string b,string c)
        {
            var d=SchoolData.Empty(monday);SchedulePresets.Apply(d);var grade=new Grade{Name="Ⅰ"};var subject=new Subject{Name="架空国語"};d.Grades.Add(grade);d.Subjects.Add(subject);
            StaffTeacher Teacher(string name,string text)=>new(){Name=name,Subject="架空",Slots=text.Split(' ').Select(x=>new StaffSlot{Day=x[0]-'0',Period=x[1]-'0',Label=x[2..]=="-"?"":"Ⅰ"+x[2..],Kind=x[2..]=="-"?"off":"lesson"}).ToList()};
            var me=Teacher("架空 自分",mine);foreach(var name in me.Slots.Where(s=>s.Label!="").Select(s=>s.Label[1..]).Distinct()){var cls=new SchoolClass{Name=name,GradeId=grade.Id};d.Classes.Add(cls);d.Groups.Add(new TeachingGroup{ClassId=cls.Id,SubjectId=subject.Id});}
            foreach(var s in me.Slots.Where(s=>s.Label!=""))d.Timetables[0].Slots.Add(new Slot{Day=s.Day,Period=s.Period,GroupId=d.Groups[d.Classes.FindIndex(x=>x.Name==s.Label[1..])].Id});d.Validate();
            var book=new StaffBook{YearFrom=d.YearFrom,MeId=me.Id,Teachers={me,Teacher("架空 花子",b),Teacher("架空 太郎",c)}};book.Validate();return (d,book);
        }
        void Check(string name,(SchoolData Data,StaffBook Book) x,string moves,string mineAfter)
        {
            var board=new SwapBoard(x.Data,x.Book,now);Equal(board.Swaps(monday,1,monday).Any(o=>o.Blocked==""),false,name+": no single partner");var found=board.Trios(monday,1,monday,7);
            string Text(SwapOption o)=>string.Join(" ",o.Moves.Select(m=>(int)SchoolData.ParseDate(m.Date).DayOfWeek+""+m.Period+m.Label+m.FromName[^2..]+">"+m.ToName[^2..]));
            Equal(Text(found.Single()),moves,name+": the way round");var plan=board.Plan(found[0]);var after=new SwapBoard(plan.Data,plan.Book,now);
            Equal(plan.Counts.Where(c=>c.Title.EndsWith("の週")).All(c=>c.Before.SequenceEqual(c.After)),true,name+": everyone keeps the number of lessons");
            // Every class is still taught once in every period it had, and nobody is in two places.
            string Classes(SwapBoard s,StaffBook k)=>string.Join(" ",Enumerable.Range(0,5).SelectMany(i=>Enumerable.Range(1,6).SelectMany(p=>k.Teachers.Select(t=>s.At(t,monday.AddDays(i),p)).Where(t=>t?.Kind=="lesson").Select(t=>i+""+p+t!.Label).Order(StringComparer.Ordinal))));
            Equal(Classes(after,plan.Book),Classes(board,x.Book),name+": every class keeps its lessons");
            Equal(string.Join(" ",Enumerable.Range(0,5).SelectMany(i=>LessonEngine.Day(plan.Data,monday.AddDays(i),now).Lessons.Where(l=>l.State=="remaining").Select(l=>(i+1)+""+l.Period+x.Data.Classes.Single(k=>k.Id==x.Data.Groups.Single(g=>g.Id==l.GroupId).ClassId).Name))),mineAfter,name+": own timetable");
            var back=SwapBoard.Undo(plan.Data,plan.Book,plan.Swap.Id);Equal(System.Text.Json.JsonSerializer.Serialize(back.Data),System.Text.Json.JsonSerializer.Serialize(x.Data),name+": undo");plan.Book.Validate();Equal(SwapBoard.Slip(new[]{plan.Swap}).Rows.Count,plan.Swap.Moves.Count,name+": slip");
        }
        // Hanako can come on Monday but I teach B when she has A. Taro is busy on Monday, but free then.
        Check("ring",School("11A 21B","13C 21A 31D","11D 22E 31A"),"11ⅠA自分>花子 21ⅠA花子>太郎 31ⅠA太郎>自分","21B 31A");
        Check("my other class",School("11A 21B","21A","41B"),"11ⅠA自分>花子 21ⅠA花子>自分 21ⅠB自分>太郎 41ⅠB太郎>自分","21A 41B");
        Check("the partner's other class",School("11A","11C 21A","31C"),"11ⅠA自分>花子 21ⅠA花子>自分 11ⅠC花子>太郎 31ⅠC太郎>花子","21A");
        var (data,book)=School("11A 21B","21A","41B 21-");Equal(new SwapBoard(data,book,now).Trios(monday,1,monday,7).Length,0,"unavailable third person");
        (data,book)=School("11A 21B","21A","41B");book.Away.Add(SchoolData.Iso(monday.AddDays(3)));Equal(new SwapBoard(data,book,now).Trios(monday,1,monday,7).Length,0,"no way through a day away");
    }
}
