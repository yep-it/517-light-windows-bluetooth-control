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

    [Fact] public void TheLampItselfCountsDown()
    {
        Setup(3);
        Do(new Sleep(240));
        Assert.Equal([new Cmd(0x41, 240)], lamp.Commands); Assert.Equal(240, lamp.Timer);
        Assert.Equal(clock.Now.AddMinutes(240), memory.TimerEndsAt); Assert.Equal(240, c.RunningTimer);
        Assert.Equal(new Status.TimerSet(clock.Now.AddMinutes(240)), c.Status);
        clock.Now += TimeSpan.FromMinutes(240);
        Assert.Null(c.RunningTimer);
    }

    [Fact] public void ATimerThatWasNotSentIsNotShown()
    {
        Setup();
        lamp.FailAfter = 0;
        Do(new Sleep(30));
        Assert.True(c.Status.IsError); Assert.Null(c.RunningTimer); Assert.Equal(0, memory.Position);
    }

    [Fact] public void PressingTheRunningTimeCancelsAndAnotherReplaces()
    {
        Setup();
        Do(c.TimerPressed(15)); Do(c.TimerPressed(60));
        Assert.Equal(60, lamp.Timer); Assert.Equal(60, c.RunningTimer);
        Do(c.TimerPressed(60));
        Assert.Equal(0, lamp.Timer); Assert.Null(c.RunningTimer); Assert.Equal(new Status.TimerCancelled(), c.Status);
        Do(c.TimerPressed(60));
        Assert.Equal(60, lamp.Timer);
    }

    [Fact] public void OnlyTheLastOfSeveralQuickTimersIsSent()
    {
        Setup();
        c.Perform(new LampOn());
        foreach (int minutes in new[] { 15, 30, 45 }) c.Perform(new Sleep(minutes));
        lamp.Finish();
        Assert.Equal([Commands.LampOn, new Cmd(0x41, 45)], lamp.Commands);
    }

    /// <summary>The lamp blinks when its timer is set, and nobody knows how far that moves the backlight.</summary>
    [Fact] public void AfterATimerTheColourIsAskedOnceAndThenRight()
    {
        for (int blink = 0; blink < 8; blink++) for (int to = 0; to < 8; to++) foreach (bool glow in new[] { true, false })
        {
            Setup(3, glow); lamp.BlinkSteps = blink;
            Do(new Sleep(30));
            Do(new GoTo(to));
            Assert.True(c.Asking);
            Do(new Seen(lamp.Mode));
            Assert.False(c.Asking); Assert.Equal(to, lamp.Mode); Assert.True(lamp.Glow);
            Do(new GoTo((to + 1) % 8));
            Assert.False(c.Asking); Assert.Equal((to + 1) % 8, lamp.Mode);
        }
    }

    [Fact] public void ATimerSetWhileTheColourIsMovingEndsInTheQuestion()
    {
        for (int ticks = 0; ticks < 10; ticks++)
        {
            Setup(); lamp.BlinkSteps = 3;
            c.Perform(new GoTo(6)); lamp.Tick(ticks);
            Do(new Sleep(30));
            Assert.True(c.Asking); Assert.True(lamp.Glow);
            Do(new Seen(lamp.Mode));
            Assert.Equal(6, lamp.Mode);
        }
    }

    [Fact] public void AnAnswerFromBeforeTheBlinkIsNotUsed()
    {
        Setup(1, true, new(4)); lamp.BlinkSteps = 2;
        c.Perform(new Fix()); c.Perform(new Seen(1)); Do(new Sleep(30));
        Assert.True(c.Asking);
        Do(new Seen(lamp.Mode)); Do(new GoTo(2));
        Assert.Equal(2, lamp.Mode);
    }

    [Fact] public void AfterTheLampWentOffByItselfEverythingStillWorks()
    {
        for (int to = 0; to < 8; to++)
        {
            Setup(3);
            Do(Warm); Do(new Sleep(30));
            Do(new Fix()); Do(new Seen(lamp.Mode)); // so the colour is known again while the timer runs
            clock.Now += TimeSpan.FromMinutes(30); lamp.TimerEnds();
            Do(new GoTo(to));
            Assert.Equal(to, lamp.Mode); Assert.True(lamp.Glow); Assert.Null(memory.TimerEndsAt);
            Do(Cold);
            Assert.True(lamp.Lit);
        }
    }

    /// <summary>Otherwise the lamp would go off by itself after it was switched on again.</summary>
    [Fact] public void OffAlsoCancelsTheTimerInTheLamp()
    {
        foreach (LampAction off in new LampAction[] { new LampOff(), new ScheduledOff() }) for (int ticks = 0; ticks < 2; ticks++)
        {
            Setup();
            c.Perform(new Sleep(30)); lamp.Tick(ticks); // also while the timer is just being sent
            Do(off);
            Assert.Equal(0, lamp.Timer); Assert.Null(c.RunningTimer); Assert.False(lamp.Lit); Assert.False(lamp.Glow);
            Assert.Single(lamp.Commands, new Cmd(0x41));
        }
    }

    [Fact] public void OffWithoutATimerSendsNoTimerCommand()
    {
        Setup();
        Do(new LampOff());
        Assert.Equal([Commands.LampOff, Commands.GlowOff], lamp.Commands);
    }

    [Fact] public void ATimerSetWhileOffIsBeingSentSurvives()
    {
        Setup();
        Do(new Sleep(15)); c.Perform(new LampOff()); Do(new Sleep(30));
        Assert.Equal(30, lamp.Timer); Assert.Equal(30, c.RunningTimer);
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

    /// <summary>Whatever the app believes: this is the way out when it is wrong.</summary>
    [Fact] public void NextAlwaysMovesOneStep()
    {
        for (int real = 0; real < 8; real++) foreach (int believed in new[] { -1, 0, 5 }) foreach (bool glow in new[] { true, false }) foreach (bool sure in new[] { true, false })
        {
            Setup(real, glow, new(believed, !sure ? Glow.Unknown : glow ? Glow.On : Glow.Off));
            Do(new NextGlow());
            Assert.Equal((real + 1) % 8, lamp.Mode); Assert.True(lamp.Glow); Assert.Equal(glow ? 2 : 1, lamp.Clicks);
            Assert.Equal(believed < 0 ? -1 : (believed + 1) % 8, memory.Position); Assert.False(c.Asking);
        }
    }

    [Fact] public void EveryNextCountsEvenIfSaidQuickly()
    {
        foreach (int believed in new[] { -1, 2 }) foreach (bool glow in new[] { true, false }) for (int ticks = 0; ticks < 6; ticks++)
        {
            Setup(2, glow, new(believed, glow ? Glow.On : Glow.Off));
            c.Perform(new NextGlow()); lamp.Tick(ticks); c.Perform(new NextGlow()); Do(new NextGlow());
            Assert.Equal(5, lamp.Mode); Assert.True(lamp.Glow); Assert.Equal(believed < 0 ? -1 : 5, memory.Position);
        }
    }

    [Fact] public void NextAfterGlowOnAndAfterAColourIsOneFurther()
    {
        for (int ticks = 0; ticks < 8; ticks++)
        {
            Setup(2, glow: false);
            c.Perform(new GlowOn()); lamp.Tick(ticks); Do(new NextGlow());
            Assert.Equal(4, lamp.Mode); Assert.Equal(4, memory.Position);
            Setup(2);
            c.Perform(new GoTo(5)); lamp.Tick(ticks); Do(new NextGlow());
            Assert.Equal(6, lamp.Mode); Assert.Equal(6, memory.Position);
        }
    }

    [Fact] public void NextWhileAskedKeepsTheQuestionOpen()
    {
        Setup(2, true, new(-1, Glow.Unknown));
        Do(new GoTo(0)); Do(new NextGlow());
        Assert.True(c.Asking); Assert.Equal(3, lamp.Mode);
        Do(new Seen(3));
        Assert.Equal(0, lamp.Mode);
    }

    [Fact] public void SayingWhatIsShowingCorrectsAWrongCountWithoutAnyClick()
    {
        for (int real = 0; real < 8; real++) for (int to = 0; to < 8; to++) foreach (int believed in new[] { -1, 0 })
        {
            Setup(real, true, new(believed, believed < 0 ? Glow.Unknown : Glow.On));
            Do(new Seen(real));
            Assert.Equal(0, lamp.Clicks); Assert.Empty(lamp.Commands); Assert.Equal(new Status.Noted(real), c.Status);
            Do(new GoTo(to));
            Assert.Equal(to, lamp.Mode); Assert.False(c.Asking);
        }
    }

    [Fact] public void WhatIsShowingCannotBeSaidWhileItChanges()
    {
        foreach (int believed in new[] { -1, 0 }) foreach (LampAction move in new LampAction[] { new NextGlow(), new GoTo(5) }) for (int ticks = 0; ticks < 2; ticks++)
        {
            if (believed < 0 && move is GoTo) continue; // asks instead of moving
            Setup(3, true, new(believed));
            c.Perform(move); lamp.Tick(ticks); c.Perform(new Seen(1));
            Assert.Equal(new Status.Busy(), c.Status);
            lamp.Finish();
            Assert.Equal(believed < 0 ? -1 : move is GoTo ? 5 : 1, memory.Position);
        }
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
