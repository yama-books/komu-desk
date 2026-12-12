using KomuDesk.Core;
internal static class EventPasteCases
{
    public static int Run()
    {
        int passed=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);passed++;Console.WriteLine("PASS "+label);}
        var d=SchoolData.Empty(new DateTime(2026,4,1));
        var rows=EventImport.Paste(d,"日付\t予定名\t時刻\r\n２０２６/４/１\t架空予定\t９:０５\r\n2026年4月2日\t\"架空\t予定\"\t\r\n2026-04-03\t\"架空\r\n予定\"\t10:00");
        Check(rows.Count==4&&rows[0].Status=="見出し・対象外"&&rows[1].Time=="09:05"&&rows[2].Title=="架空\t予定"&&rows[3].Title=="架空\r\n予定","event paste recognized header, quoted TSV, normalized structural fields");
        Check(EventImport.ReviewSummary(rows)=="追加 3 / 既存 0 / 要確認 0 / 見出し 1","event review explicit skipped header count");
        var stamp=EventImport.ReviewStamp(d);Check(EventImport.Add(d,rows)==3,"event paste header not added");Check(stamp!=EventImport.ReviewStamp(d),"event review invalidated by changed data");
        d.Validate();
        Check(EventImport.Paste(d,"2026/4/1\t架空予定\t9:05").Single().Status=="既存","event paste normalized duplicate");
        Check(EventImport.Paste(d,"4/1\t架空年なし\n46113\t架空数値日付\n2026-04-01\t架空不正時刻\t24:00").All(r=>r.Status.StartsWith("要確認")),"event paste ambiguous or invalid structural values not guessed");
        Check(EventImport.Paste(d,"2026-04-01\t架空見出しなし").Single().Status=="追加","event paste first data row retained");
        Check(EventImport.Paste(d,"日付\t不明列\t時刻").Single().Status.StartsWith("要確認"),"event paste unknown header not silently dropped");
        try{EventImport.Paste(d,"2026-04-01\t\"架空未閉鎖");throw new Exception("expected malformed TSV rejection");}catch(InvalidDataException){Check(true,"event paste malformed TSV rejected");}
        return passed;
    }
}
