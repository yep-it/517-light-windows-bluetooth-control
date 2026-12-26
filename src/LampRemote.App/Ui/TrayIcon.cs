using System.Drawing;
using System.Windows.Forms;
using LampRemote.Windows;

namespace LampRemote.Ui;

/// <summary>Left click opens the panel, right click a short menu.</summary>
sealed class TrayIcon : IDisposable
{
    const int SavedInMenu = 4;

    readonly LampController lamp;
    readonly StateStore state;
    readonly VoiceControl voice;
    readonly Action<bool> listen;
    readonly NotifyIcon icon;
    readonly ContextMenuStrip menu = new() { ShowImageMargin = false, ShowCheckMargin = true };
    readonly Icon normal = Load("lamp.ico"), problem = Load("lamp-problem.ico");
    readonly Action open, exit;
    bool unseen;

    public TrayIcon(LampController lamp, StateStore state, PanelWindow panel, VoiceControl voice, Action<bool> listen, Action open, Action exit)
    {
        (this.lamp, this.state, this.voice, this.listen, this.open, this.exit) = (lamp, state, voice, listen, open, exit);
        FillMenu();
        menu.Opening += (_, _) => FillMenu();
        icon = new() { Icon = normal, ContextMenuStrip = menu, Visible = true };
        bool closedByThisClick = false;
        icon.MouseDown += (_, _) => closedByThisClick = DateTime.UtcNow - panel.HiddenAt < TimeSpan.FromMilliseconds(300);
        icon.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (panel.IsVisible) panel.Hide(); else if (!closedByThisClick) open();
        };
        icon.BalloonTipClicked += (_, _) => open();
        panel.IsVisibleChanged += (_, _) => { if (panel.IsVisible) { unseen = false; Refresh(); } };
        lamp.Changed += Refresh;
        voice.Changed += Refresh;
        Refresh();
    }

    static Icon Load(string name) => new(typeof(TrayIcon).Assembly.GetManifestResourceStream(name)!, SystemInformation.SmallIconSize);

    /// <summary>Also needed now and then without a change, because a timer runs out silently.</summary>
    public void Refresh()
    {
        icon.Icon = unseen || lamp.Status.IsError ? problem : normal;
        string text = $"{Texts.AppName}\n{Texts.Of(lamp.Status, state)}";
        if (voice.State != VoiceState.Off) text += $"\n{Texts.Of(voice.State, state)}";
        icon.Text = text[..Math.Min(text.Length, 127)]; // the longest Windows takes
    }

    /// <summary>For something that went wrong while nobody was looking. The icon stays marked until the panel is opened.</summary>
    public void Report(string title, string text)
    {
        unseen = true;
        Refresh();
        icon.ShowBalloonTip(10_000, title, text, ToolTipIcon.Warning);
    }

    void FillMenu()
    {
        var old = menu.Items.Cast<ToolStripItem>().ToArray();
        menu.Items.Clear();
        foreach (var item in old) item.Dispose();
        Add("On", new LampAction.LampOn());
        Add("Off", new LampAction.LampOff());
        Add("Night", new LampAction.Night());
        menu.Items.Add(new ToolStripSeparator());
        Add("Warm", LampAction.Warm);
        Add("Neutral", LampAction.Neutral);
        Add("Cold", LampAction.Cold);
        menu.Items.Add(new ToolStripSeparator());
        foreach (var light in state.Saved.Take(SavedInMenu)) Add(light.Name.Replace("&", "&&"), light.ToAction());
        var sleep = new ToolStripMenuItem("Off in");
        ((ToolStripDropDownMenu)sleep.DropDown).ShowImageMargin = false;
        ((ToolStripDropDownMenu)sleep.DropDown).ShowCheckMargin = true;
        foreach (int minutes in new[] { 15, 30, 45, 60 })
        {
            sleep.DropDownItems.Add(new ToolStripMenuItem(Texts.Short(minutes), null, (_, _) => lamp.Perform(lamp.TimerPressed(minutes)))
            {
                Checked = lamp.RunningTimer == minutes,
            });
        }
        menu.Items.Add(sleep);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Voice control", null, (_, _) => listen(!state.VoiceControl)) { Checked = state.VoiceControl });
        menu.Items.Add("Open", null, (_, _) => open());
        menu.Items.Add("Exit", null, (_, _) => exit());

        void Add(string label, LampAction action) => menu.Items.Add(label, null, (_, _) => lamp.Perform(action));
    }

    public void Dispose()
    {
        lamp.Changed -= Refresh;
        voice.Changed -= Refresh;
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}
