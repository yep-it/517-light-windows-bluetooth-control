using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using LampRemote.Windows;

namespace LampRemote.Ui;

/// <summary>What to say for each control. Every change is stored at once.</summary>
partial class VoicePage : UserControl
{
    readonly StateStore state;
    readonly VoiceControl voice;
    readonly List<(VoiceCommand Command, TextBox Box, TextBlock Problem)> rows = [];
    bool filling, sure;

    public VoicePage(StateStore state, VoiceControl voice)
    {
        (this.state, this.voice) = (state, voice);
        InitializeComponent();
        foreach (var group in VoiceCommands.List(state.ModeNames, state.Saved).GroupBy(c => c.Group)) AddGroup(group.Key, group);
        Start.TextChanged += (_, _) => { if (!filling) { state.VoiceStart = Start.Text; Refresh(); } };
        Defaults.Click += (_, _) =>
        {
            if (!sure) { sure = true; Defaults.Content = "Sure? Your own sentences will be lost"; Defaults.Foreground = Look.Brush("Error"); return; }
            state.VoiceStart = VoiceCommands.DefaultStart;
            state.VoiceSentences = new Dictionary<string, string>();
            Fill();
        };
        Fill();
    }

    void AddGroup(string title, IEnumerable<VoiceCommand> commands)
    {
        var list = new StackPanel();
        list.Children.Add(new TextBlock { Style = (Style)FindResource("Title"), Text = title });
        foreach (var command in commands)
        {
            var box = new TextBox { MaxLength = 200 };
            AutomationProperties.SetName(box, $"Sentences for {command.Label}");
            box.TextChanged += (_, _) => { if (!filling) Store(command, box.Text); };
            var label = new TextBlock { Style = (Style)FindResource("Note"), Text = command.Label, Width = 104, VerticalAlignment = VerticalAlignment.Center };
            var row = new DockPanel();
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(box);
            var problem = new TextBlock { Style = (Style)FindResource("Note"), Foreground = Look.Brush("Error"), Margin = new(113, 0, 3, 4) };
            list.Children.Add(row);
            list.Children.Add(problem);
            rows.Add((command, box, problem));
        }
        Groups.Children.Add(new Border { Style = (Style)FindResource("Section"), Child = list });
    }

    void Store(VoiceCommand command, string text)
    {
        var own = new Dictionary<string, string>(state.VoiceSentences);
        // Unchanged ones are not stored, so that they follow a changed name.
        if (text.Trim() == command.Default) own.Remove(command.Id); else own[command.Id] = text;
        state.VoiceSentences = own;
        Refresh();
    }

    void Fill()
    {
        filling = true;
        Start.Text = state.VoiceStart;
        foreach (var (command, box, _) in rows) box.Text = state.VoiceSentences.GetValueOrDefault(command.Id, command.Default);
        filling = false;
        sure = false;
        Defaults.Content = "Back to the default sentences";
        Defaults.Foreground = Look.Brush("Light");
        Refresh();
    }

    public void Refresh()
    {
        var setup = state.VoiceSetup();
        Example.Text = Texts.VoiceExamples(setup);
        Heard.ShowIf(voice.Heard != "");
        Heard.Text = voice.Heard;
        Show(StartProblem, setup.Problems.GetValueOrDefault(VoiceCommands.StartId) ?? NotKnown(Start.Text));
        foreach (var (command, box, problem) in rows) Show(problem, setup.Problems.GetValueOrDefault(command.Id) ?? NotKnown(box.Text));
    }

    /// <summary>Known only while voice control is on, a moment after the change.</summary>
    string? NotKnown(string text)
    {
        var words = text.ToLowerInvariant().Split([' ', ',', ';', '-', '.', '!', '?', '"']);
        string[] unknown = [.. voice.CannotSay.Where(words.Contains)];
        return unknown.Length == 0 ? null : $"Not in the English dictionary: {string.Join(", ", unknown)}";
    }

    static void Show(TextBlock block, string? problem)
    {
        block.ShowIf(problem != null);
        block.Text = problem;
    }
}
