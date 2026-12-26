namespace LampRemote;

/// <summary>Switches the lamp off when the sleep timer ends and at the daily off time. Call <see cref="Tick"/> every few seconds.</summary>
public sealed class OffScheduler
{
    /// <summary>After this the user has probably decided otherwise, so the lamp is left alone.</summary>
    static readonly TimeSpan TooLate = TimeSpan.FromMinutes(15);
    /// <summary>After the PC wakes, the adapter needs a moment.</summary>
    static readonly TimeSpan RetryFor = TimeSpan.FromMinutes(1);

    readonly LampController controller;
    readonly StateStore state;
    readonly TimeProvider clock;
    bool sending;
    DateTimeOffset? firstTry;

    public OffScheduler(LampController controller, StateStore state, TimeProvider clock)
    {
        (this.controller, this.state, this.clock) = (controller, state, clock);
        if (state.DailyDueAt == null) Arm();
    }

    /// <summary>The PC was off or asleep at that time.</summary>
    public event Action? Missed;
    public event Action<Status>? Failed;

    /// <summary>When the PC must be awake next.</summary>
    public DateTimeOffset? NextDue => (state.TimerEndsAt, state.DailyDueAt) switch
    {
        ({ } timer, { } daily) => timer < daily ? timer : daily,
        var (timer, daily) => timer ?? daily,
    };

    /// <summary>After the daily off time was changed.</summary>
    public void Arm()
    {
        var daily = state.DailyOff;
        state.DailyDueAt = daily.Enabled ? Schedule.Next(clock.GetUtcNow(), daily.Time, daily.Days, clock.LocalTimeZone) : null;
    }

    /// <summary>After the clock or time zone was changed. A time that is already due is still handled.</summary>
    public void ClockChanged()
    {
        Tick();
        if (!(state.DailyDueAt <= clock.GetUtcNow())) Arm();
    }

    public void Tick()
    {
        if (sending) return;
        var now = clock.GetUtcNow();
        bool missed = false;
        // One that is being retried is not missed.
        if (firstTry == null && now - state.TimerEndsAt >= TooLate) { missed = true; controller.ClearTimer(); }
        if (firstTry == null && now - state.DailyDueAt >= TooLate) { missed = true; Arm(); }
        if (missed) Missed?.Invoke();
        if (!(state.TimerEndsAt <= now) && !(state.DailyDueAt <= now)) { firstTry = null; return; }

        sending = true;
        firstTry ??= now;
        controller.PerformThen(new LampAction.ScheduledOff(), Finished);
    }

    void Finished(Status status)
    {
        sending = false;
        var now = clock.GetUtcNow();
        if (status.IsError && now - firstTry < RetryFor) return; // the next tick tries again
        firstTry = null;
        // Still there if sending failed. One set in the meantime is left alone.
        if (state.TimerEndsAt <= now) controller.ClearTimer();
        if (state.DailyDueAt <= now) Arm();
        if (status.IsError) Failed?.Invoke(status);
    }
}
