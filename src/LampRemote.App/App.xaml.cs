using System.IO;
using System.Windows;
using System.Windows.Threading;
using LampRemote.Ui;
using LampRemote.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace LampRemote;

/// <summary>Puts the parts together. Everything except the radio's sending runs on this one thread.</summary>
partial class App : Application
{
    Mutex? single;
    EventWaitHandle? openRequest;
    ILampRadio radio = null!;
    LampController lamp = null!;
    StateStore state = null!;
    OffScheduler scheduler = null!;
    PanelWindow panel = null!;
    TrayIcon tray = null!;
    WakeTimer wakeTimer = null!;
    VoiceControl voice = null!;
    EventLog log = null!;
    /// <summary>Who asks for the next action, for the log.</summary>
    string source = "panel or tray";
    Status? loggedStatus;
    bool wasAsking;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool demo = e.Args.Contains("--demo");
        string name = demo ? "517LightControl.Demo" : "517LightControl";
        string folder = demo ? Path.Combine(Path.GetTempPath(), name) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);

        // A second start only opens the panel of the first.
        openRequest = new(false, EventResetMode.AutoReset, $@"Local\{name}.Open");
        single = new(true, $@"Local\{name}", out bool first);
        if (!first) { openRequest.Set(); Shutdown(); return; }

        DispatcherUnhandledException += (_, a) =>
        {
            File.AppendAllText(Path.Combine(folder, "error.log"), $"{DateTime.Now:s} {a.Exception}\n");
            MessageBox.Show($"The app must close, so the daily off time will not work.\n\n{a.Exception.Message}", Texts.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        };

        state = new(folder);
        log = new(Path.Combine(folder, "log.txt"), TimeProvider.System);
        log.Write($"started, version {typeof(App).Assembly.GetName().Version?.ToString(3)}");
        radio = demo ? new DemoRadio() : new DongleRadio(WinUsbDevice.Open, action => Dispatcher.BeginInvoke(action));
        lamp = new(state, radio, TimeProvider.System);
        scheduler = new(lamp, state, TimeProvider.System);
        wakeTimer = new();
        voice = new(action => Dispatcher.BeginInvoke(action), new VoiceFiles(Path.Combine(folder, "voice")), () => state.Microphone, new VoiceLink(demo ? VoiceLink.PipeName + ".Demo" : VoiceLink.PipeName, action => Dispatcher.BeginInvoke(action)), log);
        Func<RadioResult> checkAdapter = demo ? () => RadioResult.Ok : WinUsbDevice.Check;
        Action<bool> autostart = demo ? _ => { } : Autostart.Set;
        autostart(state.StartWithWindows);

        Forms.Application.SetColorMode(Forms.SystemColorMode.System);
        panel = new(lamp, state, scheduler, checkAdapter, autostart, voice, Listen, log, staysOpen: demo);
        tray = new(lamp, state, panel, voice, Listen, OpenAtMouse, Quit);
        panel.DailyChanged += PlanWaking;
        scheduler.Missed += () => tray.Report(Texts.OffMissedTitle, Texts.OffMissed);
        scheduler.Failed += status => tray.Report(Texts.OffMissedTitle, Texts.Of(status, state));
        lamp.Asked += action => log.Write($"{source}: {Texts.Of(action)}");
        lamp.Changed += LampChanged;
        voice.Said += actions => As("voice", () => { foreach (var action in actions) lamp.Perform(action); });
        if (state.VoiceControl) Listen(true);
        if (state.Loaded == LoadResult.Lost) tray.Report(Texts.AppName, Texts.SettingsLost);

        ThreadPool.RegisterWaitForSingleObject(openRequest, (_, _) => Dispatcher.BeginInvoke(OpenAtCorner), null, Timeout.Infinite, false);
        SystemEvents.PowerModeChanged += (_, a) => { if (a.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(() => { log.Write("the PC woke up"); Tick(); voice.Restart(); }); };
        SystemEvents.TimeChanged += (_, _) => Dispatcher.BeginInvoke(() => { TimeZoneInfo.ClearCachedData(); As("daily off time", scheduler.ClockChanged); PlanWaking(); });
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { Tick(); PlanWaking(); if (panel.IsVisible) panel.Recheck(); tray.Refresh(); voice.Check(state.VoiceSetup()); };
        timer.Start();
        Tick();
        PlanWaking();

        wasAsking = lamp.Asking;
        if (!e.Args.Contains(Autostart.BackgroundArgument)) OpenAtCorner();
    }

    void LampChanged()
    {
        // A saved light from the tray menu may need to know the current colour first.
        if (lamp.Asking && !wasAsking && !panel.IsVisible) OpenAtCorner();
        wasAsking = lamp.Asking;
        if (lamp.Status.IsError && lamp.Status != loggedStatus) log.Write($"problem: {Texts.Of(lamp.Status, state)}");
        loggedStatus = lamp.Status;
    }

    void Tick() => As("daily off time", scheduler.Tick);

    void As(string who, Action act)
    {
        string before = source;
        source = who;
        try { act(); } finally { source = before; }
    }

    void Listen(bool on)
    {
        state.VoiceControl = on;
        voice.Set(on, state.VoiceFromHayClaude, state.VoiceSetup());
    }

    void PlanWaking() => wakeTimer.Set(state.DailyDueAt);

    void OpenAtMouse() => panel.Open(Forms.Cursor.Position);

    void OpenAtCorner()
    {
        var area = Forms.Screen.PrimaryScreen!.WorkingArea;
        panel.Open(new(area.Right, area.Bottom));
    }

    void Quit()
    {
        log.Write("closed");
        tray.Dispose();
        panel.CloseForGood();
        (radio as IDisposable)?.Dispose();
        wakeTimer.Dispose();
        voice.Dispose();
        Shutdown();
    }
}
