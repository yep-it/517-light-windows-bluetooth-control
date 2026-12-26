namespace LampRemote;

/// <summary>Everything that can be said, in English. Every phrase starts with "lamp", so that normal talk does nothing.</summary>
public static class VoiceCommands
{
    public const string Wake = "lamp";
    /// <summary>How many steps "much brighter" takes. One step is hard to see.</summary>
    const int Much = 3;

    // Few and clearly different numbers are understood better than all of them. "Fifty" was mistaken for "fifteen".
    static readonly int[] Minutes = [1, 2, 5, 10, 15, 20, 25, 30, 40, 45, 60, 90];
    static readonly string[] Digits = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>
    /// Words the recogniser should know besides the commands, so that normal talk and noise match these instead of a command.
    /// Without them it took noise for "lamp half". Some sound like "lamp" on purpose.
    /// </summary>
    public static readonly IReadOnlyList<string> Everyday = ("a the and is it that this what when where who how why yes no okay well so but not now then here there "
        + "you he she we they has have had do did go come get give take make see look know think want need can could would should will hi hello please thanks "
        + "sorry good bad big small new old one two three house car dog cat book table chair phone computer music love like time day week year half huh hmm uh um "
        + "ah oh laugh lap lamb camp clamp land limp lump laptop help").Split(' ');

    /// <summary>Whether a phrase can take this long. "Lamp off" followed by noise was sometimes heard as one long phrase.</summary>
    public static bool CanTake(string phrase, TimeSpan time) => time.TotalSeconds <= 0.8 + 0.35 * phrase.Split(' ').Length;

    /// <summary>What each phrase does. The names of the backlight modes and saved lights can be said too, unless they mean something else already.</summary>
    public static IReadOnlyDictionary<string, LampAction[]> All(IReadOnlyList<string> modeNames, IEnumerable<SavedLight> saved)
    {
        var all = new Dictionary<string, LampAction[]>();
        Add(new LampAction.LampOn(), "on", "turn on");
        Add(new LampAction.LampOff(), "off", "turn off");
        Add(new LampAction.Night(), "night", "night light");
        Add(LampAction.Warm, "warm", "warm light");
        Add(LampAction.Neutral, "neutral", "neutral light");
        Add(LampAction.Cold, "cold", "cold light");
        AddStep(new LampAction.Brighter(), "brighter");
        AddStep(new LampAction.Dimmer(), "dimmer", "darker");
        AddStep(new LampAction.Warmer(), "warmer");
        AddStep(new LampAction.Colder(), "cooler", "colder");
        for (int percent = 5; percent <= 100; percent += 5) Add(new LampAction.Level(percent), $"{Words(percent)} percent");
        Add(new LampAction.Level(50), "half");
        Add(new LampAction.Level(100), "full", "maximum");
        Add(new LampAction.GlowOn(), "backlight on");
        Add(new LampAction.GlowOff(), "backlight off");
        foreach (int minutes in Minutes) AddTimer(minutes, minutes == 1 ? "one minute" : $"{Words(minutes)} minutes");
        AddTimer(30, "half an hour");
        for (int hours = 1; hours <= LampAction.MaxSleep / 60; hours++) AddTimer(hours * 60, hours == 1 ? "one hour" : $"{Words(hours)} hours");
        Add(new LampAction.CancelSleep(), "cancel timer", "cancel the timer");
        for (int mode = 0; mode < modeNames.Count; mode++) AddName(modeNames[mode], new LampAction.GoTo(mode));
        foreach (var light in saved) AddName(light.Name, light.ToAction());
        return all;

        void Add(LampAction action, params string[] phrases) { foreach (string p in phrases) all.TryAdd($"{Wake} {p}", [action]); }
        void AddStep(LampAction action, params string[] phrases)
        {
            Add(action, phrases);
            foreach (string p in phrases) all.TryAdd($"{Wake} much {p}", [.. Enumerable.Repeat(action, Much)]);
        }
        void AddTimer(int minutes, string time) => Add(new LampAction.Sleep(minutes), $"off in {time}", $"timer {time}");
        void AddName(string name, LampAction action) { if (Spoken(name) is { } words) Add(action, words); }
    }

    /// <summary>A name as it is said, or null if it cannot be said in English.</summary>
    internal static string? Spoken(string name)
    {
        if (name == "1 s") return "one second"; // the default name of a colour cycle
        var words = new List<string>();
        foreach (string part in name.ToLowerInvariant().Split([' ', '-', '_', '.', ',', '!'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part, out int number) && number is >= 0 and <= 199) words.Add(Words(number));
            else if (part.All(c => c is >= 'a' and <= 'z' or '\'')) words.Add(part);
            else return null;
        }
        return words.Count == 0 ? null : string.Join(' ', words);
    }

    internal static string Words(int number) => number switch
    {
        < 20 => Digits[number],
        < 100 => number % 10 == 0 ? Tens[number / 10] : $"{Tens[number / 10]} {Digits[number % 10]}",
        100 => "one hundred",
        _ => $"one hundred {Words(number - 100)}",
    };
}
