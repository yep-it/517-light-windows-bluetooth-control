using System.Globalization;
using LampRemote.Windows;

namespace LampRemote.Ui;

static class Texts
{
    public const string AppName = "517 Light Control";
    public const string OffMissedTitle = "The lamp was not switched off";
    public const string OffMissed = "The PC was off or asleep at that time.";
    public const string SettingsLost = "The settings file was damaged. Please pair with the lamp again, in Settings.";

    /// <summary>Monday first.</summary>
    public static readonly DayOfWeek[] Week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static string Day(DayOfWeek day) => CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedDayName(day);

    /// <summary>Follows the 12 or 24 hour setting of Windows.</summary>
    public static string Clock(DateTimeOffset at) => at.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
    public static string Clock(TimeOnly time) => time.ToString("t", CultureInfo.CurrentCulture);

    /// <summary>"15m" or "1h".</summary>
    public static string Short(int minutes) => minutes % 60 == 0 ? $"{minutes / 60}h" : $"{minutes}m";

    public static string Of(RadioResult result) => result switch
    {
        RadioResult.Ok => "Ready",
        RadioResult.AdapterMissing => "The Bluetooth adapter is not plugged in",
        RadioResult.WrongDriver => "The adapter has the wrong driver. See Settings",
        RadioResult.InUse => "Another program is using the adapter",
        _ => "Not sent. Try again, or replug the adapter",
    };

    public static string Of(Status status, StateStore state)
    {
        string Mode(int i) => state.ModeNames[i];
        return status switch
        {
            Status.Ready or Status.TimerSet => state.TimerEndsAt is { } at && at > DateTimeOffset.UtcNow ? OffAt(at) : "Ready",
            Status.TimerCancelled => "Sent: cancel sleep timer",
            Status.Asking => "Waiting for your answer",
            Status.Busy => "Busy, wait a moment",
            Status.NotSent s => Of(s.Why),
            Status.Sent s => $"Sent: {Of(s.Action)}",
            Status.Moving s => $"Moving to {Mode(s.Mode)}, {s.Step} of {s.Of}",
            Status.Now s => $"Set to {Mode(s.Mode)}",
            Status.Already s => $"Already {Mode(s.Mode)}. Wrong? Press Fix",
            Status.Noted s => $"Noted: {Mode(s.Mode)}",
            _ => "",
        };
    }

    /// <summary>One complete phrase each for some typical controls.</summary>
    public static string VoiceExamples(VoiceSetup setup)
    {
        LampAction[] typical = [new LampAction.LampOff(), LampAction.Warm, new LampAction.Level(20), new LampAction.GoTo(1), new LampAction.Sleep(30)];
        var phrases = typical.Select(a => setup.Phrases.FirstOrDefault(p => p.Value is [var only] && only == a).Key).OfType<string>().ToArray();
        return phrases.Length == 0 ? "Nothing can be said yet." : $"For example: “{string.Join("”, “", phrases)}”.";
    }

    public static string Of(VoiceState voice, StateStore state) => voice switch
    {
        VoiceState.Listening => $"● Listening for “{state.VoiceStart.Trim()} …”",
        VoiceState.HayClaudeListens => $"● Hay Claude listens for “{state.VoiceStart.Trim()} …”",
        VoiceState.NoHayClaude => "Voice control: waiting for Hay Claude",
        VoiceState.Starting => "Voice control is starting",
        VoiceState.Failed => "Voice control could not start",
        VoiceState.NoMicrophone => state.Microphone is { } m ? $"Voice control: “{m.Name}” is not plugged in" : "Voice control: no microphone found",
        _ => "",
    };

    public static string OffAt(DateTimeOffset at) => $"Lamp goes off at {Clock(at)}";

    /// <summary>What was asked for, in the status line and the log.</summary>
    public static string Of(LampAction action) => action switch
    {
        LampAction.LampOn => "On",
        LampAction.LampOff or LampAction.ScheduledOff => "Off",
        LampAction.Night => "Night",
        LampAction.Brighter => "Light +",
        LampAction.Dimmer => "Light −",
        LampAction.Colder => "K +",
        LampAction.Warmer => "K −",
        LampAction.GlowOn => "Glow on",
        LampAction.GlowOff => "Glow off",
        LampAction.NextGlow => "next colour",
        LampAction.StillChanging => "next colour",
        LampAction.Pair => "pairing",
        LampAction.Sleep a => $"sleep timer, {Short(a.Minutes)}",
        LampAction.GoTo a => $"backlight {StateStore.DefaultModeNames[a.Mode]}",
        LampAction.Seen a => $"it is {StateStore.DefaultModeNames[a.Mode]}",
        LampAction.Fix => "Fix",
        LampAction.CancelFix => "Cancel",
        LampAction.CancelSleep => "cancel sleep timer",
        LampAction.Saved => "saved light",
        LampAction.Level a => $"{a.Percent}% light",
        _ when action == LampAction.Warm => "Warm",
        _ when action == LampAction.Neutral => "Neutral",
        _ when action == LampAction.Cold => "Cold",
        LampAction.SetWhite a => $"{a.White.Brightness}% light",
        _ => "backlight",
    };
}
