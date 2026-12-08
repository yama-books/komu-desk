using KomuDesk.Core;
namespace KomuDesk.Desktop;
internal sealed partial class DeskWindow
{
    private void RefreshAutomaticAcademicContext()
    {
        try{CacheAttendanceStatus(ReadAttendance());}
        catch{data.AutoAcademicContextReady=false;attendanceStatusError=true;}
        RefreshAutomaticAcademicGoogle();
    }
    private void RefreshAutomaticAcademicGoogle()
    {
        var selected=googleState?.Session.SelectedIds.ToHashSet()??new HashSet<string>();
        var cache=googleState?.Snapshot;var events=new List<AcademicEvent>();
        if(cache!=null)
        {
            var rules=data.Academic?.TitleRules??AcademicRules.DefaultTitles.ToArray();
            foreach(var e in cache.Events.Where(e=>selected.Contains(e.CalendarId)))
            {
                try
                {
                    var kind=AcademicRules.MatchKind(e.Title,rules);if(kind==null)continue;
                    var date=AcademicRules.EventDate(e.Start,e.End,e.AllDay,kind,TimeZoneInfo.Local);
                    if(string.CompareOrdinal(date,cache.From)<0||string.CompareOrdinal(date,cache.To)>0)continue;
                    events.Add(new("google",e.CalendarId,e.Id,"",date,e.Title));
                }
                catch(FormatException){}
                catch(ArgumentException){}
                catch(System.IO.InvalidDataException){}
            }
        }
        data.AutoGoogleSelected=selected;data.AutoGoogleEvents=events.ToArray();
    }
}
