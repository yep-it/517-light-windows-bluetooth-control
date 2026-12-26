using System.Diagnostics;
using Microsoft.Win32;

/// <summary>Talks to the CSR8510 adapter directly, in Bluetooth HCI commands, without Windows Bluetooth.</summary>
sealed class Dongle : IDisposable
{
    const string UsbId = "VID_0A12&PID_0001";
    const int Reset = 0x0C03, ReadVersion = 0x1001, SetAdvParameters = 0x2006, SetAdvData = 0x2008, SetAdvEnable = 0x200A, ReadLeStates = 0x201C;

    readonly WinUsbDevice usb;

    /// <summary>The flags byte in front of the lamp's data. Can be changed in case the lamp is picky about it.</summary>
    public byte Flags { get; set; } = 0x19;

    public Dongle()
    {
        string[] paths = WinUsbDevice.Find(UsbId);
        if (paths.Length == 0) throw new DongleException("The Bluetooth adapter is not plugged in.");
        if (paths.Length > 1) throw new DongleException("More than one such adapter is plugged in. Leave only one.");
        string driver = DriverOf(paths[0]);
        if (!driver.Equals("WINUSB", StringComparison.OrdinalIgnoreCase))
            throw new DongleException($"The adapter still uses the driver \"{driver}\", not WinUSB. Change it with Zadig first.");
        usb = new WinUsbDevice(paths[0]);
        try { Command(Reset); }
        catch { usb.Dispose(); throw; }
    }

    /// <summary>\\?\usb#vid_0a12&amp;pid_0001#instance#{guid} is described in the registry under Enum\USB\VID_...\instance.</summary>
    static string DriverOf(string path)
    {
        string[] parts = path.Split('#');
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\USB\{parts[1]}\{parts[2]}");
        return key?.GetValue("Service") as string ?? "none";
    }

    /// <summary>What the adapter says about itself. Sends nothing over the air.</summary>
    public string Describe()
    {
        byte[] v = Command(ReadVersion);
        byte[] states = Command(ReadLeStates);
        return $"Bluetooth version code {v[1]} (6 means 4.0), revision 0x{v[2] | v[3] << 8:X4}, maker {v[5] | v[6] << 8} (10 means CSR)\n" +
               $"Can broadcast the way the lamp needs: {((states[1] & 0x02) != 0 ? "yes" : "NO")} (states {Convert.ToHexString(states[1..])})";
    }

    /// <summary>Broadcasts the 26 bytes about every 20 ms for the given time.</summary>
    public void Broadcast(byte[] payload, int holdMs)
    {
        const byte interval = 0x20; // times 0.625 ms: 20 ms, the shortest allowed
        // Interval from and to, connectable type, own and peer address, all three channels, no filter.
        Command(SetAdvParameters, interval, 0, interval, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x07, 0);
        byte[] data = [0x02, 0x01, Flags, (byte)(payload.Length + 1), 0x03, .. payload];
        Command(SetAdvData, [(byte)data.Length, .. data]);
        Command(SetAdvEnable, 1);
        try { Thread.Sleep(holdMs); }
        finally { Command(SetAdvEnable, 0); }
    }

    /// <summary>Sends one command and returns its answer, starting with the status byte, which is always 0 here.</summary>
    byte[] Command(int code, params byte[] parameters)
    {
        usb.Control([(byte)code, (byte)(code >> 8), (byte)parameters.Length, .. parameters]);
        var time = Stopwatch.StartNew();
        while (time.ElapsedMilliseconds < 2000)
        {
            byte[]? e = ReadEvent();
            if (e == null) continue;
            const byte complete = 0x0E, status = 0x0F;
            if (e[0] == complete && e.Length >= 6 && (e[3] | e[4] << 8) == code) return Check(code, e[5]) ?? e[5..];
            if (e[0] == status && e.Length >= 6 && (e[4] | e[5] << 8) == code) Check(code, e[2]);
        }
        throw new DongleException($"The adapter did not answer command 0x{code:X4}.");
    }

    static byte[]? Check(int code, byte status) =>
        status == 0 ? null : throw new DongleException($"The adapter refused command 0x{code:X4} with status 0x{status:X2}.");

    /// <summary>An event may arrive in several USB packets. Its second byte gives the length.</summary>
    byte[]? ReadEvent()
    {
        var data = new List<byte>();
        while (data.Count < 2 || data.Count < data[1] + 2)
        {
            byte[]? part = usb.Read(250);
            if (part == null) return null;
            data.AddRange(part);
        }
        return [.. data];
    }

    public void Dispose()
    {
        try { Command(Reset); } catch (DongleException) { } // unplugged
        usb.Dispose();
    }
}
