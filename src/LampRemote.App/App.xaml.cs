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
        radio = demo ? new DemoRadio() : new DongleRadio(WinUsbDevice.Open, action => Dispatcher.BeginInvoke(action));
        lamp = new(state, radio, TimeProvider.System);
        scheduler = new(lamp, state, TimeProvider.System);
        wakeTimer = new();
        voice = new(action => Dispatcher.BeginInvoke(action), new VoiceFiles(Path.Combine(folder, "voice")), () => state.Microphone);
        Func<RadioResult> checkAdapter = demo ? () => RadioResult.Ok : WinUsbDevice.Check;
        Action<bool> autostart = demo ? _ => { } : Autostart.Set;
        autostart(state.StartWithWindows);

        Forms.Application.SetColorMode(Forms.SystemColorMode.System);
        panel = new(lamp, state, scheduler, checkAdapter, autostart, voice, Listen, staysOpen: demo);
        tray = new(lamp, state, panel, voice, Listen, OpenAtMouse, Quit);
        panel.DailyChanged += PlanWaking;
        scheduler.Missed += () => tray.Report(Texts.OffMissedTitle, Texts.OffMissed);
        scheduler.Failed += status => tray.Report(Texts.OffMissedTitle, Texts.Of(status, state));
        lamp.Changed += LampChanged;
        voice.Said += actions => { foreach (var action in actions) lamp.Perform(action); };
        if (state.VoiceControl) Listen(true);
        if (state.Loaded == LoadResult.Lost) tray.Report(Texts.AppName, Texts.SettingsLost);

        ThreadPool.RegisterWaitForSingleObject(openRequest, (_, _) => Dispatcher.BeginInvoke(OpenAtCorner), null, Timeout.Infinite, false);
        SystemEvents.PowerModeChanged += (_, a) => { if (a.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(() => { scheduler.Tick(); voice.Restart(); }); };
        SystemEvents.TimeChanged += (_, _) => Dispatcher.BeginInvoke(() => { TimeZoneInfo.ClearCachedData(); scheduler.ClockChanged(); PlanWaking(); });
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { scheduler.Tick(); PlanWaking(); if (panel.IsVisible) panel.Recheck(); tray.Refresh(); voice.Check(Commands()); };
        timer.Start();
        scheduler.Tick();
        PlanWaking();

        wasAsking = lamp.Asking;
        if (!e.Args.Contains(Autostart.BackgroundArgument)) OpenAtCorner();
    }

    void LampChanged()
    {
        // A saved light from the tray menu may need to know the current colour first.
        if (lamp.Asking && !wasAsking && !panel.IsVisible) OpenAtCorner();
        wasAsking = lamp.Asking;
    }

    void Listen(bool on)
    {
        state.VoiceControl = on;
        voice.Set(on, Commands());
    }

    IReadOnlyDictionary<string, LampAction[]> Commands() => state.VoiceSetup().Phrases;

    void PlanWaking() => wakeTimer.Set(state.DailyDueAt);

    void OpenAtMouse() => panel.Open(Forms.Cursor.Position);

    void OpenAtCorner()
    {
        var area = Forms.Screen.PrimaryScreen!.WorkingArea;
        panel.Open(new(area.Right, area.Bottom));
    }

    void Quit()
    {
        tray.Dispose();
        panel.CloseForGood();
        (radio as IDisposable)?.Dispose();
        wakeTimer.Dispose();
        voice.Dispose();
        Shutdown();
    }
}
