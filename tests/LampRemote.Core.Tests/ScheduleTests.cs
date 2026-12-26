namespace LampRemote.Tests;

public class ScheduleTests
{
    static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    static readonly DayOfWeek[] All = Enum.GetValues<DayOfWeek>();
    static readonly TimeOnly T2330 = new(23, 30), T0330 = new(3, 30);

    static DateTimeOffset At(int y, int m, int d, int h, int min)
    {
        var local = new DateTime(y, m, d, h, min, 0);
        return new(local, Kyiv.GetUtcOffset(local));
    }

    static DateTimeOffset? Next(DateTimeOffset now, TimeOnly time, params DayOfWeek[] days) => Schedule.Next(now, time, days, Kyiv);

    [Fact] public void LaterToday() => Assert.Equal(At(2026, 12, 25, 23, 30), Next(At(2026, 12, 25, 20, 0), T2330, All));
    [Fact] public void ExactlyNowMeansTomorrow() => Assert.Equal(At(2026, 12, 26, 23, 30), Next(At(2026, 12, 25, 23, 30), T2330, All));
    [Fact] public void SkipsDays() => Assert.Equal(At(2026, 12, 28, 23, 30), Next(At(2026, 12, 25, 23, 40), T2330, DayOfWeek.Monday));
    [Fact] public void SameWeekdayNextWeek() => Assert.Equal(At(2027, 1, 1, 23, 30), Next(At(2026, 12, 25, 23, 40), T2330, DayOfWeek.Friday));
    [Fact] public void NoDays() => Assert.Null(Next(At(2026, 12, 25, 20, 0), T2330));

    /// <summary>28 March 2027: 03:00 jumps to 04:00, so 03:30 does not exist.</summary>
    [Fact] public void SpringGapFiresOnce()
    {
        var first = Next(At(2027, 3, 28, 1, 0), T0330, All)!.Value;
        Assert.Equal(At(2027, 3, 28, 4, 30), first);
        Assert.Equal(At(2027, 3, 29, 3, 30), Next(first, T0330, All));
    }

    /// <summary>31 October 2027: 03:30 happens twice.</summary>
    [Fact] public void AutumnOverlapFiresOnce()
    {
        var first = Next(At(2027, 10, 31, 1, 0), T0330, All)!.Value;
        Assert.Equal(new DateTimeOffset(2027, 10, 31, 0, 30, 0, TimeSpan.Zero), first);
        Assert.Equal(1, Next(first, T0330, All)!.Value.Day);
    }
}
