namespace LampRemote;

/// <summary>White light in percent. Tone is 0 for warm and 100 for cold.</summary>
public readonly record struct White(int Brightness, int Tone);

/// <summary>Everything a button can ask for.</summary>
public abstract record LampAction
{
    public const int GlowOffMode = -1;
    public const int MaxSleep = 240;

    public sealed record LampOn : LampAction;
    public sealed record LampOff : LampAction;
    public sealed record ScheduledOff : LampAction;
    public sealed record Night : LampAction;
    public sealed record Brighter : LampAction;
    public sealed record Dimmer : LampAction;
    public sealed record Colder : LampAction;
    public sealed record Warmer : LampAction;
    public sealed record GlowOn : LampAction;
    public sealed record GlowOff : LampAction;
    /// <summary>One step to the next backlight mode. Works even if the app is wrong about the current one.</summary>
    public sealed record NextGlow : LampAction;
    public sealed record Fix : LampAction;
    /// <summary>The user says which mode is showing, asked or not.</summary>
    public sealed record Seen(int Mode) : LampAction;
    public sealed record StillChanging : LampAction;
    public sealed record CancelFix : LampAction;
    public sealed record Pair : LampAction;
    public sealed record GoTo(int Mode) : LampAction;
    /// <summary>Sets the lamp's own timer, so the PC may be switched off afterwards.</summary>
    public sealed record Sleep(int Minutes) : LampAction;
    public sealed record CancelSleep : LampAction;
    /// <summary>Brightness in percent, keeping the warmth sent last.</summary>
    public sealed record Level(int Percent) : LampAction;
    public sealed record SetWhite(White White) : LampAction;
    /// <param name="White">Null leaves the white light alone.</param>
    /// <param name="Glow">A mode number, <see cref="GlowOffMode"/>, or null to leave the backlight alone.</param>
    public sealed record Saved(White? White, int? Glow) : LampAction;

    public static LampAction Warm => new SetWhite(new(100, 0));
    public static LampAction Neutral => new SetWhite(new(100, 50));
    public static LampAction Cold => new SetWhite(new(100, 100));
}

/// <summary>What the app can truthfully say. The lamp itself reports nothing.</summary>
public abstract record Status
{
    public sealed record Ready : Status;
    public sealed record Asking : Status;
    public sealed record Busy : Status;
    public sealed record NotSent(RadioResult Why) : Status;
    public sealed record Sent(LampAction Action) : Status;
    public sealed record Moving(int Mode, int Step, int Of) : Status;
    public sealed record Now(int Mode) : Status;
    public sealed record Already(int Mode) : Status;
    public sealed record Noted(int Mode) : Status;
    public sealed record TimerSet(DateTimeOffset EndsAt) : Status;
    public sealed record TimerCancelled : Status;

    public bool IsError => this is NotSent;
}
