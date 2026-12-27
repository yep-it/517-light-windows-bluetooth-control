using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Vosk;

namespace LampRemote.Windows;

public enum VoiceState { Off, Starting, Listening, NoMicrophone, Failed, HayClaudeListens, NoHayClaude }

/// <summary>
/// Listens for the commands with the Vosk speech engine. It works on this PC only, without the internet, and nothing is recorded
/// or stored. The recogniser built into Windows was tried first, but understood none of the owner's commands.
/// </summary>
/// <param name="post">Runs something later on the thread that uses this class.</param>
/// <param name="chosen">The microphone to use, or null for the default of Windows.</param>
/// <param name="link">For letting Hay Claude listen instead.</param>
public sealed class VoiceControl(Action<Action> post, VoiceFiles files, Func<Microphone?> chosen, VoiceLink link, EventLog log) : IDisposable
{
    /// <summary>In tests with noise and generated voices, all right commands were at 0.7 or more. The owner's lowest was 0.83.</summary>
    const double Sure = 0.7;
    const int SampleRate = 16000;
    const int MaxRecent = 15 * SampleRate * 2; // 15 seconds

    /// <summary>One time of listening, from switching on to switching off.</summary>
    sealed class Session
    {
        public readonly Lock Gate = new();
        public string? MicrophoneId;
        public WasapiCapture? Input;
        public Model? Model;
        public VoskRecognizer? Recognizer;
        /// <summary>The sound since the last answer, only in memory, to look again at what was taken for a command.</summary>
        public readonly MemoryStream Recent = new();
        public int RecentPeak;
        public bool Closed;
        public volatile int Level;
    }

    Session? session;
    Task closing = Task.CompletedTask;
    IReadOnlyDictionary<string, LampAction[]> commands = new Dictionary<string, LampAction[]>();
    IReadOnlyList<string> starts = [];
    bool wanted, elsewhere, linked, checking;

    public VoiceState State { get; private set; }
    /// <summary>What was understood last, for the settings page.</summary>
    public string Heard { get; private set; } = "";
    /// <summary>Words in names that the engine does not know.</summary>
    public IReadOnlyList<string> CannotSay { get; private set; } = [];
    /// <summary>How loud the microphone is right now, 0 to 100.</summary>
    public int Level => session?.Level ?? 0;

    public event Action? Changed;
    public event Action<LampAction[]>? Said;

    /// <param name="byHayClaude">Hay Claude listens. This app then neither opens the microphone nor loads the speech engine.</param>
    public void Set(bool on, bool byHayClaude, VoiceSetup setup)
    {
        if (!linked)
        {
            linked = true;
            link.Changed += ShowLink;
            link.Heard += ObeyLink;
        }
        elsewhere = on && byHayClaude;
        wanted = on && !byHayClaude;
        (commands, starts) = (setup.Phrases, setup.Starts);
        Heard = "";
        link.Stop();
        Restart();
        if (!elsewhere) return;
        link.Start(starts, [.. commands.Keys]);
        ShowLink();
    }

    void ShowLink()
    {
        if (!elsewhere) return;
        CannotSay = link.CannotSay;
        Show(link.Connected ? VoiceState.HayClaudeListens : VoiceState.NoHayClaude);
    }

    void ObeyLink(string text, double sure)
    {
        if (!elsewhere || !commands.TryGetValue(text, out var actions)) return;
        bool enough = sure >= Sure;
        Heard = enough ? $"Heard “{text}”" : $"Not sure: “{text}”? Ignored";
        log.Write(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Hay Claude {(enough ? "heard" : "was not sure of")} “{text}”, {sure:0.00}"));
        Changed?.Invoke();
        if (enough) Said?.Invoke(actions);
    }

    /// <summary>To be called now and then: takes over changed names, another default microphone, and one that was plugged in.</summary>
    public void Check(VoiceSetup setup)
    {
        var all = setup.Phrases;
        if (elsewhere)
        {
            (commands, starts) = (all, setup.Starts);
            link.Tell(starts, [.. all.Keys]);
            return;
        }
        if (!wanted || checking || State == VoiceState.Starting) return;
        bool changed = !all.Keys.ToHashSet().SetEquals(commands.Keys);
        commands = all;
        if (changed && State == VoiceState.Listening) { Restart(); return; }
        checking = true;
        var (microphone, checkedSession) = (chosen(), session);
        Task.Run(() =>
        {
            string? now = Microphones.Find(microphone)?.Id;
            post(() =>
            {
                checking = false;
                // Not if something was switched in the meantime.
                if (!wanted || session != checkedSession || chosen() != microphone || now == null) return;
                if (State == VoiceState.NoMicrophone || now != session?.MicrophoneId) Restart();
            });
        });
    }

    /// <summary>Also after the PC slept, which may leave the microphone silent.</summary>
    public void Restart()
    {
        if (elsewhere && link.Connected) return;
        Stop();
        CannotSay = [];
        if (wanted)
        {
            var mine = session = new Session();
            string[] phrases = [.. commands.Keys];
            var microphone = chosen();
            // Loading the model takes a moment.
            Task.Run(() =>
            {
                var (state, unknown) = Start(mine, phrases, microphone);
                post(() => { if (session == mine) { CannotSay = unknown; Show(state); } });
            });
        }
        Show(wanted ? VoiceState.Starting : VoiceState.Off);
    }

    (VoiceState, string[] Unknown) Start(Session s, string[] phrases, Microphone? microphone)
    {
        try
        {
            if (Microphones.Find(microphone) is not { } found) return (VoiceState.NoMicrophone, []);
            var model = Load();
            var unknown = phrases.SelectMany(p => p.Split(' ')).Distinct().Where(w => model.FindWord(w) < 0).ToHashSet();
            string grammar = JsonSerializer.Serialize(phrases.Where(p => !p.Split(' ').Any(unknown.Contains)).Append(VoiceCommands.Unknown));
            lock (s.Gate)
            {
                if (s.Closed) { model.Dispose(); return (VoiceState.Off, []); }
                s.Model = model;
                s.Recognizer = new VoskRecognizer(model, SampleRate, grammar);
                s.Recognizer.SetWords(true);
                using var devices = new MMDeviceEnumerator();
                s.MicrophoneId = found.Id;
                s.Input = new WasapiCapture(devices.GetDevice(found.Id), useEventSync: false, audioBufferMillisecondsLength: 100) { WaveFormat = new WaveFormat(SampleRate, 16, 1) };
                s.Input.DataAvailable += (_, a) => Listen(s, a.Buffer, a.BytesRecorded);
                s.Input.RecordingStopped += (_, _) => post(() => { if (session == s) { Stop(); Show(VoiceState.NoMicrophone); } });
                s.Input.StartRecording();
            }
            log.Write($"listening with {found.Name}");
            return (VoiceState.Listening, [.. unknown]);
        }
        catch (COMException) // unplugged just now, or not allowed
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
        byte[] recent;
        lock (s.Gate)
        {
            if (s.Closed) return;
            if (s.Recent.Length > MaxRecent) s.Recent.SetLength(0);
            s.Recent.Write(sound, 0, length);
            s.RecentPeak = Math.Max(s.RecentPeak, s.Level);
            if (!s.Recognizer!.AcceptWaveform(sound, length)) return;
            answer = s.Recognizer.Result();
            recent = s.Recent.ToArray();
            peak = s.RecentPeak;
            s.Recent.SetLength(0);
            s.RecentPeak = 0;
        }
        if (VoiceCommands.Understood(answer) is { } said) post(() => { if (session == s) Obey(s, said.Text, said.Sure, answer, recent, peak); });
    }

    /// <summary>
    /// Writes down why something was taken for a command. The same sound is understood once more without the list of commands,
    /// which shows what was really said. Ordinary talk that was not taken for a command is never written down.
    /// </summary>
    void Explain(Session s, string text, bool obeyed, string answer, byte[] sound, int peak)
    {
        Task.Run(() =>
        {
            VoskRecognizer recognizer;
            lock (s.Gate)
            {
                if (s.Closed) return;
                recognizer = new(s.Model, SampleRate);
            }
            // Not inside the lock, because the microphone would wait for it and lose sound.
            string free;
            using (recognizer)
            {
                recognizer.AcceptWaveform(sound, sound.Length);
                free = VoiceCommands.Understood(recognizer.FinalResult())?.Text ?? "";
            }
            log.Write($"{(obeyed ? "heard" : "ignored")} “{text}”, loudness {peak}, {VoiceCommands.Details(answer)}, sounded like “{free}”");
        });
    }

    void Obey(Session s, string text, double sure, string answer, byte[] sound, int peak)
    {
        // Only a command and nothing else. Normal talk contains the unknown word.
        if (!commands.TryGetValue(text, out var actions)) return;
        bool enough = sure >= Sure;
        Heard = enough ? $"Heard “{text}”" : $"Not sure: “{text}”? Ignored";
        Explain(s, text, enough, answer, sound, peak);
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
        // Not inside the lock, because the microphone's thread may be waiting for it. And not on this thread, because Windows
        // allows the microphone to be closed only on the kind of thread that opened it.
        closing = Task.WhenAll(closing, Task.Run(() =>
        {
            s.Input?.Dispose();
            lock (s.Gate)
            {
                s.Recognizer?.Dispose();
                s.Model?.Dispose();
            }
        }));
    }

    public void Dispose()
    {
        link.Dispose();
        Stop();
        closing.Wait(2000);
    }
}
