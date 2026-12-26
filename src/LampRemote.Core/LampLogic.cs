namespace LampRemote;

public static class LampLogic
{
    /// <summary>Orange, blue, pink, then five colour cycles. The order is fixed in the lamp.</summary>
    public const int Modes = 8;
    public const int SteadyModes = 3;

    /// <summary>0 to 124. The lamp appears to ignore a command numbered 125.</summary>
    public static int NextCounter(int previous) => Mod(previous + 1, 125);

    /// <summary>How many "backlight on" commands reach the target. Every "on" that follows an "off" advances one mode.</summary>
    public static int StepsTo(int position, int target, bool lit) =>
        lit ? Mod(target - position, Modes) : Mod(target - position - 1, Modes) + 1;

    /// <summary>Cold and warm levels, 0 to 255. Tone is 0 for warm, 0.5 for neutral, 1 for cold.</summary>
    public static (int Cold, int Warm) White(double brightness, double tone) =>
        (Level(brightness * Math.Min(1, 2 * tone)), Level(brightness * Math.Min(1, 2 * (1 - tone))));

    // Halves go up, as in the Android app. Math.Round would send some of them down.
    static int Level(double part) => (int)Math.Floor(255 * part + 0.5);

    /// <summary>Never negative, unlike %.</summary>
    internal static int Mod(int value, int by) => (value % by + by) % by;
}
