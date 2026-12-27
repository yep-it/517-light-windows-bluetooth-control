using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using LampRemote.Windows;

namespace LampRemote.Ui;

partial class SettingsPage : UserControl
{
    readonly StateStore state;
    readonly Func<RadioResult> checkAdapter;
    readonly VoiceControl voice;
    readonly Action<bool> listen;
    (Microphone?[] Choices, string? Default, Microphone? Chosen)? shownMicrophones;
    bool looking;

    public SettingsPage(LampController lamp, StateStore state, Func<RadioResult> checkAdapter, Action<bool> startWithWindows, VoiceControl voice, Action<bool> listen, Action openSentences, EventLog log)
    {
        (this.state, this.checkAdapter, this.voice, this.listen) = (state, checkAdapter, voice, listen);
        InitializeComponent();
        Pair.Click += (_, _) => lamp.Perform(new LampAction.Pair());
        Start.IsChecked = state.StartWithWindows;
        Start.OnSwitched(on => { state.StartWithWindows = on; startWithWindows(on); });
        Sentences.Click += (_, _) => openSentences();
        OpenLog.Click += (_, _) => Process.Start(new ProcessStartInfo(log.FilePath) { UseShellExecute = true });
        Voice.OnSwitched(on => { if (on != state.VoiceControl) listen(on); });
        HayClaude.OnSwitched(on => { if (on == state.VoiceFromHayClaude) return; state.VoiceFromHayClaude = on; listen(state.VoiceControl); Refresh(); });
        // Shows whether the microphone hears anything at all.
        var loudness = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        loudness.Tick += (_, _) => Loudness.Width = ((Grid)Loudness.Parent).ActualWidth * voice.Level / 100;
        Loaded += (_, _) => loudness.Start();
        Unloaded += (_, _) => loudness.Stop();
        FillSaved();
        for (int i = 0; i < LampLogic.Modes; i++)
        {
            var box = new TextBox { Text = state.ModeNames[i], MaxLength = 16 };
            AutomationProperties.SetName(box, $"Name of mode {i + 1}");
            box.TextChanged += (_, _) => state.ModeNames = [.. Names.Children.OfType<TextBox>().Select(b => b.Text)];
            Names.Children.Add(box);
        }
        About.Text = $"Version {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3)}. The lamp never reports its state, so this app shows only what it last sent.\n\n"
            + "Lamp protocol ported from ha-ble-adv, MIT License, Copyright (c) 2019 - 2025 @NicoIIT, github.com/NicoIIT/ha-ble-adv"
            + "\n\nVoice control uses Vosk and its English model, Apache License 2.0, Copyright Alpha Cephei Inc., github.com/alphacep/vosk-api, "
            + "and NAudio, MIT License, Copyright 2020 Mark Heath";
        Refresh();
    }

    public void Refresh()
    {
        Voice.IsChecked = state.VoiceControl;
        HayClaude.IsChecked = state.VoiceFromHayClaude;
        HayClaude.ShowIf(state.VoiceControl);
        OwnMicrophone.ShowIf(!state.VoiceFromHayClaude);
        HayClaudeNote.ShowIf(state.VoiceControl && state.VoiceFromHayClaude);
        Meter.ShowIf(voice.State == VoiceState.Listening);
        FillMicrophones();
        Examples.Text = Texts.VoiceExamples(state.VoiceSetup());
        VoiceDetails.ShowIf(voice.State is VoiceState.Listening or VoiceState.HayClaudeListens);
        Heard.Text = voice.Heard != "" ? voice.Heard : voice.State == VoiceState.HayClaudeListens ? "Say a command. What Hay Claude hears is shown here." : "Say something. The bar moves when the microphone hears you.";
        CannotSay.ShowIf(voice.CannotSay.Count > 0);
        CannotSay.Text = $"Not in the English dictionary: {string.Join(", ", voice.CannotSay)}. Choose other words.";
        var adapter = checkAdapter();
        Adapter.Text = adapter switch
        {
            RadioResult.Ok => "Plugged in, with the right driver.",
            RadioResult.AdapterMissing => "Not plugged in.",
            _ => "Plugged in, but Windows is using it, so this app cannot.",
        };
        Adapter.Foreground = Look.Brush(adapter == RadioResult.Ok ? "Light" : "Error");
        AdapterHelp.ShowIf(adapter == RadioResult.WrongDriver);
        AdapterHelp.Text = "Get Zadig from zadig.akeo.ie. Tick Options, List All Devices. Choose CSR8510 A10, check that its USB ID is 0A12 0001, "
            + "choose WinUSB and press Replace Driver.";
    }

    async void FillMicrophones()
    {
        if (looking) return;
        looking = true;
        var chosen = state.Microphone;
        var (all, standard, found) = await Task.Run(() => (Microphones.All(), Microphones.Find(null)?.Name, Microphones.Find(chosen)));
        looking = false;
        if (state.Microphone != chosen) { FillMicrophones(); return; }
        // The chosen one stays in the list while it is unplugged.
        bool missing = chosen != null && found == null;
        Microphone?[] choices = [null, .. all, .. missing ? new[] { chosen } : []];
        if (shownMicrophones is { } shown && shown.Choices.SequenceEqual(choices) && shown.Default == standard && shown.Chosen == chosen) return;
        shownMicrophones = (choices, standard, chosen);
        MicrophoneList.Children.Clear();
        foreach (var microphone in choices)
        {
            string label = microphone == null ? $"Default of Windows{(standard == null ? "" : $": {standard}")}" : missing && microphone == chosen ? $"{microphone.Name}, not plugged in" : microphone.Name;
            var button = Look.Key(label, () =>
            {
                state.Microphone = microphone;
                listen(state.VoiceControl);
                FillMicrophones();
            });
            Look.Highlight(button, chosen == null ? microphone == null : microphone == (missing ? chosen : found));
            MicrophoneList.Children.Add(button);
        }
    }

    void FillSaved()
    {
        Saved.Children.Clear();
        if (state.Saved.Count == 0) Saved.Children.Add(new TextBlock { Style = (System.Windows.Style)FindResource("Note"), Text = "None yet. Press + Save on the main page." });
        foreach (var light in state.Saved)
        {
            var row = new DockPanel();
            bool sure = false;
            Button delete = null!;
            delete = Look.Key("Delete", () =>
            {
                if (!sure) { sure = true; delete.Content = "Sure?"; delete.Foreground = Look.Brush("Error"); return; }
                state.Saved = [.. state.Saved.Where(s => !ReferenceEquals(s, light))];
                if (state.Saved.All(s => s.Name != light.Name)) state.VoiceSentences = state.VoiceSentences.Where(s => s.Key != VoiceCommands.SavedId(light.Name)).ToDictionary();
                FillSaved();
            });
            delete.Width = 80;
            AutomationProperties.SetName(delete, $"Delete {light.Name}");
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            row.Children.Add(new TextBlock { Text = light.Name, Foreground = Look.Brush("Light"), FontSize = 13, Margin = new(3, 0, 3, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center });
            Saved.Children.Add(row);
        }
    }
}
