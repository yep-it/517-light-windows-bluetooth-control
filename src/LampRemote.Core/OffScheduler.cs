namespace LampRemote;

/// <summary>Switches the lamp off at the daily off time. Call <see cref="Tick"/> every few seconds.</summary>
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

    /// <summary>After the daily off time was changed.</summary>
    public void Arm()
    {
        if (!sending) firstTry = null;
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
        var now = clock.GetUtcNow();
        if (sending || !(state.DailyDueAt <= now)) return;
        // One that is being retried is not missed.
        if (firstTry == null && now - state.DailyDueAt >= TooLate)
        {
            Arm();
            Missed?.Invoke();
            return;
        }
        sending = true;
        firstTry ??= now;
        controller.PerformThen(new LampAction.ScheduledOff(), Finished);
    }

    void Finished(Status status)
    {
        sending = false;
        if (status.IsError && clock.GetUtcNow() - firstTry < RetryFor) return; // the next tick tries again
        firstTry = null;
        Arm();
        if (status.IsError) Failed?.Invoke(status);
    }
}
