using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LampRemote.Windows;

namespace LampRemote.Ui;

/// <summary>Everything needed every day, on one page.</summary>
partial class LampPage : UserControl
{
    static readonly int[] TimerPresets = [15, 30, 45, 60];

    readonly LampController lamp;
    readonly StateStore state;
    readonly OffScheduler scheduler;
    readonly Action saveLight;
    readonly Button[] modes = new Button[LampLogic.Modes];
    readonly Button[] answers = new Button[LampLogic.SteadyModes];
    readonly Button[] timers;
    readonly Button otherTimer;
    readonly Dictionary<DayOfWeek, Button> days = [];
    IReadOnlyList<SavedLight>? shownSaved;
    White? shownWhite;
    bool filling;

    public LampPage(LampController lamp, StateStore state, OffScheduler scheduler, Action saveLight)
    {
        (this.lamp, this.state, this.scheduler, this.saveLight) = (lamp, state, scheduler, saveLight);
        InitializeComponent();

        Add(Main, "On", new LampAction.LampOn(), "Light", "Ink");
        Add(Main, "Off", new LampAction.LampOff());
        Add(Main, "Night", new LampAction.Night(), "Night");
        Add(Presets, "Warm", LampAction.Warm, "Warm", "Ink");
        Add(Presets, "Neutral", LampAction.Neutral, "Neutral", "Ink");
        Add(Presets, "Cold", LampAction.Cold, "Cold", "Ink");
        foreach (int percent in new[] { 25, 50, 75, 100 }) Add(Percents, $"{percent}%", new LampAction.Level(percent));
        Add(Steps, "Light −", new LampAction.Dimmer());
        Add(Steps, "Light +", new LampAction.Brighter());
        Add(Steps, "K −", new LampAction.Warmer());
        Add(Steps, "K +", new LampAction.Colder());
        Brightness.ValueChanged += (_, _) => ShowPercent();
        ShowPercent();
        Brightness.Chosen += SendSliders;
        Tone.Chosen += SendSliders;

        foreach (int mode in new[] { 0, 1, 2, 7, 3, 4, 5, 6 }) // slow first, then faster and faster
        {
            modes[mode] = Look.ModeKey("", mode, () => lamp.Perform(new LampAction.GoTo(mode)));
            (mode < LampLogic.SteadyModes ? SteadyModes : CycleModes).Children.Add(modes[mode]);
        }
        Add(GlowKeys, "Glow on", new LampAction.GlowOn());
        Add(GlowKeys, "Glow off", new LampAction.GlowOff());
        Add(GlowKeys, "Next", new LampAction.NextGlow()).ToolTip = "One step to the next colour, whatever the app believes";
        Add(GlowKeys, "Fix", new LampAction.Fix()).ToolTip = "The backlight shows a different colour than you chose";
        for (int i = 0; i < answers.Length; i++)
        {
            int mode = i;
            Answers.Children.Add(answers[i] = Look.ModeKey("", mode, () => lamp.Perform(new LampAction.Seen(mode))));
        }
        OtherAnswers.Children.Add(Look.ModeKey("Colours keep changing", LampLogic.SteadyModes, () => lamp.Perform(new LampAction.StillChanging())));
        Add(OtherAnswers, "Cancel", new LampAction.CancelFix());

        timers = [.. TimerPresets.Select(minutes => Look.Key(Texts.Short(minutes), () => lamp.Perform(lamp.TimerPressed(minutes))))];
        foreach (var button in timers) Timers.Children.Add(button);
        Timers.Children.Add(otherTimer = Look.Key("Other", OtherPressed));
        StartOther.Click += (_, _) => StartOtherTimer();
        CancelOther.Click += (_, _) => { OtherTime.ShowIf(false); otherTimer.Focus(); };
        Minutes.TextChanged += (_, _) => StartOther.IsEnabled = OtherMinutes != null;
        Minutes.KeyDown += (_, e) => { if (e.Key == Key.Enter) StartOtherTimer(); };
        StartOther.IsEnabled = false;
        OtherTime.ShowIf(false);

        foreach (var day in Texts.Week) Days.Children.Add(days[day] = Look.Key(Texts.Day(day), () => ToggleDay(day)));
        DailyOn.OnSwitched(on => { if (on != state.DailyOff.Enabled) StoreDaily(state.DailyOff with { Enabled = on }); });
        DailyTime.LostKeyboardFocus += (_, _) => StoreTime();
        DailyTime.KeyDown += (_, e) => { if (e.Key == Key.Enter) StoreTime(); };
    }

    Button Add(Panel row, string label, LampAction action, string fill = "Plain", string ink = "Light")
    {
        var button = Look.Key(label, () => lamp.Perform(action));
        (button.Background, button.Foreground) = (Look.Brush(fill), Look.Brush(ink));
        row.Children.Add(button);
        return button;
    }

    void ShowPercent() => BrightnessText.Text = $"{Brightness.Number}%";

    /// <summary>What the sliders show, for saving it.</summary>
    public White White => new(Brightness.Number, Tone.Number);

    void SendSliders() => lamp.Perform(new LampAction.SetWhite(White));

    public void Refresh()
    {
        if (lamp.White != shownWhite)
        {
            shownWhite = lamp.White;
            Brightness.Show(lamp.White.Brightness);
            Tone.Show(lamp.White.Tone);
        }

        var names = state.ModeNames;
        for (int i = 0; i < modes.Length; i++) modes[i].Content = names[i];
        for (int i = 0; i < answers.Length; i++) answers[i].Content = names[i];
        Glow.ShowIf(!lamp.Asking);
        Fix.ShowIf(lamp.Asking);
        // The user may have asked by voice and not be at the PC's mouse.
        var spoken = lamp.Asking && state.VoiceControl ? state.VoiceSetup().Phrases.FirstOrDefault(p => p.Value is [LampAction.Seen]).Key : null;
        Question.Text = "Look at the backlight for 5 seconds. What colour is it now?" + (spoken == null ? "" : $" Press it, or say for example “{spoken}”.");
        if (!ReferenceEquals(shownSaved, state.Saved)) FillSaved();

        int? running = lamp.RunningTimer;
        for (int i = 0; i < timers.Length; i++) Look.Highlight(timers[i], running == TimerPresets[i]);
        bool other = running is { } minutes && !TimerPresets.Contains(minutes);
        otherTimer.Content = other ? Texts.Short(running!.Value) : "Other";
        Look.Highlight(otherTimer, other);
        TimerText.ShowIf(running != null);
        if (running != null) TimerText.Text = $"{Texts.OffAt(state.TimerEndsAt!.Value)}. It counts down by itself, so you can switch the PC off. Press the highlighted time to cancel.";

        RefreshDaily();
    }

    void FillSaved()
    {
        shownSaved = state.Saved;
        Saved.Children.Clear();
        foreach (var light in state.Saved)
        {
            void Press() => lamp.Perform(light.ToAction());
            Saved.Children.Add(light.Glow is >= 0 and int mode ? Look.ModeKey(light.Name, mode, Press) : Look.Key(light.Name, Press));
        }
        var add = Look.Key("+ Save", saveLight);
        add.ToolTip = "Save a light you like, then get it back with one click";
        Saved.Children.Add(add);
    }

    int? OtherMinutes => int.TryParse(Minutes.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int m) && m is >= 1 and <= LampAction.MaxSleep ? m : null;

    /// <summary>Cancels a running timer of another length, like the presets do, or asks for the time.</summary>
    void OtherPressed()
    {
        if (lamp.RunningTimer is { } running && !TimerPresets.Contains(running)) { lamp.Perform(new LampAction.CancelSleep()); return; }
        OtherTime.ShowIf(true);
        Minutes.Text = "";
        Minutes.Focus();
    }

    void StartOtherTimer()
    {
        if (OtherMinutes is not { } minutes) return;
        OtherTime.ShowIf(false);
        lamp.Perform(new LampAction.Sleep(minutes));
        otherTimer.Focus();
    }

    void ToggleDay(DayOfWeek day)
    {
        var chosen = state.DailyOff.Days;
        StoreDaily(state.DailyOff with { Days = chosen.Contains(day) ? [.. chosen.Where(d => d != day)] : [.. chosen, day] });
    }

    void StoreTime()
    {
        if (filling) return;
        if (TimeOnly.TryParse(DailyTime.Text, CultureInfo.CurrentCulture, out var time) || TimeOnly.TryParse(DailyTime.Text, CultureInfo.InvariantCulture, out time))
        {
            if (time != state.DailyOff.Time) { StoreDaily(state.DailyOff with { Time = time }); return; }
        }
        ShowTime(); // back to the last valid time
    }

    void StoreDaily(DailyOff daily)
    {
        state.DailyOff = daily;
        scheduler.Arm();
        ShowTime();
        RefreshDaily();
        DailyChanged?.Invoke();
    }

    public event Action? DailyChanged;

    public void ShowTime()
    {
        filling = true;
        DailyTime.Text = Texts.Clock(state.DailyOff.Time);
        filling = false;
    }

    void RefreshDaily()
    {
        var daily = state.DailyOff;
        if (!DailyTime.IsKeyboardFocused) ShowTime();
        DailyOn.IsChecked = daily.Enabled;
        foreach (var (day, button) in days) Look.Highlight(button, daily.Days.Contains(day));
        DailyNext.Text = !daily.Enabled ? "" : state.DailyDueAt is { } at ? $"Next: {Texts.Day(at.ToLocalTime().DayOfWeek)} {Texts.Clock(at)}" : "Choose at least one day";
        DailyNext.Foreground = Look.Brush(daily.Enabled && state.DailyDueAt == null ? "Error" : "Quiet");
        DailyNote.ShowIf(daily.Enabled);
        DailyNote.Text = "Unlike the sleep timer, this needs the PC. It must be on" + (WakeTimer.WakingAllowed() ? " or asleep, not switched off." : ", because the power settings do not let timers wake it.");
    }
}
