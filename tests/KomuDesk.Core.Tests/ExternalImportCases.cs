using System.IO.Compression;
using System.Xml.Linq;
using KomuDesk.Core;

internal static class ExternalImportCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS external import: "+label);passed++;}
        var data=SchoolData.Empty(new DateTime(2027,4,1));
        // Fictional source: April 6 all-day assembly; April 7 at 09:05 and 14:30.
        // A range, unreadable date and missing time remain in the review report, not the TSV.
        string tsv="日付\t予定名\t時刻\n2027-04-06\t架空行事\t\n2027-04-07\t架空会合\t09:05\n2027-04-07\t架空確認\t14:30";
        string stamp=EventImport.ReviewStamp(data);
        var rows=EventImport.Paste(data,tsv);
        Check(rows.Count==4&&rows[0].Status=="見出し・対象外"&&rows.Skip(1).All(x=>x.Status=="追加"),"schedule fixture preview");
        Check(rows[1].Time==""&&rows[2].Time=="09:05"&&rows[3].Time=="14:30","all-day and exact start times");
        Check(data.Events.Count==0&&stamp==EventImport.ReviewStamp(data),"preview is nonmutating");
        Check(EventImport.Add(data,rows)==3,"explicit schedule add");
        data.Validate();
        Check(data.Events.Count==3&&data.Events.Any(x=>x.Date=="2027-04-06"&&x.Title=="架空行事"&&x.Time=="")&&data.Events.Any(x=>x.Date=="2027-04-07"&&x.Title=="架空会合"&&x.Time=="09:05"),"stored values match source");
        Check(stamp!=EventImport.ReviewStamp(data)&&EventImport.Paste(data,tsv).Skip(1).All(x=>x.Status=="既存"),"stale review and repeated import");
        Check(EventImport.Paste(data,"4/7\t架空年不明\t09:05\n2027-04-08\t架空時刻不正\t25:00").All(x=>x.Status.StartsWith("要確認")),"ambiguous year and invalid time not silently accepted");
        var folder=Path.Combine(Path.GetTempPath(),"komu-external-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            string path=Path.Combine(folder,"weekly-timetable.xlsx");
            WriteWorkbook(path,false);
            var original=File.ReadAllBytes(path);
            var cells=WeeklyImport.Read(path);
            Check(cells.SequenceEqual(new[]{new WeeklyCell(1,1,"A・国語"),new WeeklyCell(0,1,"B・国語"),new WeeklyCell(4,6,"A・数学")}),"Monday Sunday Thursday and period boundaries");
            var version=data.Timetables[0].Id;
            var plan=WeeklyImport.Prepare(data,version,"架空学年",cells);
            Check(plan.Data.Timetables[0].Slots.Count==3&&data.Timetables[0].Slots.Count==0,"weekly preview nonmutating");
            Check(plan.Data.Events.Count==3&&plan.Data.Actuals.Count==0,"weekly preview preserves events and does not invent actuals");
            Check(File.ReadAllBytes(path).SequenceEqual(original),"workbook read only");
            var next=WeeklyImport.Prepare(plan.Data,version,"架空学年",cells);
            Check(next.AddedGroups==0&&next.Data.Timetables[0].Slots.Count==3,"existing teaching groups reused");
            string complete=string.Join("\n",new[]{ExternalWeeklyDraft.Header}.Concat(
                Enumerable.Range(1,6).SelectMany(period=>Enumerable.Range(1,7).Select(day=>
                    (day,period) switch {
                        (1,1)=>"1\t1\tlesson\tA\t国語",
                        (7,1)=>"7\t1\tlesson\tB\t国語",
                        (4,6)=>"4\t6\tlesson\tA\t数学",
                        _=>$"{day}\t{period}\tempty\t\t"
                    }))));
            Check(ExternalWeeklyDraft.Read(complete).SequenceEqual(cells),"explicit 42-slot draft matches existing XLSX");
            Check(ExternalWeeklyDraft.Read("\uFEFF"+complete.Replace("\n","\r\n")+"\r\n").SequenceEqual(cells),"UTF-8 BOM and CRLF");
            var strictPlan=ExternalWeeklyDraft.Prepare(data,version,"架空学年",complete);
            Check(strictPlan.Data.Timetables[0].Slots.Count==3&&data.Timetables[0].Slots.Count==0,"strict draft reuses nonmutating preview");
            var sameGrade=ExternalWeeklyDraft.Prepare(strictPlan.Data,version,"架空学年",complete);
            Check(sameGrade.ReplacedSlots==3&&sameGrade.Data.Timetables[0].Slots.Count==3,"same grade replacement permitted");
            void RejectTarget(SchoolData target,string grade,string expected,string label)
            {
                var before=EventImport.ReviewStamp(target);
                try{ExternalWeeklyDraft.Prepare(target,version,grade,complete);throw new Exception("accepted: "+label);}
                catch(InvalidDataException ex){Check(ex.Message.Contains(expected)&&EventImport.ReviewStamp(target)==before,label);}
            }
            RejectTarget(strictPlan.Data,"別の架空学年","別学年","other grade replacement blocked without mutation");
            var extended=strictPlan.Data.Clone();extended.Timetables[0].Slots[0].Period=7;
            RejectTarget(extended,"架空学年","6時限外","out of scope period blocked without mutation");
            var unknown=strictPlan.Data.Clone();unknown.Timetables[0].Slots[0].GroupId="unknown-group";
            RejectTarget(unknown,"架空学年","学年不明","unknown grade blocked without mutation");
            void RejectExcelTarget(SchoolData target,string grade,string expected,string label)
            {
                var before=EventImport.ReviewStamp(target);
                try{WeeklyImport.Prepare(target,version,grade,cells);throw new Exception("accepted: "+label);}
                catch(InvalidDataException ex){Check(ex.Message.Contains(expected)&&EventImport.ReviewStamp(target)==before,label);}
            }
            RejectExcelTarget(strictPlan.Data,"別の架空学年","別学年","Excel other grade replacement blocked");
            RejectExcelTarget(extended,"架空学年","6時限外","Excel extra period replacement blocked");
            RejectExcelTarget(unknown,"架空学年","学年不明","Excel unresolved grade blocked");
            var diff=WeeklyImport.Compare(data,version,plan);
            Check(diff.Count==42&&diff.Count(x=>x.Change=="追加")==3&&diff.Count(x=>x.Change=="変更なし")==39,"full prepared comparison");
            var changed=WeeklyImport.Prepare(plan.Data,version,"架空学年",new[]{new WeeklyCell(1,1,"B・数学"),new WeeklyCell(2,2,"A・国語")});
            var delta=WeeklyImport.Compare(plan.Data,version,changed);
            Check(delta.Count(x=>x.Change=="授業変更")==1&&delta.Count(x=>x.Change=="追加")==1&&delta.Count(x=>x.Change=="空きに変更")==2&&delta.Count(x=>x.Change=="変更なし")==38,"comparison identifies changed and removed groups");
            void Reject(string input,string label)
            {
                try{ExternalWeeklyDraft.Read(input);throw new Exception("accepted: "+label);}
                catch(InvalidDataException){Check(true,label);}
            }
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","4\t6\tunknown\t\t"),"unknown slot rejected");
            Reject(complete.Replace("\n4\t6\tlesson\tA\t数学",""),"missing slot rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","1\t1\tlesson\tA\t数学"),"duplicate slot rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","4\t6\tempty\tA\t数学"),"contradictory empty rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","4\t6\tlesson\tA\t"),"missing subject rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","4\t6\tlesson\tA\t=1+1"),"formula-like subject rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","8\t6\tlesson\tA\t数学"),"invalid weekday rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","4\t6\tlesson\tA\t数学\textra"),"extra column rejected");
            Reject(complete.Replace("4\t6\tlesson\tA\t数学","4\t6\t\t\t"),"implicit blank state rejected");
            Reject(complete.Replace("1\t1\tlesson\tA\t国語","1\t1\tempty\t\t").Replace("7\t1\tlesson\tB\t国語","7\t1\tempty\t\t").Replace("4\t6\tlesson\tA\t数学","4\t6\tempty\t\t"),"all-empty replacement rejected");
            // Diagnostic boundary: a missing cell and a confirmed blank are indistinguishable
            // in the existing format. The converter must never issue a partial replacement.
            WriteWorkbook(path,true);
            var partial=WeeklyImport.Read(path);
            Check(partial.Count==2,"legacy format cannot distinguish omitted occupied cell from blank");
            var replacement=WeeklyImport.Prepare(plan.Data,version,"架空学年",partial);
            Check(replacement.ReplacedSlots==3&&replacement.Data.Timetables[0].Slots.Count==2&&plan.Data.Timetables[0].Slots.Count==3,"replacement preview exposes reduced slot count without mutating original");
        }
        finally{Directory.Delete(folder,true);}
        return passed;
    }

    private static void WriteWorkbook(string path,bool omit)
    {
        XNamespace s="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace r="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace p="http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace ct="http://schemas.openxmlformats.org/package/2006/content-types";
        using var stream=File.Create(path);using var zip=new ZipArchive(stream,ZipArchiveMode.Create);
        void Put(string name,XElement xml){using var output=zip.CreateEntry(name).Open();xml.Save(output);}
        XElement Number(string address,int value)=>new(s+"c",new XAttribute("r",address),new XElement(s+"v",value));
        XElement Label(string address,string value)=>new(s+"c",new XAttribute("r",address),new XAttribute("t","inlineStr"),new XElement(s+"is",new XElement(s+"t",value)));
        var header=new XElement(s+"row",new XAttribute("r",2),Enumerable.Range(1,8).Select(i=>Number(((char)('A'+i)).ToString()+"2",i)));
        var rows=new List<XElement>{header};
        for(int period=1;period<=6;period++)
        {
            int n=period+2;var row=new XElement(s+"row",new XAttribute("r",n),Number("A"+n,period));
            if(period==1){row.Add(Label("B3","A・国語"));row.Add(Label("H3","B・国語"));}
            if(period==6&&!omit)row.Add(Label("E8","A・数学"));
            rows.Add(row);
        }
        Put("[Content_Types].xml",new XElement(ct+"Types",new XElement(ct+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),new XElement(ct+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),new XElement(ct+"Override",new XAttribute("PartName","/xl/workbook.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),new XElement(ct+"Override",new XAttribute("PartName","/xl/worksheets/sheet1.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"))));
        Put("_rels/.rels",new XElement(p+"Relationships",new XElement(p+"Relationship",new XAttribute("Id","rId1"),new XAttribute("Type",r.NamespaceName+"/officeDocument"),new XAttribute("Target","xl/workbook.xml"))));
        Put("xl/workbook.xml",new XElement(s+"workbook",new XAttribute(XNamespace.Xmlns+"r",r.NamespaceName),new XElement(s+"sheets",new XElement(s+"sheet",new XAttribute("name","時間割（入力）"),new XAttribute("sheetId",1),new XAttribute(r+"id","rId1")))));
        Put("xl/_rels/workbook.xml.rels",new XElement(p+"Relationships",new XElement(p+"Relationship",new XAttribute("Id","rId1"),new XAttribute("Type",r.NamespaceName+"/worksheet"),new XAttribute("Target","worksheets/sheet1.xml"))));
        Put("xl/worksheets/sheet1.xml",new XElement(s+"worksheet",new XElement(s+"sheetData",rows)));
    }
}
