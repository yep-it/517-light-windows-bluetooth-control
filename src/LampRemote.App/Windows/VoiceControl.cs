using System.Speech.Recognition;

namespace LampRemote.Windows;

public enum VoiceState { Off, Listening, NoEnglish, NoMicrophone }

/// <summary>
/// Listens for the commands with the speech recognition built into Windows. It works on this PC only, without the internet,
/// and nothing is recorded or stored.
/// </summary>
public sealed class VoiceControl : IDisposable
{
    /// <summary>
    /// With the everyday words next to the commands, nearly everything wrong is gone already, and in tests with generated voices
    /// 0.6 and 0.85 gave the same results. Real voices are less clear, so this is not strict.
    /// </summary>
    const float Sure = 0.7f;

    const string CommandsName = "commands";

    SpeechRecognitionEngine? engine;
    IReadOnlyDictionary<string, LampAction[]> commands = new Dictionary<string, LampAction[]>();
    bool wanted;

    public VoiceState State { get; private set; }
    /// <summary>What was understood last, for the settings page.</summary>
    public string Heard { get; private set; } = "";
    /// <summary>How loud the microphone is right now, 0 to 100.</summary>
    public int Level => engine?.AudioLevel ?? 0;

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
        if (!wanted) return;
        bool changed = !all.Keys.ToHashSet().SetEquals(commands.Keys);
        commands = all;
        if (changed || State == VoiceState.NoMicrophone) Restart();
    }

    /// <summary>Also after the PC slept, which may leave the microphone silent.</summary>
    public void Restart()
    {
        Stop();
        var before = State;
        State = wanted ? Start() : VoiceState.Off;
        if (State != before || !wanted) Changed?.Invoke();
    }

    VoiceState Start()
    {
        var english = SpeechRecognitionEngine.InstalledRecognizers().Where(r => r.Culture.TwoLetterISOLanguageName == "en")
            .OrderByDescending(r => r.Culture.Name == "en-US").FirstOrDefault();
        if (english == null) return VoiceState.NoEnglish;
        var e = new SpeechRecognitionEngine(english);
        try
        {
            Prepare(e, commands.Keys);
            e.SetInputToDefaultAudioDevice();
            e.SpeechRecognized += (_, a) => Recognized(a.Result);
            e.RecognizeCompleted += (_, a) => { if (e == engine && a.Error != null) MicrophoneLost(); };
            e.RecognizeAsync(RecognizeMode.Multiple);
        }
        catch (InvalidOperationException) // no microphone
        {
            e.Dispose();
            return VoiceState.NoMicrophone;
        }
        engine = e;
        return VoiceState.Listening;
    }

    internal static void Prepare(SpeechRecognitionEngine e, IEnumerable<string> phrases)
    {
        // It would otherwise slowly adapt to the television and to other people.
        e.UpdateRecognizerSetting("AdaptationOn", 0);
        e.UpdateRecognizerSetting("PersistedBackgroundAdaptation", 0);
        var culture = e.RecognizerInfo.Culture;
        e.LoadGrammar(new Grammar(new GrammarBuilder(new Choices([.. phrases])) { Culture = culture }) { Name = CommandsName });
        e.LoadGrammar(new Grammar(new GrammarBuilder(new Choices([.. VoiceCommands.Everyday]), 1, 8) { Culture = culture }));
    }

    internal static bool IsCommand(RecognitionResult result) =>
        result.Grammar?.Name == CommandsName && (result.Audio == null || VoiceCommands.CanTake(result.Text, result.Audio.Duration));

    void Recognized(RecognitionResult result)
    {
        // One that was already on its way when the user switched this off.
        if (State != VoiceState.Listening || !IsCommand(result) || !commands.TryGetValue(result.Text, out var actions)) return;
        bool sure = result.Confidence >= Sure;
        Heard = sure ? $"Heard “{result.Text}”" : $"Not sure: “{result.Text}”? Ignored";
        Changed?.Invoke();
        if (sure) Said?.Invoke(actions);
    }

    void MicrophoneLost()
    {
        Stop();
        State = VoiceState.NoMicrophone;
        Changed?.Invoke();
    }

    void Stop()
    {
        var e = engine;
        engine = null;
        if (e == null) return;
        e.RecognizeAsyncCancel();
        e.Dispose();
    }

    public void Dispose() => Stop();
}
