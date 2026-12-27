using System.Text.Json;
using System.Text.Json.Serialization;

namespace LampRemote;

/// <param name="Glow">A mode number, <see cref="LampAction.GlowOffMode"/>, or null to leave the backlight alone.</param>
public sealed record SavedLight(string Name, White? White, int? Glow)
{
    public LampAction ToAction() => new LampAction.Saved(White, Glow);
}

public sealed record DailyOff(bool Enabled, TimeOnly Time, DayOfWeek[] Days);

/// <param name="Name">For showing it while it is not plugged in, and for finding it in another USB socket.</param>
public sealed record Microphone(string Id, string Name);

public enum LoadResult { Fine, New, FromBackup, Lost }

/// <summary>Everything the app remembers, in one file with one backup. Losing the ID would mean pairing again.</summary>
public sealed class StateStore : ILampMemory
{
    sealed class Data
    {
        public uint Id { get; set; }
        public int Counter { get; set; }
        public int Position { get; set; } = -1;
        public Glow Glow { get; set; } = Glow.Unknown;
        public DateTimeOffset? TimerEndsAt { get; set; }
        public int TimerMinutes { get; set; }
        public White White { get; set; } = new(100, 50);
        public bool Asking { get; set; }
        public int Wanted { get; set; } = -1;
        public DateTimeOffset? DailyDueAt { get; set; }
        public DailyOff DailyOff { get; set; } = new(false, new(23, 30), Enum.GetValues<DayOfWeek>());
        public string[] ModeNames { get; set; } = [];
        public SavedLight[] Saved { get; set; } = [];
        public bool StartWithWindows { get; set; } = true;
        public bool VoiceControl { get; set; }
        public bool VoiceFromHayClaude { get; set; }
        public Microphone? Microphone { get; set; }
        public string VoiceStart { get; set; } = VoiceCommands.DefaultStart;
        public Dictionary<string, string> VoiceSentences { get; set; } = [];

        [JsonIgnore]
        public bool IsSane => Id != 0 && Position is >= -1 and < LampLogic.Modes && Wanted is >= -1 and < LampLogic.Modes
            && White is { Brightness: >= 1 and <= 100, Tone: >= 0 and <= 100 } && DailyOff?.Days != null && ModeNames != null && VoiceStart != null && VoiceSentences?.Values.All(s => s != null) == true
            && Saved != null && Saved.All(s => s?.Name != null && s.Glow is null or >= LampAction.GlowOffMode and < LampLogic.Modes);
    }

    sealed record ProbeState(uint Id, int Counter);

    public static readonly IReadOnlyList<string> DefaultModeNames = ["Orange", "Blue", "Pink", "1 s", "Quick", "Very quick", "Fastest", "Slow"];
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    readonly string path, backup, unfinished;
    readonly Data data;

    public StateStore(string folder)
    {
        path = Path.Combine(folder, "state.json");
        backup = path + ".bak";
        unfinished = path + ".new";
        bool existed = File.Exists(path) || File.Exists(backup);
        if (Read<Data>(path) is { IsSane: true } main) (data, Loaded) = (main, LoadResult.Fine);
        else if (Read<Data>(backup) is { IsSane: true } old) (data, Loaded) = (old, LoadResult.FromBackup);
        else
        {
            // The lamp may already be paired with the test program, tools/RadioProbe.
            var probe = Read<ProbeState>(Path.Combine(folder, "probe.json"));
            data = probe is { Id: not 0 } ? new() { Id = probe.Id, Counter = probe.Counter } : new() { Id = (uint)Random.Shared.Next(0x01000000, int.MaxValue) };
            Loaded = existed ? LoadResult.Lost : LoadResult.New;
        }
        Save();
    }

    public LoadResult Loaded { get; }
    /// <summary>Set while the file cannot be written, for example because the disk is full.</summary>
    public string? SaveError { get; private set; }

    public uint Id => data.Id;
    public int Counter { get => data.Counter; set { data.Counter = value; Save(); } }
    public int Position { get => data.Position; set { data.Position = value; Save(); } }
    public Glow Glow { get => data.Glow; set { data.Glow = value; Save(); } }
    public DateTimeOffset? TimerEndsAt { get => data.TimerEndsAt; set { data.TimerEndsAt = value; Save(); } }
    public int TimerMinutes { get => data.TimerMinutes; set { data.TimerMinutes = value; Save(); } }
    public White White { get => data.White; set { data.White = value; Save(); } }
    public bool Asking { get => data.Asking; set { if (data.Asking != value) { data.Asking = value; Save(); } } }
    public int Wanted { get => data.Wanted; set { if (data.Wanted != value) { data.Wanted = value; Save(); } } }
    /// <summary>When the daily off time is due next. Kept, so that one missed while the PC was off can be reported.</summary>
    public DateTimeOffset? DailyDueAt { get => data.DailyDueAt; set { if (data.DailyDueAt != value) { data.DailyDueAt = value; Save(); } } }
    public DailyOff DailyOff { get => data.DailyOff; set { data.DailyOff = value; Save(); } }
    public IReadOnlyList<SavedLight> Saved { get => data.Saved; set { data.Saved = [.. value]; Save(); } }
    public bool StartWithWindows { get => data.StartWithWindows; set { data.StartWithWindows = value; Save(); } }

    /// <summary>Off until the user switches it on, because it keeps the microphone open.</summary>
    public bool VoiceControl { get => data.VoiceControl; set { data.VoiceControl = value; Save(); } }

    /// <summary>The program Hay Claude listens instead of this one, so that only one of them needs the microphone and the memory.</summary>
    public bool VoiceFromHayClaude { get => data.VoiceFromHayClaude; set { data.VoiceFromHayClaude = value; Save(); } }

    /// <summary>The one for voice control, or null for the default of Windows.</summary>
    public Microphone? Microphone { get => data.Microphone; set { data.Microphone = value; Save(); } }

    /// <summary>What every voice command begins with, as the user wrote it.</summary>
    public string VoiceStart { get => data.VoiceStart; set { data.VoiceStart = value; Save(); } }

    /// <summary>The user's own sentences by the ID of the control. The others are not in here.</summary>
    public IReadOnlyDictionary<string, string> VoiceSentences { get => data.VoiceSentences; set { data.VoiceSentences = new(value); Save(); } }

    public VoiceSetup VoiceSetup() => VoiceCommands.Build(VoiceStart, VoiceSentences, VoiceCommands.List(ModeNames, Saved));

    /// <summary>An empty name goes back to the default.</summary>
    public IReadOnlyList<string> ModeNames
    {
        get => [.. DefaultModeNames.Select((name, i) => data.ModeNames.ElementAtOrDefault(i) is { } own && own.Trim() != "" ? own.Trim() : name)];
        set { data.ModeNames = [.. value]; Save(); }
    }

    static T? Read<T>(string file) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>Writes a new file and then swaps it in, so that a crash never leaves half a file.</summary>
    void Save()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var file = File.Create(unfinished))
                {
                    JsonSerializer.Serialize(file, data, Json);
                    file.Flush(flushToDisk: true);
                }
                // Never lets a damaged file replace a good backup.
                if (File.Exists(path) && Read<Data>(path) is { IsSane: true }) File.Replace(unfinished, path, backup);
                else File.Move(unfinished, path, overwrite: true);
                SaveError = null;
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Virus scanners hold new files for a moment. Everything stays in memory and is written with the next change.
                if (attempt == 3) { SaveError = e.Message; return; }
                Thread.Sleep(20);
            }
        }
    }
}
