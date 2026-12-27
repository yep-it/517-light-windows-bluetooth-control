# 517 Light Control for Windows

[![Download](https://img.shields.io/github/v/release/yep-it/517-light-windows-bluetooth-control?label=download)](https://github.com/yep-it/517-light-windows-bluetooth-control/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Windows 11](https://img.shields.io/badge/Windows-11-0078D4.svg)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4.svg)

A Windows tray app that replaces the remote of a **517 Light** Bluetooth ceiling lamp.
One click on the tray icon opens a panel where every light has its own button.

<p align="center">
  <img src="docs/images/panel.png" width="380" alt="The panel with buttons for white light, backlight colours, saved lights, the sleep timer and the daily off time">
</p>

**[Download the latest version](https://github.com/yep-it/517-light-windows-bluetooth-control/releases/latest)** ·
[Set up](#set-up) · [Use](#use) · [Troubleshooting](#troubleshooting) · [How it works](#how-it-works) · [Build](#build) ·
[Android version](https://github.com/yep-it/517-light-android-bluetooth-control)

> This is an unofficial hobby project. It is not made or supported by the maker of the lamp or of the LampSmart Pro app.

## What it does

- **White light:** warm, neutral, cold and night light, with sliders for exact brightness and warmth.
- **Backlight:** orange, blue, pink or one of five colour cycles, picked directly.
- **Sleep timer:** 15, 30 or 45 minutes, 1 hour, or your own time up to 4 hours. The lamp counts down by itself, so you can switch the PC off.
- **Daily off time:** switches the lamp off at a set time on the days you choose, while the PC is on or asleep.
- **Saved lights:** store a light you like and get it back with one click.
- **Voice control:** say "lamp warm" or "lamp twenty percent", or choose your own sentences. In English, optional, and recognised on your PC.
- **Private:** no account, no ads, no tracking. The app does not use the internet.

| Which colour is it? | Save a light | Settings |
|:---:|:---:|:---:|
| <img src="docs/images/fix.png" width="250" alt="The question about the current backlight colour"> | <img src="docs/images/save.png" width="250" alt="Saving a light with a name, white level and backlight"> | <img src="docs/images/settings.png" width="250" alt="Pairing, adapter state, start with Windows, saved lights and backlight names"> |

## What you need

| | Tested | Notes |
|---|---|---|
| Lamp | 517 Light, 3 colour, 224 W (01555) | Normally controlled by its remote or by LampSmart Pro. Other lamps for that app **may** work, but this is untested |
| Bluetooth adapter | USB adapter with the **CSR8510 A10** chip, USB ID `0A12 0001` | Used **only for the lamp**. The app looks for exactly this USB ID |
| PC | Windows 11 | With the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |

**Why its own adapter?** Windows does not let apps send the kind of Bluetooth signal this lamp listens for. The app therefore controls the
adapter directly, through the WinUSB driver. While it has that driver, Windows cannot use the adapter for headphones or anything else.
For those you need a second adapter.

## Set up

Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64), if you do not have it yet. Then download
`517LightControl.exe` from the [latest release](https://github.com/yep-it/517-light-windows-bluetooth-control/releases/latest) and put it in a
folder where it can stay, because Windows starts it from there. The file is not signed, so Windows may warn you when you open it for the
first time. You can also [build it yourself](#build).

### 1. Switch the adapter's driver, once

1. Download [Zadig](https://zadig.akeo.ie/) and start it.
2. Open the **Options** menu and tick **List All Devices**.
3. Choose **CSR8510 A10** in the list.
4. **Check that USB ID shows `0A12` `0001`.** If you replace the driver of another device, such as your keyboard, it stops working.
5. Choose **WinUSB** on the right and press **Replace Driver**.

**To undo it,** open Device Manager, find the adapter under *Universal Serial Bus devices*, uninstall it together with its driver, and replug it.

### 2. Pair with the lamp

1. Start `517LightControl.exe` and open **Settings**.
2. Switch the lamp off and on **at the wall**.
3. Within 5 seconds, press **Pair**. The lamp should flash.

### 3. Keep the icon visible

Windows hides new tray icons behind the small arrow. Drag the lamp icon out of there once.

The app starts with Windows. You can turn that off in **Settings**.

## Use

**Left click** on the tray icon opens the panel. Click elsewhere or press Esc to close it.
**Right click** gives a short menu with On, Off, the white presets, your first four saved lights, the sleep timer and voice control.

| Button | What it does |
|---|---|
| On, Off | Off switches off both the white light and the backlight, and cancels the sleep timer |
| Night | The lamp's own night light |
| Warm, Neutral, Cold | White light at full brightness |
| 25% to 100%, sliders | Brightness and warmth. The mouse wheel works on the sliders |
| Light − / +, K − / + | One step dimmer or brighter, warmer or colder, as on the remote |
| Orange, Blue, Pink | A steady backlight colour |
| Slow, 1 s, Quick, Very quick, Fastest | Backlight colour cycles by speed |
| Glow on, Glow off | Lights the backlight at its next colour straight away, or switches off only the backlight |
| Next | One step to the next backlight colour, even if the app is wrong about the current one |
| Fix | Corrects the app when the backlight shows a different colour than you chose |
| 15m to 1h, Other | Sleep timer. The running one is highlighted; press it again to cancel |

### Voice control

It is off until you switch it on in **Settings** or in the tray menu. Say the start phrase, then the sentence of a control:

| Say "lamp ..." | What it does |
|---|---|
| on, off, night | The main buttons |
| warm, neutral, cold, or "make it warm" | White light at full brightness |
| twenty percent, or "make it twenty percent"; half, full | Brightness, in steps of five |
| brighter, dimmer, warmer, cooler | One step. "Much brighter" takes three |
| orange, blue, pink, slow, one second, quick, very quick, fastest | Backlight, by the names in Settings |
| next color, or "backlight next" | One step to the next backlight colour. Always works |
| this is orange, this is blue, this is pink | Tells the app which colour you see, if it was wrong. After that, naming a colour goes straight to it |
| backlight on, backlight off | Only the backlight |
| off in thirty minutes, off in half an hour, off in two hours | The sleep timer, from 1 minute to 4 hours |
| cancel timer | Cancels the sleep timer |
| the name of a saved light | For example "lamp reading" |

**You can change all of it** under **Settings, Choose what to say**: the start phrase, such as "hey lamp" or "computer", and the sentences of every
control, such as "make it cosy" for Warm. In the sentences for brightness and the timer, `#` stands for the number or time. The page tells you when a
word is not in the English dictionary or when two controls have the same sentence.

<p align="center">
  <img src="docs/images/voice.png" width="300" alt="The page for choosing the start phrase and the sentence of each control">
</p>

It listens with the microphone you choose in Settings, or else the default one of Windows, and keeps it open while voice control is on. Speech is recognised on your PC by
[Vosk](https://github.com/alphacep/vosk-api), and no sound is recorded or sent. Pause briefly before a command: it is only obeyed when nothing
else is said with it. Settings shows what was understood last. While it is on, the app needs about 240 MB of memory.

**Another app can listen instead.** If you also use the voice assistant Hay Claude, tick **Hay Claude listens for this app** in Settings. Only one app then keeps
the microphone open, and this one needs less memory. The sentences are still chosen here, and Hay Claude sends only which of them it heard, over a named pipe
that only your Windows user can open. While Hay Claude is closed, the lamp does not react to your voice.

### Good to know

- **Changing the backlight takes a few seconds.** The lamp can only step to the *next* colour by switching the backlight off and on.
  The app does these steps for you and always takes the shortest way, up to about 12 seconds. You may hear the lamp click.
- **The lamp never reports its state.** The app shows what it last sent. If you also use the remote or the Android app, the backlight may
  no longer match; press **Fix** and tell the app which colour you see.
- **The sleep timer runs in the lamp.** Leave its wall switch on. The lamp blinks when the timer is set, which may change the backlight, so
  the next colour you choose first asks which one is showing.
- **The daily off time needs the PC.** The app must be running, with the PC on or asleep. If the PC was switched off, the app tells you at
  the next start.

> [!NOTE]
> The lamp's own timer was confirmed with 2 minutes. Longer times, and cancelling a running timer, are not confirmed on a real lamp yet.

## Troubleshooting

| Problem | Try this |
|---|---|
| "The Bluetooth adapter is not plugged in" | Plug it in, or try another USB port. Only USB ID `0A12 0001` is recognised |
| "The adapter has the wrong driver" | Windows took the adapter back. [Switch the driver](#1-switch-the-adapters-driver-once) again |
| "Another program is using the adapter" | Close the other program, such as `RadioProbe` |
| "Sent", but the lamp does not react | Move the adapter closer to the lamp, for example with a USB extension cable, then pair again |
| Pairing does nothing | Use the wall switch, not the remote, and press Pair within 5 seconds |
| Wrong backlight colour | Press **Fix** and answer which colour you see |
| Voice control does not react | In Settings, the bar must move when you speak. If not, choose another microphone there, or raise its volume in the Windows sound settings. If it moves, look at what Settings says it heard |
| The lamp did something you did not ask for | **Settings, Open the log** shows every command, where it came from, and what voice control took for a command. A start phrase of two words, such as "hey lamp", makes mistakes less likely |
| A red dot on the tray icon | Something was not sent. Open the panel to see why |

## How it works

The lamp does not connect to the PC. It listens for short Bluetooth LE advertisements, the kind of signal beacons use.
Each button press is broadcast for about a second, and the lamp picks it up. Nothing comes back.

```mermaid
flowchart LR
    P[Panel] --> C
    T[Tray menu] --> C
    S[Daily off time] --> C
    V[Voice control] --> C
    C[LampController<br>queue and backlight steps] --> E[LampProtocol<br>signed 26-byte packet]
    E --> R[Dongle<br>Bluetooth commands]
    R --> U[WinUSB<br>CSR8510 adapter]
    U -.one way.-> L((Lamp))
```

More about the packets, the backlight steps and the choices behind them is in [docs/design.md](docs/design.md).

## Build

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
dotnet test tests/LampRemote.Core.Tests
dotnet publish src/LampRemote.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

The app is then `dist/517LightControl.exe`. The first build downloads the 41 MB speech model from alphacephei.com and checks it.
`517LightControl.exe --demo` shows the app without an adapter or lamp, and sends nothing.

| Folder | Content |
|---|---|
| `src/LampRemote.Core/` | Protocol, backlight steps, daily off time, storage and adapter commands, without Windows code |
| `src/LampRemote.App/` | Tray icon, panel, voice control, USB access and waking the PC |
| `tests/` | Tests against a simulated lamp and a simulated adapter |
| `tools/RadioProbe/` | A small console program to check whether an adapter and a lamp work together |

Settings and the log are kept in `%LOCALAPPDATA%\517LightControl`. They include the ID the lamp remembers from pairing: keep it private, because whoever
has it can control your lamp from nearby. If you delete the folder, you have to pair again.

## Contributing

Issues and pull requests are welcome. If you tried another lamp or adapter, please say which model it is and which buttons worked.

## Credits

The lamp protocol is ported from [ha-ble-adv](https://github.com/NicoIIT/ha-ble-adv) by @NicoIIT, which also supports many other lamps and fans
through Home Assistant. Speech is recognised by [Vosk](https://github.com/alphacep/vosk-api). [BTstack](https://github.com/bluekitchen/btstack) and [Bumble](https://github.com/google/bumble) showed that an adapter
can be controlled through WinUSB.

## License

[MIT](LICENSE). Third-party licences are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
