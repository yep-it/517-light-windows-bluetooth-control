using System.Text.Json;

/// <summary>Numbers and sends commands. The ID is what the lamp remembers from pairing, so it is kept in a file.</summary>
sealed class Lamp(Dongle dongle)
{
    record State(uint Id, int Counter);

    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "517LightControl");
    static readonly string FilePath = Path.Combine(Folder, "probe.json");

    State state = Load();

    public static readonly Cmd Pair = new(0x28), On = new(0x10), Off = new(0x11), Brighter = new(0x21, A0: 0x14), Dimmer = new(0x21, A0: 0x28);
    /// <summary>The lamp counts down by itself and then goes off. Whether 0 cancels it is not known yet.</summary>
    public static Cmd Timer(int minutes) => new(0x41, A0: minutes % 256, A1: minutes / 256);
    public static Cmd White(int cold, int warm) => new(0x21, A1: cold, A2: warm);

    public void Send(Cmd cmd)
    {
        state = state with { Counter = (state.Counter + 1) % 125 }; // the lamp appears to ignore 125
        Save();
        dongle.Broadcast(LampProtocol.Encode(cmd, state.Id, state.Counter, Random.Shared.Next(1, LampProtocol.SeedMax)), cmd == Pair ? 1500 : 750);
    }

    static State Load()
    {
        // The lamp may ignore a number it has just heard, so stay far away from the ones the app is using.
        string app = Path.Combine(Folder, "state.json");
        if (Read(app) is { } used) return used with { Counter = (used.Counter + 60) % 125 };
        return File.Exists(FilePath)
            ? Read(FilePath) ?? throw new InvalidDataException(FilePath + " is damaged")
            : new State((uint)Random.Shared.Next(0x01000000, int.MaxValue), 0);
    }

    static State? Read(string path) => File.Exists(path) ? JsonSerializer.Deserialize<State>(File.ReadAllText(path)) : null;

    void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(state));
        File.Move(FilePath + ".new", FilePath, overwrite: true);
    }
}
