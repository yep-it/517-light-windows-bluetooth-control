// Throwaway test: can this PC control the lamp through a USB Bluetooth adapter that uses the WinUSB driver?
//   RadioProbe           asks for keys
//   RadioProbe check     looks at the adapter only, sends nothing to the lamp
//   RadioProbe selftest  compares packets with captured ones, needs no adapter

string mode = args.FirstOrDefault() ?? "";
if (mode is not ("" or "check" or "selftest")) { Console.WriteLine("Use: RadioProbe [check | selftest]"); return 2; }
if (!PacketsAreRight()) { Console.WriteLine("Self-test FAILED: the packets are wrong."); return 1; }
if (mode == "selftest") { Console.WriteLine("Self-test passed: all 4 captured packets match."); return 0; }

try
{
    using var dongle = new Dongle();
    Console.WriteLine("Adapter found.\n" + dongle.Describe());
    if (mode == "") Ask(dongle, new Lamp(dongle));
    return 0;
}
catch (DongleException e) { Console.WriteLine(e.Message); return 1; }

static void Ask(Dongle dongle, Lamp lamp)
{
    byte[] flags = [0x19, 0x02, 0x1A];
    Console.TreatControlCAsInput = true; // so that broadcasting is always stopped on the way out
    Console.WriteLine("""

        To pair: switch the lamp off and on at the wall, then press P within 5 seconds.

          P  pair           W  warm           +  brighter
          1  lamp on        N  neutral        -  dimmer
          0  lamp off       C  cold
          S  the lamp's own timer: asks for the minutes, 0 tries to cancel it
          T  range test: 20 brightness changes, dim and bright in turn
          F  try another flags value, only if the lamp ignores everything
          Q  quit

        """);
    while (true)
    {
        ConsoleKeyInfo key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control)) return;
        switch (char.ToLowerInvariant(key.KeyChar))
        {
            case 'p': Send("pair", Lamp.Pair); break;
            case '1': Send("lamp on", Lamp.On); break;
            case '0': Send("lamp off", Lamp.Off); break;
            case 'w': Send("warm", Lamp.White(0, 255)); break;
            case 'n': Send("neutral", Lamp.White(255, 255)); break;
            case 'c': Send("cold", Lamp.White(255, 0)); break;
            case '+' or '=': Send("brighter", Lamp.Brighter); break;
            case '-': Send("dimmer", Lamp.Dimmer); break;
            case 's': SetTimer(); break;
            case 't': RangeTest(); break;
            case 'f':
                dongle.Flags = flags[(Array.IndexOf(flags, dongle.Flags) + 1) % flags.Length];
                Console.WriteLine($"Flags are now 0x{dongle.Flags:X2}. Pair again.");
                break;
            case 'q': return;
        }
        while (Console.KeyAvailable) Console.ReadKey(intercept: true); // keys pressed while sending
    }

    void Send(string name, Cmd cmd)
    {
        Console.Write($"Sending {name} ... ");
        lamp.Send(cmd);
        Console.WriteLine("sent");
    }

    // Console.ReadLine never sees Enter while Ctrl+C is treated as a normal key.
    static string ReadDigits()
    {
        string text = "";
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return text; }
            if (key.Key == ConsoleKey.Escape) { Console.WriteLine(); return ""; }
            if (key.Key == ConsoleKey.Backspace && text != "") { text = text[..^1]; Console.Write("\b \b"); }
            if (char.IsAsciiDigit(key.KeyChar) && text.Length < 3) { text += key.KeyChar; Console.Write(key.KeyChar); }
        }
    }

    void SetTimer()
    {
        Console.Write("Minutes, 0 to 240, then Enter: ");
        if (!int.TryParse(ReadDigits(), out int minutes) || minutes is < 0 or > 240) { Console.WriteLine("Not a number from 0 to 240. Nothing sent."); return; }
        Send(minutes == 0 ? "timer 0, to cancel" : $"timer {minutes} min", Lamp.Timer(minutes));
        Console.WriteLine(minutes == 0 ? $"{DateTime.Now:HH:mm:ss}  If this cancels it, the lamp stays on."
            : $"{DateTime.Now:HH:mm:ss}  If it works, the lamp goes off at about {DateTime.Now.AddMinutes(minutes):HH:mm:ss}.");
    }

    void RangeTest()
    {
        Console.WriteLine("The lamp must be on. Count the changes you see; there should be 20.");
        for (int i = 1; i <= 20; i++)
        {
            bool dim = i % 2 == 1;
            Send($"{i,2} {(dim ? "dim" : "bright")}", dim ? Lamp.White(40, 40) : Lamp.White(255, 255));
            Thread.Sleep(750);
        }
    }
}

// Real captured packets from the ha-ble-adv test suite (MIT, @NicoIIT), the same as in the Android app's tests.
static bool PacketsAreRight()
{
    static string Fan(Cmd cmd, int counter) =>
        Convert.ToHexString(LampProtocol.Encode(cmd, 0xD2135C22, counter, 0x2B53, [0x20, 0x80, 0], 0x0400, 2));
    return Convert.ToHexString(LampProtocol.Encode(new Cmd(0x23), 0x712950E6, 83, 0x2B53, [0x30, 0x82, 0])) == "F0083082367AFD5A553140281A76770F9180FFFCBDC6532BA5A9"
        && Fan(Lamp.Pair, 117) == "F0082080B801E122C6F2D3A76744A49F67F6B678458B532BB91B"
        && Fan(Lamp.White(255, 0), 68) == "F0082080B830E122C6F2D3A7674DA49F6709B612058B532B197B"
        && Fan(Lamp.White(0, 255), 74) == "F0082080B83EE122C6F2D3A7674DA49F67F649C2828B532B1E45";
}
