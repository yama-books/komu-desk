using System.IO.Compression;
using System.Text;
using KomuDesk.Core;
internal static class ImportCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
        var dir=Path.Combine(Path.GetTempPath(),"komu-import-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            string path=Path.Combine(dir,"fictional.xlsx");
            Build(path,false);
            var original=File.ReadAllBytes(path);
            var plan=LegacyImport.Prepare(path,"架空学年",true);
            Check(plan.DailyRows==3&&plan.ExamDays==1,"legacy daily/exam dates");
            Check(plan.EventRows==2,"same-day duplicate-looking events preserved");
            Check(plan.TotalCached==4&&plan.TotalRecalculated==4,"legacy cache reconciliation");
            Check(plan.Data.Actuals.Count==0,"cached plan not confirmed actual");
            Check(plan.Data.Classes.Any(c=>c.Name=="A")&&plan.Data.Subjects.Any(s=>s.Name=="国語"),"shared string excludes phonetic annotation");
            Check(plan.Data.Timetables[0].To=="2026-04-08","no extrapolation beyond daily table");
            Check(LegacyImport.Prepare(path,"架空学年",false).TotalRecalculated==2,"legacy exclude exam");
            Check(File.ReadAllBytes(path).SequenceEqual(original),"source unchanged");
            Check(!LegacyImport.IsEmpty(plan.Data),"repeat initial import blocked");
            var target=SchoolData.Empty(new DateTime(2026,4,1));
            var rows=EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1);
            Check(rows.Count(r=>r.Status=="追加")==2,"additive import preserves duplicates");
            EventImport.Add(target,rows);target.Validate();
            Check(EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1).All(r=>r.Status=="既存"),"additive import idempotent");
            Check(target.Actuals.Count==0&&target.Timetables[0].Slots.Count==0,"additive import leaves teaching data");
            var pasted=EventImport.Paste(target,"2026/4/6\t架空行事\n2026/4/6\t架空行事\n2026/4/6\t別予定\t09:00\nnot date\tbad");
            Check(pasted.Count(r=>r.Status=="追加")==1&&pasted.Count(r=>r.Status=="既存")==2&&pasted.Count(r=>r.Status.StartsWith("要確認"))==1,"paste preview valid duplicate and invalid rows");
            var weekly=WeeklyImport.Read(path);
            Check(weekly.Count==2&&weekly[0].Day==1,"weekly file read");
            var weeklyPlan=WeeklyImport.Prepare(target,target.Timetables[0].Id,"架空学年",weekly);
            Check(weeklyPlan.AddedGroups==2&&weeklyPlan.Data.Timetables[0].Slots.Count==2&&target.Groups.Count==0,"weekly preview nonmutating");
            Check(WeeklyImport.Prepare(weeklyPlan.Data,weeklyPlan.Data.Timetables[0].Id,"架空学年",weekly).AddedGroups==0,"weekly group reuse");
            Check(weeklyPlan.Data.Events.Count==target.Events.Count,"weekly preserves events");
            Build(path,false,true);
            var autoPlan=LegacyImport.Prepare(path,"架空学年",true);
            Check(autoPlan.TotalCached==4&&autoPlan.TotalRecalculated==4&&autoPlan.Data.AutoAcademicEnabled,"legacy reconciliation before automatic closure");
            Check(LessonEngine.Count(autoPlan.Data,new DateTime(2026,4,6),new DateTime(2026,4,8),new DateTime(2026,4,9)).Sum(c=>c.Forecast)==2,"legacy explicit exam assignments remain after automatic closure");
            Build(path,false,visibleLabels:true);
            var displayWeek=WeeklyImport.Read(path);
            Check(displayWeek.Any(x=>x.Label=="007"),"weekly uses displayed zero-padded numeric label");
            var displayLegacy=LegacyImport.Prepare(path,"架空学年",true);
            Check(displayLegacy.Data.Events.Any(x=>x.Title=="007"),"legacy annual event uses displayed numeric label");
            Check(displayLegacy.Data.Classes.Any(x=>x.Name=="007")&&displayLegacy.TotalCached==displayLegacy.TotalRecalculated,"legacy displayed labels preserve reconciliation");
            var sample=EventImport.Sample(path,LegacyImport.EventsSheet);Check(sample.Columns.SequenceEqual(new[]{"B","C"})&&sample.Rows.Length==2&&sample.Rows[1].Values[1]=="007","event source sample preserves visible labels");
            var genericVisible=EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1);
            Check(genericVisible.Any(r=>r.Title=="007"&&r.Status=="追加"),"generic event imports displayed numeric title");
            Build(path,false,hiddenWeek:true);
            try{WeeklyImport.Read(path);throw new Exception("hidden structure accepted");}catch(InvalidDataException){Check(true,"weekly hidden required row rejected");}
            try{LegacyImport.Prepare(path,"架空学年",true);throw new Exception("hidden structure accepted");}catch(InvalidDataException){Check(true,"legacy hidden required row rejected");}
            Build(path,false,hiddenEvent:true);
            Check(LegacyImport.Prepare(path,"架空学年",true).EventRows==1,"legacy annual hidden row excluded");
            Check(EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1).Count==1,"generic event hidden row excluded");Check(EventImport.Sample(path,LegacyImport.EventsSheet).Rows.Length==1,"event source sample hidden row excluded");
            Build(path,false,hiddenEventColumn:true);Check(EventImport.Sample(path,LegacyImport.EventsSheet).AvailableColumns.SequenceEqual(new[]{"B"}),"event source sample hidden column excluded");
            try{EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1);throw new Exception("hidden column accepted");}catch(InvalidDataException){Check(true,"generic event hidden selected column rejected");}
            Build(path,false,hiddenEventSheet:true);try{EventImport.Sample(path,LegacyImport.EventsSheet);throw new Exception("hidden sample accepted");}catch(InvalidDataException){Check(true,"event source sample hidden sheet rejected");}
            try{EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1);throw new Exception("hidden sheet accepted");}catch(InvalidDataException){Check(true,"generic event hidden sheet rejected");}
            void Reject(Action action,string detail,string label){try{action();throw new Exception("accepted: "+label);}catch(InvalidDataException ex){Check(ex.Message.Contains(detail),label);}}
            Build(path,false,weekMerge:"B3:B4");
            Reject(()=>WeeklyImport.Read(path),"B3:B4","weekly vertical merged lesson rejected with address");
            Reject(()=>LegacyImport.Prepare(path,"架空学年",true),"B3:B4","legacy weekly merge rejected");
            Build(path,false,weekMerge:"B3:C3");
            Reject(()=>WeeklyImport.Read(path),"B3:C3","weekly horizontal merge rejected");
            Build(path,false,weekMerge:"A1:C1");
            Check(WeeklyImport.Read(path).Count==2,"weekly unrelated header merge accepted");
            Build(path,false,dailyMerge:"G5:H5");
            Reject(()=>LegacyImport.Prepare(path,"架空学年",true),"G5:H5","daily lesson merge rejected");
            Build(path,false,eventMerge:"B1:B2");
            Reject(()=>LegacyImport.Prepare(path,"架空学年",true),"B1:B2","legacy event date merge rejected");
            Reject(()=>EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1),"B1:B2","generic event merge rejected");
            Reject(()=>EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",2),"B1:B2","generic event merge crossing start rejected");
            Build(path,false,eventMerge:"E1:F2");
            Check(EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","",1).Count==2,"generic event unrelated merge accepted");
            Build(path,false,weekMerge:"B4:A3");
            Reject(()=>WeeklyImport.Read(path),"範囲情報","reversed merge rejected");
            Build(path,false,orphanDaily:true);
            Reject(()=>LegacyImport.Prepare(path,"架空学年",true),"日付がない","orphan daily lesson rejected");
            Build(path,false,orphanEvent:true);
            Reject(()=>LegacyImport.Prepare(path,"架空学年",true),"日付または名称","orphan annual event rejected");
            const string styleXml="<numFmts count='1'><numFmt numFmtId='164' formatCode='[h]:mm'/></numFmts><cellXfs count='5'><xf numFmtId='0'/><xf numFmtId='20'/><xf numFmtId='164'/><xf numFmtId='14'/><xf numFmtId='9'/></cellXfs>";
            string serial=new DateTime(2026,4,6).ToOADate().ToString(System.Globalization.CultureInfo.InvariantCulture);
            string Num(string address,string value,int style=0)=>$"<c r='{address}' s='{style}'><v>{value}</v></c>";
            string Txt(string address,string value)=>$"<c r='{address}' t='inlineStr'><is><t>{value}</t></is></c>";
            string R(int n,string date,string time)=>$"<row r='{n}'>{date}{Txt("C"+n,"架空時刻"+n)}{time}</row>";
            string extra=R(3,Num("B3",serial,3),Num("D3","0.375",1))
                +R(4,Txt("B4","２０２６／４／６"),Txt("D4","９：０５"))
                +R(5,Txt("B5","2026年4月6日"),Txt("D5","9:05:00"))
                +R(6,Num("B6",serial,3),Num("D6","0.3753472222222222",1))
                +R(7,Num("B7",serial,3),Num("D7","0.375",2))
                +R(8,Num("B8",serial,3),Num("D8","0.375",4))
                +R(9,Txt("B9","2026"),Txt("D9","09:00"))
                +R(10,Num("B10",serial,1),Txt("D10","09:00"))
                +R(11,Num("B11",serial,3),Txt("D11","0.375"))
                +R(12,Num("B12",serial,3),Num("D12","0.375",99))
                +R(13,"<c r='B13' t='d'><v>2026-04-06T00:00:00</v></c>",Num("D13","0.5"))
                +R(14,"<c r='B14' t='d'><v>2026-04-06T12:00:00</v></c>",Num("D14","0.5"))
                +R(15,Num("B15",serial,3),"<c r='D15'><f>1/2</f></c>")
                +R(16,Num("B16",serial,3),"<c r='D16' t='str'><f>IF(1,&#34;&#34;,&#34;x&#34;)</f><v></v></c>")
                +R(17,Num("B17",serial,3),"<c r='D17' s='1'><f>3/8</f><v>0.375</v></c>")
                +R(18,Num("B18",serial,3),Txt("D18","09:05:30"));
            Build(path,false,extraEvents:extra,customStyles:styleXml);
            var timeRows=EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","D",3).ToDictionary(x=>x.Row);
            Check(timeRows[3].Time=="09:00"&&timeRows[3].Date=="2026-04-06","typed serial date and exact clock fraction");
            Check(timeRows[4].Time=="09:05"&&timeRows[4].Date=="2026-04-06","fullwidth structural date and time");
            Check(timeRows[5].Time=="09:05"&&timeRows[5].Date=="2026-04-06","Japanese date and zero seconds");
            foreach(int row in new[]{6,7,8,9,10,11,12,14,15,18})Check(timeRows[row].Status.StartsWith("要確認"),"unrepresentable typed date/time row "+row+" rejected");
            Check(timeRows[6].Status.Contains("D6（時刻）")&&timeRows[6].Date=="2026-04-06"&&timeRows[6].Title=="架空時刻6","invalid time keeps valid date and title with coordinate");
            Check(timeRows[9].Status.Contains("B9（日付）")&&timeRows[9].Time=="09:00","invalid date retains valid time");
            Check(timeRows[15].Status.Contains("D15（時刻）"),"missing formula cache identifies time cell");
            Check(timeRows[13].Time=="12:00"&&timeRows[13].Date=="2026-04-06","ISO typed midnight date");
            Check(timeRows[16].Status=="追加"&&timeRows[16].Time=="","explicit formula string empty cache preserved");
            Check(timeRows[17].Status=="追加"&&timeRows[17].Time=="09:00","numeric formula cached time preserved");
            string serial1904=(new DateTime(2026,4,6)-new DateTime(1904,1,1)).TotalDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Build(path,false,extraEvents:R(3,Num("B3",serial1904,3),Num("D3","0.5",1)),customStyles:styleXml,date1904:true);
            Check(EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","D",3).Single().Date=="2026-04-06","1904 workbook typed date preserved");
            Build(path,false,extraEvents:R(3,Txt("B3","年不明"),Txt("D3","99:99")),customStyles:styleXml);
            var multiple=EventImport.Prepare(target,path,LegacyImport.EventsSheet,"B","C","D",3).Single();
            Check(multiple.Status.Contains("B3（日付）")&&multiple.Status.Contains("D3（時刻）")&&multiple.Title=="架空時刻3","multiple invalid fields reported independently");
            var safeTarget=SchoolData.Empty(new DateTime(2026,4,1));
            Check(EventImport.Add(safeTarget,new[]{multiple})==0&&safeTarget.Events.Count==0,"diagnostic values never imported");
            Build(path,false,weekBroken:true);
            Reject(()=>WeeklyImport.Read(path),"時間割（入力）!B3","weekly missing cache identifies cell");
            Build(path,true);
            try{LegacyImport.Prepare(path,"架空学年",true);throw new Exception("missing cache accepted");}catch(InvalidDataException){Check(true,"missing cache rejected");}
        }
        finally{Directory.Delete(dir,true);}
        return passed;
    }
    private static void Build(string path,bool broken,bool academic=false,bool visibleLabels=false,bool hiddenWeek=false,bool hiddenEvent=false,bool hiddenEventColumn=false,bool hiddenEventSheet=false,string weekMerge="",string dailyMerge="",string eventMerge="",bool orphanDaily=false,bool orphanEvent=false,string extraEvents="",string customStyles="",bool date1904=false,bool weekBroken=false)
    {
        const string ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var f=File.Create(path);using var z=new ZipArchive(f,ZipArchiveMode.Create);
        void Put(string name,string xml){using var w=new StreamWriter(z.CreateEntry(name).Open(),new UTF8Encoding(false));w.Write(xml);}
        string Cell(string a,string v)=>$"<c r='{a}' t='inlineStr'><is><t>{v}</t></is></c>";
        string Row(int n,string cells,bool hidden=false)=>$"<row r='{n}'{(hidden?" hidden='1'":"")}>{cells}</row>";
        string Sheet(string rows,bool hideColumn=false,string merge="")=>$"<worksheet xmlns='{ns}'>{(hideColumn?"<cols><col min='3' max='3' hidden='1'/></cols>":"")}<sheetData>{rows}</sheetData>{(merge==""?"":$"<mergeCells count='1'><mergeCell ref='{merge}'/></mergeCells>")}</worksheet>";
        Put("xl/workbook.xml",$"<workbook xmlns='{ns}' xmlns:r='{rel}'>{(date1904?"<workbookPr date1904='1'/>":"")}<sheets><sheet name='{LegacyImport.EventsSheet}' sheetId='1' r:id='rId1'{(hiddenEventSheet?" state='hidden'":"")}/><sheet name='{LegacyImport.TimetableSheet}' sheetId='2' r:id='rId2'/><sheet name='{LegacyImport.DailySheet}' sheetId='3' r:id='rId3'/></sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"+string.Concat(Enumerable.Range(1,3).Select(i=>$"<Relationship Id='rId{i}' Type='{rel}/worksheet' Target='worksheets/sheet{i}.xml'/>"))+"</Relationships>");
        if(customStyles!="")Put("xl/styles.xml",$"<styleSheet xmlns='{ns}'>{customStyles}</styleSheet>");
        else if(visibleLabels)Put("xl/styles.xml",$"<styleSheet xmlns='{ns}'><numFmts count='1'><numFmt numFmtId='164' formatCode='000'/></numFmts><cellXfs count='2'><xf numFmtId='0'/><xf numFmtId='164'/></cellXfs></styleSheet>");
        Put("xl/sharedStrings.xml",$"<sst xmlns='{ns}'><si><t>A・国語</t><rPh sb='0' eb='1'><t>よみ</t></rPh></si></sst>");
        Put("xl/worksheets/sheet1.xml",Sheet(Row(1,Cell("B1","2026-04-06")+Cell("C1",academic?"期末考査開始":"架空行事"))+Row(2,Cell("B2","2026-04-06")+(visibleLabels?"<c r='C2' s='1'><v>7</v></c>":Cell("C2","架空行事")),hiddenEvent)+(orphanEvent?Row(3,Cell("C3","架空日付なし")):"")+extraEvents,hiddenEventColumn,eventMerge));
        string week=Row(2,string.Concat("BCDEFGHI".Select((c,i)=>Cell(c+"2",(i+1).ToString()))));
        for(int r=3;r<=8;r++)week+=Row(r,Cell("A"+r,(r-2).ToString())+(r==3?(weekBroken?"<c r='B3'><f>1</f></c>":$"<c r='B{r}' t='s'><v>0</v></c>"):r==4?(visibleLabels?"<c r='B4' s='1'><v>7</v></c>":Cell("B"+r,"B・国語")):""),hiddenWeek&&r==4);
        Put("xl/worksheets/sheet2.xml",Sheet(week,merge:weekMerge));
        string daily=Row(5,Cell("D5","2026-04-06")+Cell("E5","1")+(broken?"<c r='G5'><f>INDEX(A1:B2,1,1)</f></c>":"<c r='G5' t='str'><f>INDEX(A1:B2,1,1)</f><v>A・国語</v></c>")+(visibleLabels?"<c r='H5' s='1'><v>7</v></c>":Cell("H5","B・国語")))
            +Row(6,Cell("D6","2026-04-07")+Cell("E6","7"))
            +Row(7,Cell("D7","2026-04-08")+Cell("E7","8")+Cell("G7","【考査】")+Cell("H7","A・国語")+(visibleLabels?"<c r='I7' s='1'><v>7</v></c>":Cell("I7","B・国語")));
        Put("xl/worksheets/sheet3.xml",Sheet(daily+(orphanDaily?Row(8,Cell("G8","架空授業")):""),merge:dailyMerge));
    }
}
