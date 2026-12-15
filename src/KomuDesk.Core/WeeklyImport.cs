using System.Globalization;
namespace KomuDesk.Core;
public sealed record WeeklyCell(int Day,int Period,string Label);
public sealed record WeeklyPlan(SchoolData Data,IReadOnlyList<WeeklyCell> Cells,int AddedGroups,int ReplacedSlots);
public sealed record WeeklySlotReview(string Weekday,int Period,string Before,string After,string Change);
public static class WeeklyImport
{
    public static IReadOnlyList<WeeklyCell> Read(string path)
    {
        using var book=new LegacyWorkbook(path);var rows=book.RequiredTemplateRows(LegacyImport.TimetableSheet,2,8,"ABCDEFGHI");
        string Get(Dictionary<string,LegacyWorkbook.Cell> row,int number,string col,bool label=false)
        {
            if(!row.TryGetValue(col,out var cell))return "";
            try
            {
                if(cell.Error||cell.CacheMissing)throw new InvalidDataException("計算値なし・セルエラー。Excelで再計算して保存してください。");
                return label?LegacyWorkbook.VisibleLabel(cell):cell.Value.Trim();
            }
            catch(InvalidDataException ex){throw new InvalidDataException(LegacyImport.TimetableSheet+"!"+col+number+": "+ex.Message,ex);}
        }
        if(!rows.TryGetValue(2,out var header))throw new InvalidDataException("時間割（入力）!B2:I2: 曜日コード行がありません。");
        for(int j=0;j<8;j++)
        {
            string col=((char)('B'+j)).ToString();
            if(Get(header,2,col)!=(j+1).ToString(CultureInfo.InvariantCulture))throw new InvalidDataException("時間割（入力）!"+col+"2: 曜日コードは"+(j+1)+"にしてください。");
        }
        var cells=new List<WeeklyCell>();
        for(int r=3;r<=8;r++)
        {
            if(!rows.TryGetValue(r,out var row)||Get(row,r,"A")!=(r-2).ToString(CultureInfo.InvariantCulture))throw new InvalidDataException("時間割（入力）!A"+r+": 時限コードは"+(r-2)+"にしてください。");
            for(int j=0;j<7;j++)
            {
                string col=((char)('B'+j)).ToString();
                var label=Get(row,r,col,true);if(label is "" or "-" or "－" or "―")continue;
                if(label is "考査" or "【考査】")throw new InvalidDataException("時間割（入力）!"+col+r+": 通常の週間時間割に考査マーカーがあります。");
                cells.Add(new((j+1)%7,r-2,label));
            }
        }
        if(cells.Count==0)throw new InvalidDataException("授業が見つかりません。空の時間割は取り込みません。");
        return cells;
    }
    public static WeeklyPlan Prepare(SchoolData source,string versionId,string grade,IReadOnlyList<WeeklyCell> cells)
    {
        if(string.IsNullOrWhiteSpace(grade)||cells.Count==0)throw new InvalidDataException("学年と時間割を確認してください。");
        var version=source.Timetables.SingleOrDefault(x=>x.Id==versionId)
            ??throw new InvalidDataException("取り込み先の時間割の版を選択してください。");
        if(string.IsNullOrWhiteSpace(grade))throw new InvalidDataException("学年を指定してください。");
        string selected=grade.Trim();
        // The input explicitly covers one grade and six periods. Do not clear
        // unrelated placements when the existing target is broader than that scope.
        foreach(var slot in version.Slots)
        {
            if(slot.Day<0||slot.Day>6||slot.Period<1||slot.Period>6)
                throw new InvalidDataException("対象版に6時限外または範囲外の授業があります。通常の時間割編集を使用してください。");
            var group=source.Groups.SingleOrDefault(g=>g.Id==slot.GroupId);
            var cls=group==null?null:source.Classes.SingleOrDefault(c=>c.Id==group.ClassId);
            var existingGrade=cls==null?null:source.Grades.SingleOrDefault(g=>g.Id==cls.GradeId);
            if(existingGrade==null||existingGrade.Name!=selected)
                throw new InvalidDataException("対象版に別学年または学年不明の授業があります。通常の時間割編集を使用してください。");
        }
        if(cells.Any(c=>c.Day<0||c.Day>6||c.Period<1||c.Period>6)||cells.Select(c=>(c.Day,c.Period)).Distinct().Count()!=cells.Count)
            throw new InvalidDataException("取り込み案に規格外または重複した授業枠があります。");
        grade=selected;var draft=source.Clone();var target=draft.Timetables.Single(t=>t.Id==versionId);
        int old=target.Slots.Count,before=draft.Groups.Count;var slots=new List<Slot>();
        foreach(var cell in cells)
        {
            if(!draft.Bells.Any(b=>b.Number==cell.Period))throw new InvalidDataException("先に"+cell.Period+"限の通常時程を登録してください。");
            var parts=cell.Label.Split('・',2);string cls=parts[0].Trim(),subject=parts.Length==2?parts[1].Trim():"その他授業";
            SchoolSetup.Register(draft,grade,subject,new[]{cls});
            var g=draft.Grades.Single(x=>x.Name==grade);var c=draft.Classes.Single(x=>x.GradeId==g.Id&&x.Name==cls);var s=draft.Subjects.Single(x=>x.Name==subject);
            var matches=draft.Groups.Where(x=>x.ClassId==c.Id&&x.SubjectId==s.Id).ToArray();
            if(matches.Length!=1)throw new InvalidDataException("同じ担当授業が複数あります。個別編集で整理してください。");
            slots.Add(new Slot{Day=cell.Day,Period=cell.Period,GroupId=matches[0].Id});
        }
        target.Slots=slots;draft.Validate();return new(draft,cells,draft.Groups.Count-before,old);
    }

    // Render the actual prepared configuration, not raw labels from the input.
    // IDs distinguish changed groups even if display names happen to coincide.
    public static IReadOnlyList<WeeklySlotReview> Compare(SchoolData source,string versionId,WeeklyPlan plan)
    {
        var before=source.Timetables.Single(t=>t.Id==versionId).Slots.ToDictionary(s=>(s.Day,s.Period),s=>s.GroupId);
        var after=plan.Data.Timetables.Single(t=>t.Id==versionId).Slots.ToDictionary(s=>(s.Day,s.Period),s=>s.GroupId);
        if(before.Keys.Concat(after.Keys).Any(k=>k.Day<0||k.Day>6||k.Period<1||k.Period>6))
            throw new InvalidDataException("42枠の比較範囲を超えています。");
        return Enumerable.Range(1,6).SelectMany(period=>Enumerable.Range(1,7).Select(day=>{
            var key=(day%7,period);
            var a=before.GetValueOrDefault(key);var b=after.GetValueOrDefault(key);
            return new WeeklySlotReview(new[]{"日","月","火","水","木","金","土"}[day%7],period,
                a==null?"空き":source.GroupName(a),b==null?"空き":plan.Data.GroupName(b),
                a==b?"変更なし":a==null?"追加":b==null?"空きに変更":"授業変更");
        })).ToArray();
    }
}
