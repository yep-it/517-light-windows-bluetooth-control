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

It uses the speech recognition that Windows has built in (`System.Speech`), because it works offline and adds almost nothing to the app.

- Every phrase is listed beforehand and starts with "lamp".
- The recogniser always picks the closest phrase it knows. With only the commands it took noise for "lamp half" and "champagne for everyone" for
  "lamp pink". It therefore also knows about 100 everyday words, which do nothing. Free dictation next to the commands was tried as well, but
  then it missed many commands.
- A phrase that took much longer than it can take is ignored. "Lamp off" followed by noise was heard as "lamp off in one minute".
- Adapting to the speaker is off, because it would also adapt to the television.

Measured with three generated voices, 31 commands and 25 ordinary sentences each, in one recording with noise:

| Speech, noise (peak) | Commands understood | Wrong command | Reacted to ordinary talk |
|---|---|---|---|
| 0.50, 0.002 | 93 of 93 | 0 | 0 of 75 |
| 0.20, 0.005 | 81 of 93 | 0 | 0 of 75 |
| 0.10, 0.005 | 79 of 93 | 0 | 1 of 75 |
| 0.06, 0.004 | 79 of 93 | 0 | 1 of 75 |
| 0.50, 0.020 | 79 of 93 | 0 | 0 of 75 |

Generated voices are clearer than people, so real use will be worse. The one reaction was to "that lamp off the kitchen looks strange".

## Storage

One JSON file with a backup in `%LOCALAPPDATA%\517LightControl`, written to a new file and then swapped in. A damaged file is replaced by the
backup. If both are lost, the app says that the lamp must be paired again.
