namespace LampRemote.Tests;

public sealed class OffSchedulerTests : IDisposable
{
    static readonly DayOfWeek[] All = Enum.GetValues<DayOfWeek>();
    readonly string folder = Directory.CreateTempSubdirectory("lamp-test-").FullName;
    readonly FakeClock clock = new(); // Friday 25 December 2026, 20:00 in Kyiv
    readonly SimulatedLamp lamp = new() { Lit = true };
    readonly List<string> reports = [];
    StateStore state = null!;
    LampController controller = null!;
    OffScheduler scheduler = null!;

    public OffSchedulerTests() => Start();
    public void Dispose() => Directory.Delete(folder, recursive: true);

    void Start()
    {
        state = new(folder);
        controller = new(state, lamp, clock);
        scheduler = new(controller, state, clock);
        scheduler.Missed += () => reports.Add("missed");
        scheduler.Failed += _ => reports.Add("failed");
    }

    void After(double minutes) { clock.Now = clock.Now.AddMinutes(minutes); scheduler.Tick(); lamp.Finish(); }
    void Daily(int hour, int minute, params DayOfWeek[] days) { state.DailyOff = new(true, new(hour, minute), days); scheduler.Arm(); }

    [Fact] public void TheSleepTimerSwitchesOffOnce()
    {
        controller.Perform(new LampAction.Sleep(30));
        After(29); Assert.True(lamp.Lit);
        After(1); Assert.False(lamp.Lit); Assert.Null(state.TimerEndsAt);
        int sent = lamp.Commands.Count;
        After(1); Assert.Equal(sent, lamp.Commands.Count); Assert.Empty(reports);
    }

    [Fact] public void TheDailyTimeSwitchesOffEveryDay()
    {
        Daily(20, 30, All);
        After(30); Assert.False(lamp.Lit);
        lamp.Lit = true;
        After(24 * 60 - 1); Assert.True(lamp.Lit);
        After(1); Assert.False(lamp.Lit); Assert.Empty(reports);
    }

    [Fact] public void ARestartKeepsBothTimes()
    {
        controller.Perform(new LampAction.Sleep(10)); Daily(21, 0, All);
        Start();
        After(10); Assert.False(lamp.Lit);
        lamp.Lit = true;
        After(50); Assert.False(lamp.Lit); Assert.Empty(reports);
    }

    [Fact] public void ALittleLateStillSwitchesOff()
    {
        controller.Perform(new LampAction.Sleep(10));
        After(24); Assert.False(lamp.Lit); Assert.Empty(reports);
    }

    [Fact] public void MuchTooLateIsReportedAndTheLampLeftAlone()
    {
        controller.Perform(new LampAction.Sleep(10)); Daily(20, 10, All);
        Start();
        After(300);
        Assert.True(lamp.Lit); Assert.Empty(lamp.Commands); Assert.Equal(["missed"], reports);
        Assert.Null(state.TimerEndsAt); Assert.Equal(26, state.DailyDueAt!.Value.Day);
        After(1); Assert.Single(reports);
    }

    [Fact] public void AMissedDailyTimeDoesNotStopTheSleepTimer()
    {
        Daily(20, 10, All); clock.Now = clock.Now.AddMinutes(30);
        controller.Perform(new LampAction.Sleep(1));
        After(1); Assert.False(lamp.Lit); Assert.Equal(["missed"], reports);
    }

    [Fact] public void AnAdapterThatIsSlowAfterWakingIsTriedAgain()
    {
        controller.Perform(new LampAction.Sleep(10));
        lamp.FailAfter = 0;
        After(10); Assert.True(lamp.Lit); Assert.Empty(reports);
        lamp.FailAfter = int.MaxValue;
        After(0.1); Assert.False(lamp.Lit); Assert.Empty(reports); Assert.Null(state.TimerEndsAt);
    }

    [Fact] public void AFailureIsReportedOnceAndTheNextDayStillWorks()
    {
        Daily(20, 10, All);
        lamp.FailAfter = 0;
        After(10);
        for (int i = 0; i < 30; i++) After(0.1);
        Assert.Equal(["failed"], reports); Assert.True(controller.Status.IsError);
        lamp.FailAfter = int.MaxValue;
        After(24 * 60 - 3); Assert.False(lamp.Lit); Assert.Single(reports);
    }

    [Fact] public void ATimerSetWhileSwitchingOffSurvives()
    {
        Daily(20, 10, All);
        clock.Now = clock.Now.AddMinutes(10); scheduler.Tick();
        controller.Perform(new LampAction.Sleep(45)); lamp.Finish();
        Assert.Equal(clock.Now.AddMinutes(45), state.TimerEndsAt);
    }

    [Fact] public void AnotherTimeZoneMovesTheDailyTime()
    {
        Daily(23, 0, All);
        clock.Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
        scheduler.ClockChanged();
        Assert.Equal(clock.Now.AddHours(5), state.DailyDueAt);
    }

    [Fact] public void AClockCorrectionDoesNotSkipADueTime()
    {
        Daily(20, 10, All);
        clock.Now = clock.Now.AddMinutes(11);
        scheduler.ClockChanged(); lamp.Finish();
        Assert.False(lamp.Lit); Assert.Equal(26, state.DailyDueAt!.Value.Day);
    }

    [Fact] public void SwitchingTheDailyTimeOffStopsIt()
    {
        Daily(20, 10, All);
        state.DailyOff = state.DailyOff with { Enabled = false }; scheduler.Arm();
        After(10); Assert.True(lamp.Lit); Assert.Null(scheduler.NextDue);
    }

    [Fact] public void NextDueIsTheEarlierOne()
    {
        Daily(21, 0, All);
        Assert.Equal(clock.Now.AddHours(1), scheduler.NextDue);
        controller.Perform(new LampAction.Sleep(15));
        Assert.Equal(clock.Now.AddMinutes(15), scheduler.NextDue);
    }
}
