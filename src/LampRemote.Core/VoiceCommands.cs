using System.Globalization;
using System.Text.Json;

namespace LampRemote;

/// <summary>What <see cref="VoiceCommands.Number"/> stands for in the sentences of a control.</summary>
public enum VoiceNumber { None, Percent, Time }

/// <summary>One control that can be spoken to.</summary>
/// <param name="Id">For storing the user's own sentences.</param>
/// <param name="Default">Its sentences, separated by commas. Empty if its name cannot be said in English.</param>
/// <param name="Act">What to do. Gets the percentage or the minutes, if it has a number.</param>
public sealed record VoiceCommand(string Id, string Group, string Label, string Default, VoiceNumber Number, Func<int, LampAction[]> Act);

/// <param name="Phrases">Every complete phrase and what it does.</param>
/// <param name="Problems">What is wrong with the sentences of a control, by its ID.</param>
/// <param name="Starts">The start phrases, as they are said.</param>
public sealed record VoiceSetup(IReadOnlyDictionary<string, LampAction[]> Phrases, IReadOnlyDictionary<string, string> Problems, IReadOnlyList<string> Starts);

/// <summary>What can be said, in English: the start phrase and then a sentence of a control. The user can change both.</summary>
public static class VoiceCommands
{
    public const string DefaultStart = "lamp";
    public const string StartId = "Start";
    public const string Number = "#";
    /// <summary>Stands for everything that is not a command, so that normal talk and noise match this.</summary>
    public const string Unknown = "[unk]";
    /// <summary>How many steps "much brighter" takes. One step is hard to see.</summary>
    const int Much = 3;

    static readonly string[] Digits = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    // Few and clearly different numbers are understood better than all of them.
    static readonly (string Said, int Value)[] Percents = [.. Enumerable.Range(1, 20).Select(i => (Words(5 * i), 5 * i))];
    static readonly (string Said, int Value)[] Times =
    [
        ("one minute", 1),
        .. new[] { 2, 5, 10, 15, 20, 25, 30, 40, 45, 60, 90 }.Select(m => ($"{Words(m)} minutes", m)),
        ("half an hour", 30), ("one hour", 60),
        .. Enumerable.Range(2, LampAction.MaxSleep / 60 - 1).Select(h => ($"{Words(h)} hours", 60 * h)),
    ];

    /// <summary>All controls, in the order of the panel.</summary>
    public static IReadOnlyList<VoiceCommand> List(IReadOnlyList<string> modeNames, IEnumerable<SavedLight> saved)
    {
        var all = new List<VoiceCommand>();
        Add("On", "Main", "On", "on, turn on", new LampAction.LampOn());
        Add("Off", "Main", "Off", "off, turn off", new LampAction.LampOff());
        Add("Night", "Main", "Night", "night, night light", new LampAction.Night());
        Add("Warm", "White light", "Warm", "warm, make it warm", LampAction.Warm);
        Add("Neutral", "White light", "Neutral", "neutral, make it neutral", LampAction.Neutral);
        Add("Cold", "White light", "Cold", "cold, make it cold", LampAction.Cold);
        all.Add(new("Percent", "White light", "Brightness", "# percent, make it # percent", VoiceNumber.Percent, p => [new LampAction.Level(p)]));
        Add("Half", "White light", "50%", "half", new LampAction.Level(50));
        Add("Full", "White light", "100%", "full, maximum", new LampAction.Level(100));
        AddStep("Dimmer", "Light −", "dimmer", new LampAction.Dimmer());
        AddStep("Brighter", "Light +", "brighter", new LampAction.Brighter());
        AddStep("Warmer", "K −", "warmer", new LampAction.Warmer());
        AddStep("Colder", "K +", "cooler", new LampAction.Colder());
        for (int mode = 0; mode < modeNames.Count; mode++) AddName($"Mode{mode}", "Backlight", modeNames[mode], new LampAction.GoTo(mode));
        Add("NextGlow", "Backlight", "Next", "next color, backlight next, next", new LampAction.NextGlow());
        for (int mode = 0; mode < Math.Min(LampLogic.SteadyModes, modeNames.Count); mode++)
            Add($"Seen{mode}", "Backlight", $"It is {modeNames[mode]} now", Spoken(modeNames[mode]) is { } said ? $"this is {said}, it is {said}" : "", new LampAction.Seen(mode));
        Add("Fix", "Backlight", "Fix", "fix, fix the color", new LampAction.Fix());
        Add("GlowOn", "Backlight", "Glow on", "backlight on", new LampAction.GlowOn());
        Add("GlowOff", "Backlight", "Glow off", "backlight off", new LampAction.GlowOff());
        foreach (var light in saved) AddName(SavedId(light.Name), "Saved lights", light.Name, light.ToAction());
        all.Add(new("Sleep", "Sleep timer", "Off in", "off in #, timer #", VoiceNumber.Time, m => [new LampAction.Sleep(m)]));
        Add("CancelSleep", "Sleep timer", "Cancel", "cancel timer, cancel the timer", new LampAction.CancelSleep());
        return [.. all.DistinctBy(c => c.Id)]; // two saved lights may have the same name

        void Add(string id, string group, string label, string sentences, params LampAction[] actions) =>
            all.Add(new(id, group, label, sentences, VoiceNumber.None, _ => actions));
        void AddStep(string id, string label, string word, LampAction action)
        {
            Add(id, "White light", label, $"{word}, make it {word}", action);
            Add("Much" + id, "White light", $"{label} three times", $"much {word}, make it much {word}", [.. Enumerable.Repeat(action, Much)]);
        }
        void AddName(string id, string group, string name, LampAction action) => Add(id, group, name, Spoken(name) ?? "", action);
    }

    public static string SavedId(string name) => "Saved:" + name;

    /// <summary>Puts the start phrase before every sentence and looks for mistakes.</summary>
    /// <param name="own">The user's sentences by the ID of the control. The others keep their defaults.</param>
    public static VoiceSetup Build(string start, IReadOnlyDictionary<string, string> own, IReadOnlyList<VoiceCommand> commands)
    {
        var phrases = new Dictionary<string, LampAction[]>();
        var problems = new Dictionary<string, string>();
        var usedBy = new Dictionary<string, VoiceCommand>();
        var starts = Split(start).Select(Spoken).OfType<string>().ToArray();
        if (starts.Length < Split(start).Length) problems[StartId] = NotEnglish;
        // Without one, "off" in a conversation would switch the lamp.
        if (starts.Length == 0) starts = [DefaultStart];

        // If two controls want the same sentence, the one the user wrote it for gets it.
        foreach (var command in commands.OrderBy(c => own.ContainsKey(c.Id) ? 0 : 1))
        {
            foreach (string sentence in Split(own.GetValueOrDefault(command.Id, command.Default)))
            {
                bool hasNumber = sentence.Contains(Number);
                if (hasNumber != (command.Number != VoiceNumber.None))
                {
                    problems[command.Id] = hasNumber ? $"{Number} works only for brightness and the timer" : $"Write {Number} where the number is said";
                    continue;
                }
                (string Said, int Value)[] values = command.Number switch { VoiceNumber.Percent => Percents, VoiceNumber.Time => Times, _ => [("", 0)] };
                foreach (var (said, value) in values)
                {
                    if (Spoken(sentence.Replace(Number, $" {said} ")) is not { } words) { problems[command.Id] = NotEnglish; break; }
                    if (usedBy.TryGetValue(words, out var other))
                    {
                        if (other != command) problems.TryAdd(command.Id, $"“{words}” is already used for {other.Label}");
                        continue;
                    }
                    usedBy[words] = command;
                    foreach (string s in starts) phrases.TryAdd($"{s} {words}", command.Act(value));
                }
            }
        }
        return new(phrases, problems, starts);
    }

    const string NotEnglish = "Only English letters and numbers up to 199";

    static string[] Split(string sentences) => sentences.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The text in the recogniser's answer, and how sure it is of the least clear word, 0 to 1. Null if nothing was said.</summary>
    public static (string Text, double Sure)? Understood(string json)
    {
        var answer = JsonDocument.Parse(json).RootElement;
        if (!answer.TryGetProperty("text", out var text) || text.GetString() is not { Length: > 0 } said) return null;
        double sure = answer.TryGetProperty("result", out var words) ? words.EnumerateArray().Min(w => w.GetProperty("conf").GetDouble()) : 0;
        return (said, sure);
    }

    /// <summary>For the log: every word with how sure the recogniser is and how long it took.</summary>
    public static string Details(string json) => !JsonDocument.Parse(json).RootElement.TryGetProperty("result", out var words) ? "" : string.Join(" ", words.EnumerateArray().Select(w =>
        string.Create(CultureInfo.InvariantCulture, $"{w.GetProperty("word").GetString()} {w.GetProperty("conf").GetDouble():0.00}/{w.GetProperty("end").GetDouble() - w.GetProperty("start").GetDouble():0.00}s")));

    /// <summary>A text as it is said, or null if it cannot be said in English.</summary>
    internal static string? Spoken(string text)
    {
        if (text == "1 s") return "one second"; // the default name of a colour cycle
        var words = new List<string>();
        foreach (string part in text.ToLowerInvariant().Replace('’', '\'').Split([' ', '-', '_', '.', ',', '!', '?', '"'], StringSplitOptions.RemoveEmptyEntries))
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
