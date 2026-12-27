using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LampRemote.Windows;
using Screen = System.Windows.Forms.Screen;
using ScreenPoint = System.Drawing.Point;

namespace LampRemote.Ui;

/// <summary>The panel above the tray. It hides when the user clicks elsewhere.</summary>
partial class PanelWindow : Window
{
    const int Gap = 12;

    readonly LampController lamp;
    readonly StateStore state;
    readonly Func<RadioResult> checkAdapter;
    readonly VoiceControl voice;
    readonly LampPage main;
    readonly Func<SettingsPage> openSettings;
    readonly bool staysOpen;
    ScreenPoint anchor;
    bool closing;

    public PanelWindow(LampController lamp, StateStore state, OffScheduler scheduler, Func<RadioResult> checkAdapter, Action<bool> startWithWindows, VoiceControl voice, Action<bool> listen, EventLog log, bool staysOpen)
    {
        (this.lamp, this.state, this.checkAdapter, this.voice, this.staysOpen) = (lamp, state, checkAdapter, voice, staysOpen);
        InitializeComponent();
        main = new(lamp, state, scheduler, () => Page.Content = new SavePage(state, main!.White, ShowMain));
        main.DailyChanged += () => DailyChanged?.Invoke();
        openSettings = () => new(lamp, state, checkAdapter, startWithWindows, voice, listen, ShowVoice, log);
        Page.Content = main;
        ShowActivated = !staysOpen; // the demo is driven by scripts and must not take the keyboard from the user
        Turn.Click += (_, _) => { if (Page.Content == main) ShowSettings(); else GoBack(); };
        lamp.Changed += Refresh;
        voice.Changed += Refresh;
        SizeChanged += (_, _) => Place();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place, DispatcherPriority.Loaded);
    }

    public event Action? DailyChanged;
    /// <summary>When it was last hidden by a click elsewhere, which may have been on the tray icon.</summary>
    public DateTime HiddenAt { get; private set; }

    /// <summary>Opens on the screen of this point, as near to it as possible.</summary>
    public void Open(ScreenPoint near)
    {
        anchor = near;
        ShowMain();
        Recheck();
        Show();
        Place();
        if (staysOpen) return;
        Activate();
        main.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    /// <summary>Notices an adapter that was plugged in or out. Other errors stay until the next button.</summary>
    public void Recheck()
    {
        if (lamp.Status is Status.NotSent { Why: RadioResult.AdapterMissing or RadioResult.WrongDriver } && checkAdapter() == RadioResult.Ok) lamp.ClearError();
        else Refresh();
    }

    void ShowMain()
    {
        Page.Content = main;
        Turn.Content = "Settings";
        Page.ScrollToTop();
        Refresh();
    }

    void GoBack() { if (Page.Content is VoicePage) ShowSettings(); else ShowMain(); }

    void ShowVoice()
    {
        Page.Content = new VoicePage(state, voice);
        Page.ScrollToTop();
        Refresh();
    }

    public void ShowSettings()
    {
        Page.Content = openSettings();
        Turn.Content = "Back";
        Page.ScrollToTop();
        Refresh();
    }

    void Refresh()
    {
        // An adapter that is missing is shown before the first button is pressed.
        var adapter = lamp.Status is Status.Ready ? checkAdapter() : RadioResult.Ok;
        StatusText.Text = state.SaveError is { } problem ? $"Settings cannot be saved: {problem}"
            : adapter != RadioResult.Ok ? Texts.Of(adapter) : Texts.Of(lamp.Status, state);
        StatusText.Foreground = Look.Brush(lamp.Status.IsError || adapter != RadioResult.Ok || state.SaveError != null ? "Error" : "Quiet");
        VoiceText.ShowIf(voice.State != VoiceState.Off);
        VoiceText.Text = Texts.Of(voice.State, state);
        VoiceText.Foreground = Look.Brush(voice.State switch { VoiceState.Listening or VoiceState.HayClaudeListens => "Warm", VoiceState.Starting or VoiceState.NoHayClaude => "Quiet", _ => "Error" });
        main.Refresh();
        (Page.Content as SettingsPage)?.Refresh();
        (Page.Content as VoicePage)?.Refresh();
    }

    /// <summary>Works in real pixels, because every screen may have its own scaling.</summary>
    void Place()
    {
        if (PresentationSource.FromVisual(this) is not HwndSource source) return;
        var area = Screen.FromPoint(anchor).WorkingArea;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        MaxHeight = area.Height / scale - 2 * Gap;
        UpdateLayout();
        int gap = (int)(Gap * scale), width = (int)(ActualWidth * scale), height = (int)(ActualHeight * scale);
        int x = Math.Clamp(anchor.X - width / 2, area.Left + gap, Math.Max(area.Left + gap, area.Right - width - gap));
        int y = Math.Clamp(anchor.Y - height / 2, area.Top + gap, Math.Max(area.Top + gap, area.Bottom - height - gap));
        const uint noSize = 1, noOrder = 4, noActivate = 16;
        SetWindowPos(source.Handle, IntPtr.Zero, x, y, 0, 0, noSize | noOrder | noActivate);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const int corners = 33;
        int round = 2;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, corners, ref round, sizeof(int));
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (staysOpen || closing) return;
        HiddenAt = DateTime.UtcNow;
        Hide();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (Page.Content == main) Hide(); else GoBack();
    }

    /// <summary>Alt+F4 only hides it.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (closing) return;
        e.Cancel = true;
        Hide();
    }

    public void CloseForGood()
    {
        closing = true;
        Close();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
