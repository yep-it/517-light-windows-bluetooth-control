namespace LampRemote;

/// <summary>
/// Decides what to send and in which order, and counts backlight steps. One packet at a time.
/// Not thread safe: use it from one thread only.
/// </summary>
public sealed class LampController
{
    const int HoldMs = 750, PairHoldMs = 1500, MaxSteps = 5;
    static readonly TimeSpan LitFor = TimeSpan.FromMinutes(1);

    enum Kind { White, Step, Glow, Other }

    sealed class Job(Cmd cmd, Kind kind, Status status, Action? onSent = null)
    {
        public Cmd Cmd => cmd;
        public Kind Kind => kind;
        public Status Status => status;
        public Action? OnSent => onSent;
        public int HoldMs { get; init; } = LampController.HoldMs;
        /// <summary>A repeat whose failure does not matter, because the same command was already sent.</summary>
        public bool Repeat { get; init; }
    }

    readonly ILampMemory memory;
    readonly ILampRadio radio;
    readonly TimeProvider clock;
    readonly List<Job> queue = [];
    int? target;
    int stepsTotal;
    /// <summary>An answer to the Fix question that came while something was still being sent.</summary>
    int? earlyAnswer;
    bool changingColour;
    /// <summary>When this app last lit the lamp. Not trusted for long, because the remote may switch the lamp off.</summary>
    DateTimeOffset? litAt;
    /// <summary>The white level asked for last, while it may still be waiting to be sent.</summary>
    White? latestWhite;
    /// <summary>The command being sent.</summary>
    Cmd? onAir;

    public LampController(ILampMemory memory, ILampRadio radio, TimeProvider clock)
    {
        (this.memory, this.radio, this.clock) = (memory, radio, clock);
        if (memory.Asking) Status = new Status.Asking();
    }

    public event Action? Changed;
    /// <summary>Somebody asked for this. It may still fail.</summary>
    public event Action<LampAction>? Asked;
    public Status Status { get; private set; } = new Status.Ready();
    public bool Busy { get; private set; }
    /// <summary>True while the user is being asked which colour the backlight shows.</summary>
    public bool Asking => memory.Asking;
    /// <summary>The white level asked for last, or else sent last.</summary>
    public White White => latestWhite ?? memory.White;

    /// <summary>The length of the timer that should be running in the lamp.</summary>
    public int? RunningTimer => memory.TimerEndsAt > Now ? memory.TimerMinutes : null;

    /// <summary>What a timer button does: the time that is already running is cancelled.</summary>
    public LampAction TimerPressed(int minutes) => RunningTimer == minutes ? new LampAction.CancelSleep() : new LampAction.Sleep(minutes);

    DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>For when the reason, such as a missing adapter, is gone.</summary>
    public void ClearError()
    {
        if (!Status.IsError || Busy) return;
        Status = new Status.Ready();
        Notify();
    }

    public void Perform(LampAction action)
    {
        Asked?.Invoke(action);
        NoticeTimer();
        var sent = new Status.Sent(action);
        switch (action)
        {
            case LampAction.LampOn: Once(new(Commands.LampOn, Kind.Other, sent, () => litAt = Now)); break;
            case LampAction.LampOff: Off(sent, times: 1); break;
            // Repeated because nobody is there to notice a miss. "Off" twice does not switch anything twice.
            case LampAction.ScheduledOff: Off(sent, times: 2); break;
            case LampAction.Night: SetWhite(Commands.Night, sent); break;
            case LampAction.Brighter: Step(Commands.Brighter, sent); break;
            case LampAction.Dimmer: Step(Commands.Dimmer, sent); break;
            case LampAction.Colder: Step(Commands.Colder, sent); break;
            case LampAction.Warmer: Step(Commands.Warmer, sent); break;
            case LampAction.SetWhite a: SetWhite(a.White, sent); break;
            case LampAction.Level a: SetWhite(new White(a.Percent, White.Tone), sent); break;
            case LampAction.GlowOn: GlowOn(sent); break;
            case LampAction.GlowOff: GlowOff(sent); break;
            case LampAction.GoTo a: GoTo(a.Mode); break;
            case LampAction.NextGlow: NextGlow(sent); break;
            case LampAction.Fix: memory.Wanted = -1; Ask(); break;
            case LampAction.Seen a: Seen(a.Mode); break;
            case LampAction.StillChanging: StillChanging(sent); break;
            case LampAction.CancelFix: StopGlow(); Status = new Status.Ready(); break;
            case LampAction.Sleep a: SetTimer(a.Minutes, sent); break;
            case LampAction.CancelSleep: SetTimer(0, sent); break;
            case LampAction.Pair: Once(new(Commands.Pair, Kind.Other, sent) { HoldMs = PairHoldMs }); break;
            case LampAction.Saved a:
                if (a.White is { } white) SetWhite(white, sent);
                if (a.Glow == LampAction.GlowOffMode) GlowOff(sent);
                else if (a.Glow is { } mode) GoTo(mode);
                break;
            default: throw new ArgumentException($"Unknown action {action}");
        }
        if (Busy) Notify(); else Next();
    }

    /// <summary>Calls <paramref name="done"/> once when everything has been sent or has failed.</summary>
    public void PerformThen(LampAction action, Action<Status> done)
    {
        Perform(action);
        if (!Busy) { done(Status); return; }
        bool finished = false;
        Changed += Listen;

        void Listen()
        {
            if (Busy || finished) return;
            finished = true;
            Changed -= Listen;
            done(Status);
        }
    }

    /// <summary>Replaces a timer still waiting to be sent. 0 cancels the one in the lamp.</summary>
    void SetTimer(int minutes, Status sent)
    {
        queue.RemoveAll(j => j.Cmd.Code == Commands.TimerCode);
        queue.Add(new(Commands.Timer(minutes), Kind.Other, sent, () =>
        {
            memory.TimerMinutes = minutes;
            memory.TimerEndsAt = minutes == 0 ? null : Now.AddMinutes(minutes);
            Status = memory.TimerEndsAt is { } at ? new Status.TimerSet(at) : new Status.TimerCancelled();
            // The lamp blinks, and nobody knows how far that moves the backlight. So the next colour asks first.
            litAt = null;
            earlyAnswer = null;
            memory.Position = -1;
            memory.Glow = Glow.Unknown;
            if (target is { } mode) GoTo(mode);
        }));
    }

    /// <summary>After the lamp went off by itself, what the app believed to be lit is not.</summary>
    void NoticeTimer()
    {
        if (!(memory.TimerEndsAt <= Now)) return;
        memory.TimerEndsAt = null;
        litAt = null;
        if (memory.Glow == Glow.On) memory.Glow = Glow.Unknown;
    }

    void Once(Job job) { if (queue.All(j => j.Cmd != job.Cmd)) queue.Add(job); }

    void SetWhite(White w, Status sent)
    {
        latestWhite = w;
        var (cold, warm) = LampLogic.White(w.Brightness / 100.0, w.Tone / 100.0);
        SetWhite(Commands.White(cold, warm), sent, () => memory.White = w);
    }

    /// <summary>Replaces any white level still waiting. See <see cref="Next"/> for switching the lamp on first.</summary>
    void SetWhite(Cmd cmd, Status sent, Action? onSent = null)
    {
        queue.RemoveAll(j => j.Kind == Kind.White);
        queue.Add(new(cmd, Kind.White, sent, () => { litAt = Now; onSent?.Invoke(); }));
    }

    bool RecentlyLit => litAt is { } at && Now - at >= TimeSpan.Zero && Now - at < LitFor;

    void Step(Cmd cmd, Status sent)
    {
        if (queue.Count(j => j.Kind == Kind.Step) >= MaxSteps) Status = new Status.Busy();
        else queue.Add(new(cmd, Kind.Step, sent));
    }

    void Off(Status sent, int times)
    {
        queue.Clear();
        StopGlow();
        // Before Off, because the lamp may blink. A timer just being sent will be in the lamp too.
        if (RunningTimer != null || onAir?.Code == Commands.TimerCode) SetTimer(0, sent);
        for (int i = 0; i < times; i++)
        {
            queue.Add(new(Commands.LampOff, Kind.Other, sent, () => litAt = null) { Repeat = i > 0 });
            queue.Add(new(Commands.GlowOff, Kind.Glow, sent, () => memory.Glow = Glow.Off) { Repeat = i > 0 });
        }
    }

    void StopGlow()
    {
        target = null;
        earlyAnswer = null;
        changingColour = false;
        memory.Wanted = -1;
        memory.Asking = false;
        queue.RemoveAll(j => j.Kind == Kind.Glow);
    }

    void GlowOff(Status sent)
    {
        StopGlow();
        queue.Add(new(Commands.GlowOff, Kind.Glow, sent, () => memory.Glow = Glow.Off));
    }

    /// <summary>Lights the backlight in whatever mode comes next: one step instead of up to a full round.</summary>
    void GlowOn(Status sent)
    {
        StopGlow();
        if (memory.Glow == Glow.Unknown) queue.Add(new(Commands.GlowOff, Kind.Glow, sent, () => memory.Glow = Glow.Off));
        queue.Add(new(Commands.GlowOn, Kind.Glow, sent, () =>
        {
            GlowTurnedOn();
            if (memory.Position >= 0) Status = new Status.Now(memory.Position);
        }));
    }

    void GoTo(int mode)
    {
        StopGlow();
        if (memory.Position < 0) { Ask(); memory.Wanted = mode; return; }
        stepsTotal = LampLogic.StepsTo(memory.Position, mode, memory.Glow == Glow.On);
        // While something is being sent the state is about to change, so let the planner decide.
        if (stepsTotal == 0 && !Busy) Status = new Status.Already(mode); else target = mode;
    }

    /// <summary>"Backlight on" is harmless when it is already lit, and gives the user a colour to look at.</summary>
    void Ask()
    {
        int wanted = memory.Wanted;
        StopGlow();
        memory.Wanted = wanted;
        memory.Asking = true;
        queue.Add(new(Commands.GlowOn, Kind.Glow, new Status.Asking(), GlowTurnedOn));
    }

    void NextGlow(Status sent)
    {
        if (Asking) { StillChanging(sent); return; }
        if (memory.Position >= 0)
        {
            // Counted from where it will be after everything asked for so far.
            bool lighting = memory.Glow != Glow.On && (onAir == Commands.GlowOn || queue.Any(j => j.Cmd == Commands.GlowOn));
            GoTo(LampLogic.Mod((target ?? memory.Position + (lighting ? 1 : 0)) + 1, LampLogic.Modes));
            return;
        }
        if (queue.Count(j => j.Cmd == Commands.GlowOn) >= MaxSteps) { Status = new Status.Busy(); return; }
        // "Off" is harmless if it is dark already, and nobody knows.
        queue.Add(new(Commands.GlowOff, Kind.Glow, sent, () => memory.Glow = Glow.Off));
        queue.Add(new(Commands.GlowOn, Kind.Glow, sent, GlowTurnedOn));
    }

    bool GlowIsChanging => target != null || onAir == Commands.GlowOn || onAir == Commands.GlowOff || queue.Any(j => j.Kind == Kind.Glow);

    void Seen(int mode)
    {
        if (!Asking && GlowIsChanging) { Status = new Status.Busy(); return; }
        if (Busy)
        {
            // While the colour is changing, the answer may be about the old one. Otherwise keep it until idle.
            if (changingColour) Status = new Status.Busy(); else earlyAnswer = mode;
            return;
        }
        int wanted = memory.Wanted;
        StopGlow();
        memory.Position = mode;
        memory.Glow = Glow.On;
        Status = new Status.Noted(mode);
        if (wanted >= 0) GoTo(wanted);
    }

    void StillChanging(Status sent)
    {
        if (!Asking) return;
        if (Busy) { Status = new Status.Busy(); return; }
        changingColour = true;
        queue.Add(new(Commands.GlowOff, Kind.Glow, sent, () => memory.Glow = Glow.Off));
        queue.Add(new(Commands.GlowOn, Kind.Glow, sent, GlowTurnedOn));
    }

    /// <summary>The only place that counts a step.</summary>
    void GlowTurnedOn()
    {
        if (memory.Glow == Glow.Unknown) memory.Position = -1;
        else if (memory.Glow == Glow.Off && memory.Position >= 0) memory.Position = LampLogic.Mod(memory.Position + 1, LampLogic.Modes);
        memory.Glow = Glow.On;
    }

    /// <summary>Plans one command at a time from the current state, so a changed target or a failure never loses the count.</summary>
    Job? NextGlowJob()
    {
        if (target is not { } mode) return null;
        int left = LampLogic.StepsTo(memory.Position, mode, memory.Glow == Glow.On);
        if (left == 0) { target = null; Status = new Status.Now(mode); return null; }
        if (left > stepsTotal) stepsTotal = left;
        var moving = new Status.Moving(mode, stepsTotal - left + 1, stepsTotal);
        return memory.Glow == Glow.Off
            ? new(Commands.GlowOn, Kind.Glow, moving, GlowTurnedOn)
            : new(Commands.GlowOff, Kind.Glow, moving, () => memory.Glow = Glow.Off);
    }

    void Next()
    {
        Busy = false;
        if (queue.Count == 0)
        {
            changingColour = false;
            if (earlyAnswer is { } answer) { earlyAnswer = null; Seen(answer); }
        }
        Job? job = queue.FirstOrDefault();
        if (job != null) queue.RemoveAt(0); else job = NextGlowJob();
        if (job?.Kind == Kind.White && !RecentlyLit)
        {
            // A white level alone may not light a lamp that is off, and "on" does nothing if it is already lit.
            queue.Insert(0, job);
            job = new(Commands.LampOn, Kind.Other, job.Status, () => litAt = Now);
        }
        Busy = job != null;
        onAir = job?.Cmd;
        if (job == null)
        {
            latestWhite = null;
            if (Asking) Status = new Status.Asking();
            else if (Status is Status.Busy) Status = new Status.Ready();
            Notify();
            return;
        }
        Status = job.Status;
        Notify();
        memory.Counter = LampLogic.NextCounter(memory.Counter);
        byte[] packet = LampProtocol.Encode(job.Cmd, memory.Id, memory.Counter, Random.Shared.Next(1, LampProtocol.SeedMax));
        radio.Send(packet, job.HoldMs, result =>
        {
            if (result == RadioResult.Ok) { job.OnSent?.Invoke(); Next(); }
            else if (job.Repeat) { queue.RemoveAll(j => j.Repeat); Next(); }
            else Fail(result);
        });
    }

    void Fail(RadioResult why)
    {
        queue.Clear();
        StopGlow();
        latestWhite = null;
        Busy = false;
        onAir = null;
        Status = new Status.NotSent(why);
        Notify();
    }

    void Notify() => Changed?.Invoke();
}
