using static LampRemote.LampAction;

namespace LampRemote.Tests;

/// <summary>Translated one by one from LampControllerTest.kt of the Android app.</summary>
public class LampControllerTests
{
    readonly FakeClock clock = new();
    SimulatedLamp lamp = null!;
    FakeMemory memory = null!;
    LampController c = null!;

    void Setup(int mode = 0, bool glow = true, FakeMemory? with = null)
    {
        lamp = new(mode, glow);
        memory = with ?? new(mode, glow ? Glow.On : Glow.Off);
        c = new(memory, lamp, clock);
    }

    void Do(LampAction action) { c.Perform(action); lamp.Finish(); }

    [Fact] public void EveryMoveEndsOnTheTargetWithTheFewestClicks()
    {
        for (int from = 0; from < 8; from++) for (int to = 0; to < 8; to++) foreach (bool glow in new[] { true, false })
        {
            Setup(from, glow);
            Do(new GoTo(to));
            Assert.Equal(to, lamp.Mode); Assert.True(lamp.Glow);
            Assert.Equal(to, memory.Position); Assert.False(c.Busy);
            Assert.Equal(glow ? 2 * ((to - from + 8) % 8) : 2 * ((to - from + 7) % 8) + 1, lamp.Clicks);
        }
    }

    [Fact] public void AlreadyThereSendsNothing()
    {
        Setup(2);
        c.Perform(new GoTo(2));
        Assert.Equal(new Status.Already(2), c.Status); Assert.Empty(lamp.Commands);
    }

    [Fact] public void LongUseNeverLosesTheCount()
    {
        Setup();
        for (int i = 1; i <= 200; i++) { Do(new GoTo(i * 5 % 8)); Assert.Equal(i * 5 % 8, lamp.Mode); }
        Assert.DoesNotContain(125, lamp.Counters);
    }

    [Fact] public void ChangingTheTargetMidMove()
    {
        for (int ticks = 0; ticks < 10; ticks++) for (int second = 0; second < 8; second++)
        {
            Setup();
            c.Perform(new GoTo(6)); lamp.Tick(ticks);
            Do(new GoTo(second));
            Assert.Equal(second, lamp.Mode); Assert.True(lamp.Glow);
            Assert.Equal(new Status.Now(second), c.Status);
        }
    }

    [Fact] public void OffMidMoveMakesEverythingDarkAndKeepsTheCount()
    {
        for (int ticks = 0; ticks < 10; ticks++)
        {
            Setup();
            c.Perform(new LampOn()); c.Perform(new GoTo(6)); lamp.Tick(ticks);
            Do(new LampOff());
            Assert.False(lamp.Glow); Assert.False(lamp.Lit);
            Do(new GoTo(3));
            Assert.Equal(3, lamp.Mode);
        }
    }

    [Fact] public void AdapterLostMidMoveIsShownAndKeepsTheCount()
    {
        for (int sent = 0; sent < 10; sent++)
        {
            Setup();
            lamp.FailAfter = sent;
            Do(new GoTo(6));
            Assert.Equal(new Status.NotSent(RadioResult.AdapterMissing), c.Status); Assert.False(c.Busy);
            lamp.FailAfter = int.MaxValue;
            Do(new GoTo(4));
            Assert.Equal(4, lamp.Mode);
        }
    }

    [Fact] public void SettingATimerSendsNothingToTheLamp()
    {
        Setup(3);
        Do(new Sleep(45));
        Assert.Empty(lamp.Commands); Assert.Equal(3, lamp.Mode);
        Assert.Equal(clock.Now.AddMinutes(45), memory.TimerEndsAt); Assert.Equal(45, memory.TimerMinutes);
        Assert.Equal(new Status.TimerSet(clock.Now.AddMinutes(45)), c.Status);
    }

    [Fact] public void AnotherTimeReplacesTheTimerAndTheSameOneCancelsIt()
    {
        Setup();
        c.Perform(new Sleep(15)); clock.Now += TimeSpan.FromMinutes(1); c.Perform(new Sleep(60));
        Assert.Equal(clock.Now.AddMinutes(60), memory.TimerEndsAt); Assert.Equal(60, memory.TimerMinutes);
        c.Perform(new Sleep(60));
        Assert.Null(memory.TimerEndsAt); Assert.Equal(new Status.TimerCancelled(), c.Status);
    }

    [Fact] public void ATimerThatIsOverDoesNotTurnTheNextPressIntoACancel()
    {
        Setup();
        c.Perform(new Sleep(30)); clock.Now += TimeSpan.FromMinutes(31);
        c.Perform(new Sleep(30));
        Assert.Equal(clock.Now.AddMinutes(30), memory.TimerEndsAt);
    }

    [Fact] public void TimerEndsDarkAndTheNextColourIsRight()
    {
        for (int to = 0; to < 8; to++)
        {
            Setup(3);
            c.Perform(new LampOn()); Do(new Sleep(30));
            clock.Now += TimeSpan.FromMinutes(30);
            Do(new ScheduledOff());
            Assert.False(lamp.Lit); Assert.False(lamp.Glow); Assert.Null(memory.TimerEndsAt);
            Do(new GoTo(to));
            Assert.Equal(to, lamp.Mode); Assert.True(lamp.Glow);
        }
    }

    [Fact] public void OffCancelsTheTimerOnlyIfItWasSent()
    {
        Setup();
        c.Perform(new Sleep(30));
        lamp.FailAfter = 0;
        Do(new LampOff());
        Assert.NotNull(memory.TimerEndsAt);
        lamp.FailAfter = int.MaxValue;
        Do(new LampOff());
        Assert.Null(memory.TimerEndsAt);
    }

    [Fact] public void ATimerSetWhileOffIsBeingSentSurvives()
    {
        Setup();
        c.Perform(new Sleep(15)); c.Perform(new LampOff()); Do(new Sleep(30));
        Assert.Equal(clock.Now.AddMinutes(30), memory.TimerEndsAt);
    }

    [Fact] public void BrightnessKeepsTheWarmth()
    {
        Setup();
        Do(Warm);
        foreach (int percent in new[] { 25, 50, 75, 100 })
        {
            Do(new Level(percent));
            Assert.Equal(new White(percent, 0), memory.White); Assert.Equal(0, lamp.Cold);
            Assert.Equal(LampLogic.White(percent / 100.0, 0).Warm, lamp.Warm);
        }
    }

    [Fact] public void BrightnessRightAfterAPresetUsesTheNewWarmth()
    {
        for (int ticks = 0; ticks < 3; ticks++)
        {
            Setup();
            c.Perform(Cold); lamp.Tick(ticks);
            Do(new Level(25));
            Assert.Equal(new White(25, 100), memory.White); Assert.Equal((64, 0), (lamp.Cold, lamp.Warm));
        }
    }

    [Fact] public void FirstColourPressAsksThenMoves()
    {
        foreach (bool glow in new[] { true, false })
        {
            Setup(2, glow, new(-1, Glow.Unknown));
            Do(new GoTo(6));
            Assert.True(c.Asking); Assert.Equal(new Status.Asking(), c.Status); Assert.True(lamp.Glow);
            Do(new StillChanging());
            Assert.True(c.Asking);
            Do(new Seen(lamp.Mode));
            Assert.False(c.Asking); Assert.Equal(6, lamp.Mode);
        }
    }

    [Fact] public void CancelledFixKeepsTheCount()
    {
        foreach (bool glow in new[] { true, false })
        {
            Setup(2, glow);
            Do(new Fix()); c.Perform(new CancelFix());
            Do(new GoTo(1));
            Assert.Equal(1, lamp.Mode);
        }
    }

    [Fact] public void FixCorrectsAWrongCount()
    {
        Setup(); lamp.Mode = 1;
        Do(new Fix()); c.Perform(new Seen(1));
        Assert.Equal(new Status.Noted(1), c.Status);
        Do(new GoTo(2));
        Assert.Equal(2, lamp.Mode);
    }

    [Fact] public void GlowOnTakesOneStepAndNamesTheMode()
    {
        Setup(2, glow: false);
        Do(new GlowOn());
        Assert.Equal(3, lamp.Mode); Assert.Equal(new Status.Now(3), c.Status); Assert.Equal(1, lamp.Clicks);
    }

    [Fact] public void WhiteSwitchesTheLampOnFirstAndOnlyOnce()
    {
        Setup();
        Do(Warm);
        Assert.True(lamp.Lit); Assert.Equal((0, 255), (lamp.Cold, lamp.Warm));
        Do(Cold);
        Assert.Equal((255, 0), (lamp.Cold, lamp.Warm));
        Assert.Single(lamp.Commands, Commands.LampOn); Assert.Equal(0, lamp.Clicks);
    }

    [Fact] public void SliderSendsOnlyTheLatestWaitingLevel()
    {
        Setup();
        for (int b = 1; b <= 100; b++) c.Perform(new SetWhite(new(b, 50)));
        Assert.Equal(new White(100, 50), c.White);
        lamp.Finish();
        Assert.Equal((255, 255), (lamp.Cold, lamp.Warm)); Assert.InRange(lamp.Commands.Count, 1, 3);
    }

    [Fact] public void TooManyStepsAreRefusedVisibly()
    {
        Setup();
        for (int i = 0; i < 6; i++) c.Perform(new Brighter()); // one on air, five waiting
        Assert.IsType<Status.Sent>(c.Status);
        c.Perform(new Brighter());
        Assert.Equal(new Status.Busy(), c.Status);
        lamp.Finish();
        Assert.Equal(6, lamp.Commands.Count);
    }

    [Fact] public void ScheduledOffIsRepeatedButClicksOnce()
    {
        Setup(4);
        Do(new ScheduledOff());
        Assert.False(lamp.Glow);
        Assert.Equal(2, lamp.Commands.Count(x => x == Commands.LampOff)); Assert.Equal(1, lamp.Clicks);
    }

    [Fact] public void SavedLightSetsWhiteThenGlow()
    {
        Setup();
        Do(new Saved(new White(50, 0), 2));
        Assert.Equal((0, 128), (lamp.Cold, lamp.Warm)); Assert.Equal(2, lamp.Mode);
        Do(new Saved(null, GlowOffMode));
        Assert.False(lamp.Glow); Assert.True(lamp.Lit);
    }

    [Fact] public void WhiteRightAfterOffStillLightsTheLamp()
    {
        foreach (var action in new[] { Warm, new Saved(new White(100, 0), null) }) for (int ticks = 0; ticks < 3; ticks++)
        {
            Setup();
            Do(new LampOn());
            c.Perform(new LampOff()); lamp.Tick(ticks);
            Do(action);
            Assert.True(lamp.Lit); Assert.Equal((0, 255), (lamp.Cold, lamp.Warm));
        }
    }

    [Fact] public void WhiteLightsTheLampAfterTheRemoteSwitchedItOff()
    {
        Setup();
        Do(Warm);
        lamp.Lit = false; clock.Now += TimeSpan.FromMinutes(5);
        Do(Cold);
        Assert.True(lamp.Lit); Assert.Equal((255, 0), (lamp.Cold, lamp.Warm));
    }

    [Fact] public void QuickFixAnswerIsNotLost()
    {
        Setup(1, true, new(4));
        c.Perform(new Fix()); Do(new Seen(1));
        Assert.False(c.Asking);
        Do(new GoTo(2));
        Assert.Equal(2, lamp.Mode);
    }

    [Fact] public void AnswerWhileTheColourChangesIsRefusedVisibly()
    {
        Setup(1);
        Do(new Fix());
        c.Perform(new StillChanging()); c.Perform(new Seen(1));
        Assert.Equal(new Status.Busy(), c.Status);
        lamp.Finish();
        Assert.True(c.Asking);
    }

    [Fact] public void FixQuestionSurvivesARestart()
    {
        Setup(2, true, new(-1, Glow.Unknown));
        Do(new GoTo(5));
        c = new(memory, lamp, clock);
        Assert.True(c.Asking);
        Do(new Seen(2));
        Assert.Equal(5, lamp.Mode); Assert.False(c.Asking);
    }

    [Fact] public void CancelledFixDoesNotSwitchTheBacklightOnLater()
    {
        Setup(2, glow: false);
        c.Perform(Warm); c.Perform(new Fix()); Do(new CancelFix());
        Assert.False(lamp.Glow); Assert.IsNotType<Status.Asking>(c.Status);
    }

    [Fact] public void FailureOfOnlyTheRepeatedOffIsNotReported()
    {
        for (int sent = 0; sent < 4; sent++)
        {
            Setup(4);
            lamp.FailAfter = sent;
            Do(new ScheduledOff());
            Assert.Equal(sent < 2, c.Status.IsError);
        }
    }

    [Fact] public void RememberedLevelIsTheOneReallySent()
    {
        Setup();
        Do(new Saved(new White(40, 10), null));
        Assert.Equal(new White(40, 10), memory.White);
        lamp.FailAfter = 0;
        Do(Cold);
        Assert.Equal(new White(40, 10), memory.White); Assert.Equal(new White(40, 10), c.White);
    }

    [Fact] public void OldErrorCanBeCleared()
    {
        Setup();
        lamp.FailAfter = 0;
        Do(new LampOn()); c.ClearError();
        Assert.Equal(new Status.Ready(), c.Status);
    }

    [Fact] public void DoneIsCalledOnceWhenEverythingWasSent()
    {
        Setup();
        var results = new List<Status>();
        c.PerformThen(new ScheduledOff(), results.Add);
        Assert.Empty(results);
        lamp.Finish();
        Do(new LampOn());
        Assert.Equal([new Status.Sent(new ScheduledOff())], results);
    }
}
