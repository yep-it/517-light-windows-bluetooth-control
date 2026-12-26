# Design

## Why the app controls the adapter itself

The lamp listens for a Bluetooth LE advertisement of exactly 31 bytes:

| Bytes | Content |
|---|---|
| `02 01 19` | Flags |
| `1B 03` | Length 27, type `0x03`: "complete list of 16-bit service UUIDs" |
| 26 bytes | The signed, scrambled command from `LampProtocol.Encode` |

Windows reserves type `0x03` and the flags for itself. Its
[`BluetoothLEAdvertisementPublisher`](https://learn.microsoft.com/en-us/uwp/api/windows.devices.bluetooth.advertisement.bluetoothleadvertisementpublisher)
refuses both, so an app cannot send this through Windows Bluetooth, whatever the adapter.

| Way around it | For | Against |
|---|---|---|
| **USB adapter with the WinUSB driver (chosen)** | One small part, everything stays on the PC | The adapter cannot be used for anything else |
| ESP32 board near the lamp | The PC's range does not matter | A second program to write and maintain |
| Android phone as a bridge | Nothing to buy | The phone must be at home and awake |

## Sending

Commands for the adapter, each checked for success:

| When | Command | Values |
|---|---|---|
| Opened and closed | Reset `0x0C03` | |
| Per packet | Set advertising parameters `0x2006` | 20 ms interval, connectable, all three channels |
| | Set advertising data `0x2008` | The 31 bytes |
| | Advertising on, later off, `0x200A` | 750 ms apart, 1500 ms for pairing |

The adapter stays open. If it was unplugged or the PC slept, the app opens it again and repeats the packet once.

## Lamp commands

All were tried on the real lamp.

| Function | Command |
|---|---|
| Pair, within 5 s of power-on | `0x28` |
| Lamp on, off | `0x10`, `0x11` |
| Backlight on, off | `0x12`, `0x13` |
| White level | `0x21`, a1 = cold, a2 = warm, 0 to 255 |
| Brightness + / −, warmth + / − | `0x21` with a0 = `0x14`, `0x28`, `0x18`, `0x24` |
| Night light | `0x23` |
| Sleep timer | `0x41`, a0 + 256 × a1 = minutes |

## Rules learned on the real lamp

- The packet counter runs 0 to 124. The lamp appears to ignore 125.
- Every backlight "on" after an "off" moves one mode forward in a fixed list of eight. The app saves the position after every step, so an
  interruption never loses the count.
- The position is wrong after the remote, the phone or the lamp's own timer. Then a colour goes to the wrong one, or nothing happens because the app
  believes it is showing already. "Next" is always right, and "this is orange" corrects the position without any click of the lamp.
- The lamp clicks at each backlight step, probably a relay. The app takes the fewest steps and never steps without a request.
- White levels first send "lamp on", unless this app lit the lamp within the last minute, because the remote may have switched it off.
- A new white level replaces one still waiting. At most five brightness or warmth steps wait; more shows "Busy".
- The lamp reports nothing, so the app says "Sent", never that the lamp is on. Every failure to send is shown.

## Sleep timer

The Android app keeps the time on the phone. A PC is often switched off at night, so here the lamp counts down itself.

- The lamp blinks when its timer is set, and how far this moves the backlight is unknown. The app then treats the colour as unknown and asks
  once, when the next colour is chosen.
- Off also cancels the timer. Otherwise the lamp could go off by itself after it was switched on again.
- **Not confirmed yet:** times longer than 2 minutes, and that a timer of 0 minutes cancels a running one.

## Daily off time

The app sends Off twice at that time, because nobody is there to notice a miss.

- It asks Windows to wake a sleeping PC. Power settings can forbid this, and the panel then says so.
- After waking, the adapter may need a moment, so a failed Off is tried again for one minute.
- Up to 15 minutes late, Off is still sent. Later, the lamp is left alone and the app reports the miss.

## Voice control

It uses [Vosk](https://github.com/alphacep/vosk-api) with its small English model, both inside the exe. They are unpacked when voice control is
first switched on, and loaded only while it is on.

- Every phrase is listed beforehand: a start phrase and then a sentence of a control. The user can change both, but there is always a start
  phrase, or "off" in a conversation would switch the lamp. Everything else matches the unknown word, and a phrase is only obeyed when nothing
  else was said with it.
- Phrases with words that the model does not know are left out, and Settings names those words.

The speech recognition built into Windows was tried first, because it adds nothing to the app. It is not good enough:

| Test | Windows | Vosk |
|---|---|---|
| A real person with an accent, a quiet camera microphone: 12 commands | 0 | 12 |
| Generated voices with noise, five levels: 93 commands each | 79 to 93 | 92 to 93 |
| Wrong commands in these tests | 0 | 0 |
| Reactions to ordinary sentences | 1 of 75 at two of the levels | 0 of 141 at all levels |

The lesson: generated voices say little about real ones.

## Storage

One JSON file with a backup in `%LOCALAPPDATA%\517LightControl`, written to a new file and then swapped in. A damaged file is replaced by the
backup. If both are lost, the app says that the lamp must be paired again.
