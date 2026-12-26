namespace LampRemote;

public static class Schedule
{
    /// <summary>The first moment strictly after now at this time on one of the days, or null if no day is chosen.</summary>
    public static DateTimeOffset? Next(DateTimeOffset now, TimeOnly time, IReadOnlyCollection<DayOfWeek> days, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        for (int i = 0; i <= 7; i++)
        {
            var day = today.AddDays(i);
            if (!days.Contains(day.DayOfWeek)) continue;
            var moment = At(day.ToDateTime(time), zone);
            if (moment > now) return moment;
        }
        return null;
    }

    /// <summary>A time skipped by the spring clock change moves forward. One that happens twice in autumn means the first.</summary>
    static DateTimeOffset At(DateTime local, TimeZoneInfo zone)
    {
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return TimeZoneInfo.ConvertTime(new DateTimeOffset(local, offset), zone);
    }
}
