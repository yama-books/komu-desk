using System.IO;
using KomuDesk.Calendar;
namespace KomuDesk.Desktop;
// Only the separately built audit package can run with live validation writes.
// It never opens the ordinary application's data or update directory.
internal static class ValidationProfile
{
    internal static bool Isolated
    {
        get
        {
#if KOMU_DESK_M20_PHYSICAL_VALIDATION
            return true;
#else
            return false;
#endif
        }
    }
    internal static bool PreviewSync
    {
        get
        {
#if KOMU_DESK_M20_PREVIEW
            return true;
#else
            return false;
#endif
        }
    }
    internal static bool WriteBuild
    {
        get
        {
#if KOMU_DESK_GOOGLE_EDIT_VALIDATION
            return true;
#else
            return false;
#endif
        }
    }
    internal static string ProductionRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOMU DESK");
    private static string? testRoot;
    internal static bool TestProfile=>testRoot!=null;
    // Acceptance testing in an empty folder. It must never point into the ordinary data directory.
    internal static void UseTestProfile(string path)
    {
        if(Isolated||testRoot!=null||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\",StringComparison.Ordinal))throw new InvalidDataException("試験プロファイルの場所を確認してください。");
        var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var ordinary=ProductionRoot+Path.DirectorySeparatorChar;
        if((full+Path.DirectorySeparatorChar).StartsWith(ordinary,StringComparison.OrdinalIgnoreCase)||ordinary.StartsWith(full+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("普段のデータとは別の場所を指定してください。");
        if(Directory.Exists(full)&&(File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("試験プロファイルの場所がリンクです。");
        testRoot=full;
    }
    internal static string AppRoot=>testRoot!=null?testRoot:Isolated?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOMU DESK M20 VALIDATION"):ProductionRoot;
    internal const string TestCalendar="KOMU DESK 検収用";
    internal static bool AllowsCalendar(CalendarChoice c)=>!Isolated||c.AccessRole=="owner"&&c.Name==TestCalendar;
    internal static CalendarSession Filter(CalendarSession s)
    {
        if(!Isolated)return s;
        var matches=s.Calendars.Where(AllowsCalendar).ToList();
        // Refuse ambiguous duplicate test calendars; never guess a destination.
        if(matches.Count!=1)matches.Clear();
        return s with{Calendars=matches,SelectedIds=s.SelectedIds.Where(id=>matches.Any(c=>c.Id==id)).ToList()};
    }
    internal static bool AllowsTitle(string title)=>!Isolated||title is "KOMU DESK 架空同期検査" or "KOMU DESK 架空同期検査（更新）" or "KOMU DESK 架空同期検査（時刻）";
    internal static void CheckIsolation()
    {
        if(!Isolated||AppRoot==ProductionRoot)throw new InvalidOperationException("検収プロファイルではありません。");
        if(!AllowsCalendar(new("fixture",TestCalendar,"owner"))||AllowsCalendar(new("fixture","other","owner"))||AllowsCalendar(new("fixture",TestCalendar,"reader"))||AllowsTitle("PRIVATE_NAME_CANARY"))throw new InvalidOperationException("検収境界");
        if(Filter(new(new("fixture","fixture"),"fixture",new(){new("a",TestCalendar,"owner"),new("b",TestCalendar,"owner")},new(){"a"},true,"")).Calendars.Count!=0)throw new InvalidOperationException("検収先が曖昧");
    }
}
