using System.Diagnostics;

namespace LampRemote;

/// <summary>The adapter cannot be used.</summary>
public sealed class DongleException(RadioResult result, string message) : Exception(message)
{
    public RadioResult Result => result;
}

/// <summary>The USB side of a Bluetooth adapter. Problems are thrown as <see cref="DongleException"/>.</summary>
public interface IUsbDevice : IDisposable
{
    /// <summary>Sends one Bluetooth command.</summary>
    void Control(byte[] data);
    /// <summary>One USB packet from the adapter, or null if none came in time.</summary>
    byte[]? Read(int timeoutMs);
}

/// <summary>Talks to the adapter directly, in Bluetooth HCI commands, because Windows Bluetooth refuses to send the lamp's packets.</summary>
public sealed class Dongle : IDisposable
{
    const int Reset = 0x0C03, SetAdvParameters = 0x2006, SetAdvData = 0x2008, SetAdvEnable = 0x200A;
    const int AnswerMs = 2000;

    readonly IUsbDevice usb;

    /// <summary>Takes over the device and also closes it if this fails.</summary>
    public Dongle(IUsbDevice usb)
    {
        this.usb = usb;
        try { Command(Reset); }
        catch { usb.Dispose(); throw; }
    }

    /// <summary>Broadcasts the 26 bytes about every 20 ms for the given time.</summary>
    public void Broadcast(byte[] payload, int holdMs)
    {
        const byte interval = 0x20; // times 0.625 ms: 20 ms, the shortest allowed
        // Interval from and to, connectable type, own and peer address, all three channels, no filter.
        Command(SetAdvParameters, interval, 0, interval, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x07, 0);
        // Flags, then the bytes as a "complete list of 16-bit service UUIDs", which is where the lamp reads them.
        byte[] data = [0x02, 0x01, 0x19, (byte)(payload.Length + 1), 0x03, .. payload];
        Command(SetAdvData, [(byte)data.Length, .. data]);
        Command(SetAdvEnable, 1);
        try { Thread.Sleep(holdMs); }
        finally { Command(SetAdvEnable, 0); }
    }

    /// <summary>Returns only if the adapter accepted the command.</summary>
    void Command(int code, params byte[] parameters)
    {
        usb.Control([(byte)code, (byte)(code >> 8), (byte)parameters.Length, .. parameters]);
        var time = Stopwatch.StartNew();
        while (time.ElapsedMilliseconds < AnswerMs)
        {
            if (ReadEvent() is not { Length: >= 6 } e) continue;
            const byte complete = 0x0E, status = 0x0F;
            if (e[0] == complete && (e[3] | e[4] << 8) == code) { Check(code, e[5]); return; }
            if (e[0] == status && (e[4] | e[5] << 8) == code) Check(code, e[2]);
        }
        throw new DongleException(RadioResult.Failed, $"No answer to command 0x{code:X4}");
    }

    static void Check(int code, byte status)
    {
        if (status != 0) throw new DongleException(RadioResult.Failed, $"Command 0x{code:X4} refused with status 0x{status:X2}");
    }

    /// <summary>An event may arrive in several USB packets. Its second byte gives the length.</summary>
    byte[]? ReadEvent()
    {
        var data = new List<byte>();
        while (data.Count < 2 || data.Count < data[1] + 2)
        {
            if (usb.Read(250) is not { } part) return null;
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
