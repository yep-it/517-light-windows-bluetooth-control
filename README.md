# 517 Light Control for Windows

Controls a **517 Light** Bluetooth ceiling lamp from the Windows tray. It does what the
[Android app](https://github.com/yep-it/517-light-android-bluetooth-control) does.

<p align="center">
  <img src="docs/images/panel.png" width="300" alt="The panel with white light, backlight, saved lights, sleep timer and daily off time">
  <img src="docs/images/settings.png" width="300" alt="Settings with pairing, adapter, start with Windows and names">
</p>

> This is an unofficial hobby project. It is not made or supported by the maker of the lamp.

## What you need

- Windows 11 with the .NET 10 Desktop Runtime.
- A USB Bluetooth adapter with the **CSR8510 A10** chip (USB ID `0A12 0001`), used **only for the lamp**.

Windows does not let apps send the kind of Bluetooth signal this lamp listens for. The app therefore controls the adapter directly,
through the WinUSB driver. While it has that driver, Windows cannot use the adapter for headphones or anything else.

### Switch the adapter's driver, once

1. Download [Zadig](https://zadig.akeo.ie/) and start it.
2. Tick **Options, List All Devices**, and choose **CSR8510 A10**.
3. **Check that USB ID shows `0A12` `0001`.** Another device would stop working.
4. Choose **WinUSB** and press **Replace Driver**.

To undo it: in Device Manager, under Universal Serial Bus devices, uninstall the adapter with its driver, then replug it.

### Pair

Switch the lamp off and on at the wall. Within 5 seconds, press **Settings, Pair**. The lamp should flash.

## Use

- **Left click** on the tray icon opens the panel. Click elsewhere or press Esc to close it.
- **Right click** gives a short menu.
- Windows hides new tray icons behind the arrow. Drag the icon out once to keep it visible.
- A red dot on the icon means that something was not sent.

| Button | What it does |
|---|---|
| Off | Switches off the white light and the backlight, and cancels the sleep timer |
| 15m to 1h, Other | The sleep timer. Press the highlighted time again to cancel it |
| 25% to 100%, sliders | Exact levels. The mouse wheel works too |
| Light − / +, K − / + | One step, as on the remote |
| Orange to Fastest | A backlight colour or cycle. Takes up to about 12 seconds, because the lamp can only step to the next one |
| Glow on | Lights the backlight at the next colour straight away |
| Fix | Corrects the app when the backlight shows a different colour than you chose |

### Good to know

- **The lamp never reports its state.** The app shows what it last sent.
- **The phone and the PC count the backlight colours separately.** After using one, the other may be wrong. Press **Fix**.
- **The lamp itself counts down the sleep timer.** The PC only sets it, so you can switch the PC off afterwards. Leave the lamp's wall
  switch on. The lamp blinks when the timer is set, which may move the backlight, so the next colour you choose asks "What colour is it
  now?" once.
- **The daily off time needs the PC.** The app must be running. It wakes a sleeping PC if the power settings allow it. If the PC is shut
  down, the lamp stays on, and the app says so at the next start.

## Build

Needs the .NET 10 SDK.

```sh
dotnet test tests/LampRemote.Core.Tests
dotnet publish src/LampRemote.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

`517LightControl.exe --demo` shows the app without an adapter and sends nothing.

| Folder | Content |
|---|---|
| `src/LampRemote.Core` | Protocol, backlight steps, timers, storage and adapter commands, without Windows code |
| `src/LampRemote.App` | Tray icon, panel, USB access and waking the PC |
| `tools/RadioProbe` | The small test program that proved the adapter works; kept for reference |

Settings are kept in `%LOCALAPPDATA%\517LightControl`. They include the ID that the lamp remembers, so deleting them means pairing again.

## Licence

[MIT](LICENSE). The lamp protocol is ported from [ha-ble-adv](https://github.com/NicoIIT/ha-ble-adv) by @NicoIIT, see
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
