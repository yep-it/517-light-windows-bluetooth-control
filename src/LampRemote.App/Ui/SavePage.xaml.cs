using System.Windows.Controls;
using System.Windows.Input;

namespace LampRemote.Ui;

partial class SavePage : UserControl
{
    readonly List<(int? Glow, Button Button)> choices = [];
    int? glow;

    public SavePage(StateStore state, White white, Action done)
    {
        InitializeComponent();
        WithWhite.Content = $"White: {white.Brightness}% light, {white.Tone}% cold";
        AddChoice(null, "Leave as is");
        AddChoice(LampAction.GlowOffMode, "Off");
        for (int i = 0; i < LampLogic.Modes; i++) AddChoice(i, state.ModeNames[i]);
        LightName.TextChanged += (_, _) => Refresh();
        WithWhite.OnSwitched(_ => Refresh());
        Cancel.Click += (_, _) => done();
        Save.Click += (_, _) => Store();
        LightName.KeyDown += (_, e) => { if (e.Key == Key.Enter && Save.IsEnabled) Store(); };
        Loaded += (_, _) => LightName.Focus();
        Refresh();

        void Store()
        {
            state.Saved = [.. state.Saved, new SavedLight(LightName.Text.Trim(), WithWhite.IsChecked == true ? white : null, glow)];
            done();
        }
    }

    void AddChoice(int? value, string label)
    {
        var button = Look.Key(label, () => { glow = value; Refresh(); });
        choices.Add((value, button));
        Choices.Children.Add(button);
    }

    void Refresh()
    {
        foreach (var (value, button) in choices) Look.Highlight(button, value == glow);
        Save.IsEnabled = LightName.Text.Trim() != "" && (WithWhite.IsChecked == true || glow != null);
    }
}
