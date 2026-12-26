namespace LampRemote;

/// <summary>What the app believes about the backlight. Unknown: it may have been switched off without the app.</summary>
public enum Glow { On, Off, Unknown }

/// <summary>State that must survive the app being closed.</summary>
public interface ILampMemory
{
    /// <summary>What the lamp remembers from pairing.</summary>
    uint Id { get; }
    int Counter { get; set; }
    /// <summary>Current backlight mode, or -1 if never set.</summary>
    int Position { get; set; }
    Glow Glow { get; set; }
    /// <summary>When the timer in the lamp should end, and how long it was set for.</summary>
    DateTimeOffset? TimerEndsAt { get; set; }
    int TimerMinutes { get; set; }
    /// <summary>The white level sent last.</summary>
    White White { get; set; }
    /// <summary>The open "which colour is it?" question and the mode to go to after the answer, or -1.</summary>
    bool Asking { get; set; }
    int Wanted { get; set; }
}
