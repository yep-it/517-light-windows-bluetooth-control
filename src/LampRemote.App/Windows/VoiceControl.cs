using System.Text.Json;
using NAudio;
using NAudio.Wave;
using Vosk;

namespace LampRemote.Windows;

public enum VoiceState { Off, Starting, Listening, NoMicrophone, Failed }

/// <summary>
/// Listens for the commands with the Vosk speech engine. It works on this PC only, without the internet, and nothing is recorded
/// or stored. The recogniser built into Windows was tried first, but understood none of the owner's commands.
/// </summary>
/// <param name="post">Runs something later on the thread that uses this class.</param>
public sealed class VoiceControl(Action<Action> post, VoiceFiles files) : IDisposable
{
    /// <summary>In tests with noise and generated voices, all right commands were at 0.7 or more. The owner's lowest was 0.83.</summary>
    const double Sure = 0.7;
    const int SampleRate = 16000;

    /// <summary>One time of listening, from switching on to switching off.</summary>
    sealed class Session
    {
        public readonly Lock Gate = new();
        public WaveInEvent? Input;
        public VoskRecognizer? Recognizer;
        public bool Closed;
        public volatile int Level;
    }

    Session? session;
    IReadOnlyDictionary<string, LampAction[]> commands = new Dictionary<string, LampAction[]>();
    bool wanted;

    public VoiceState State { get; private set; }
    /// <summary>What was understood last, for the settings page.</summary>
    public string Heard { get; private set; } = "";
    /// <summary>Words in names that the engine does not know.</summary>
    public IReadOnlyList<string> CannotSay { get; private set; } = [];
    /// <summary>How loud the microphone is right now, 0 to 100.</summary>
    public int Level => session?.Level ?? 0;

    public event Action? Changed;
    public event Action<LampAction[]>? Said;

    public void Set(bool on, IReadOnlyDictionary<string, LampAction[]> all)
    {
        wanted = on;
        commands = all;
        Heard = "";
        Restart();
    }

    /// <summary>To be called now and then: takes over changed names, and tries again after a microphone was plugged in.</summary>
    public void Check(IReadOnlyDictionary<string, LampAction[]> all)
    {
        if (!wanted || State == VoiceState.Starting) return;
        bool changed = !all.Keys.ToHashSet().SetEquals(commands.Keys);
        commands = all;
        if (changed || State == VoiceState.NoMicrophone) Restart();
    }

    /// <summary>Also after the PC slept, which may leave the microphone silent.</summary>
    public void Restart()
    {
        Stop();
        CannotSay = [];
        if (wanted)
        {
            var mine = session = new Session();
            string[] phrases = [.. commands.Keys];
            // Loading the model takes a moment.
            Task.Run(() =>
            {
                var (state, unknown) = Start(mine, phrases);
                post(() => { if (session == mine) { CannotSay = unknown; Show(state); } });
            });
        }
        Show(wanted ? VoiceState.Starting : VoiceState.Off);
    }

    (VoiceState, string[] Unknown) Start(Session s, string[] phrases)
    {
        try
        {
            using var model = Load();
            var unknown = phrases.SelectMany(p => p.Split(' ')).Distinct().Where(w => model.FindWord(w) < 0).ToHashSet();
            string grammar = JsonSerializer.Serialize(phrases.Where(p => !p.Split(' ').Any(unknown.Contains)).Append(VoiceCommands.Unknown));
            lock (s.Gate)
            {
                if (s.Closed) return (VoiceState.Off, []);
                s.Recognizer = new VoskRecognizer(model, SampleRate, grammar);
                s.Recognizer.SetWords(true);
                s.Input = new WaveInEvent { WaveFormat = new WaveFormat(SampleRate, 16, 1), BufferMilliseconds = 50 };
                s.Input.DataAvailable += (_, a) => Listen(s, a.Buffer, a.BytesRecorded);
                s.Input.RecordingStopped += (_, _) => post(() => { if (session == s) { Stop(); Show(VoiceState.NoMicrophone); } });
                s.Input.StartRecording();
            }
            return (VoiceState.Listening, [.. unknown]);
        }
        catch (MmException) // no microphone
        {
            return (VoiceState.NoMicrophone, []);
        }
        catch (Exception) // for example no space to unpack the files
        {
            return (VoiceState.Failed, []);
        }
    }

    Model Load()
    {
        string folder = files.Prepare();
        Vosk.Vosk.SetLogLevel(-1);
        return new(folder);
    }

    /// <summary>On the microphone's own thread.</summary>
    void Listen(Session s, byte[] sound, int length)
    {
        int peak = 0;
        for (int i = 0; i + 1 < length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(sound, i)));
        s.Level = (int)(100 * Math.Sqrt(peak / 32768.0)); // so that normal speech is easy to see
        string answer;
        lock (s.Gate)
        {
            if (s.Closed || !s.Recognizer!.AcceptWaveform(sound, length)) return;
            answer = s.Recognizer.Result();
        }
        if (VoiceCommands.Understood(answer) is { } said) post(() => { if (session == s) Obey(said.Text, said.Sure); });
    }

    void Obey(string text, double sure)
    {
        // Only a command and nothing else. Normal talk contains the unknown word.
        if (!commands.TryGetValue(text, out var actions)) return;
        bool enough = sure >= Sure;
        Heard = enough ? $"Heard “{text}”" : $"Not sure: “{text}”? Ignored";
        Changed?.Invoke();
        if (enough) Said?.Invoke(actions);
    }

    void Show(VoiceState state)
    {
        State = state;
        Changed?.Invoke();
    }

    void Stop()
    {
        if (session is not { } s) return;
        session = null;
        lock (s.Gate) s.Closed = true;
        // The microphone's thread may be waiting for the lock, so not inside it.
        s.Input?.Dispose();
        lock (s.Gate) s.Recognizer?.Dispose();
    }

    public void Dispose() => Stop();
}
