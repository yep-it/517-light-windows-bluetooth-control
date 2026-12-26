namespace LampRemote.Tests;

/// <summary>An adapter that answers like a real one, in USB packets of up to 16 bytes.</summary>
class FakeUsb : IUsbDevice
{
    public readonly List<byte[]> Sent = [];
    public bool Unplugged, Closed;
    public byte StatusCode;
    readonly Queue<byte[]> answers = new();

    public void Control(byte[] data)
    {
        if (Unplugged) throw new DongleException(RadioResult.Failed, "gone");
        Sent.Add(data);
        answers.Enqueue([0x3E, 0x02, 0x01, 0x00]); // something unrelated first
        byte[] answer = [0x0E, 0x04, 0x01, data[0], data[1], StatusCode];
        answers.Enqueue(answer[..4]); // in two parts
        answers.Enqueue(answer[4..]);
    }

    public byte[]? Read(int timeoutMs) => Unplugged ? throw new DongleException(RadioResult.Failed, "gone") : answers.TryDequeue(out var a) ? a : null;
    public void Dispose() => Closed = true;
}

public class DongleTests
{
    static readonly byte[] Payload = [.. Enumerable.Range(1, 26).Select(i => (byte)i)];

    static string Hex(byte[] data) => Convert.ToHexString(data);

    [Fact] public void SendsExactlyTheseCommands()
    {
        var usb = new FakeUsb();
        new Dongle(usb).Broadcast(Payload, 1);
        Assert.Equal(
        [
            "030C00",
            "06200F" + "20002000" + "00" + "00" + "00" + "000000000000" + "07" + "00",
            "082020" + "1F" + "020119" + "1B03" + Hex(Payload),
            "0A200101",
            "0A200100",
        ], usb.Sent.Select(Hex));
    }

    [Fact] public void ARefusedCommandIsAFailure()
    {
        var usb = new FakeUsb { StatusCode = 0x0C };
        Assert.Throws<DongleException>(() => new Dongle(usb));
        Assert.True(usb.Closed);
    }

    static RadioResult Send(DongleRadio radio, System.Collections.Concurrent.BlockingCollection<Action> posted)
    {
        RadioResult? result = null;
        radio.Send(Payload, 1, r => result = r);
        Assert.True(posted.TryTake(out var action, 5000));
        Assert.Null(result); // only when the caller's thread runs it
        action!();
        return result!.Value;
    }

    [Fact] public void KeepsTheAdapterOpenAndClosesItAtTheEnd()
    {
        var opened = new List<FakeUsb>();
        var posted = new System.Collections.Concurrent.BlockingCollection<Action>();
        var radio = new DongleRadio(() => { opened.Add(new()); return opened[^1]; }, posted.Add);
        Assert.Equal(RadioResult.Ok, Send(radio, posted));
        Assert.Equal(RadioResult.Ok, Send(radio, posted));
        Assert.Single(opened);
        radio.Dispose();
        Assert.True(opened[0].Closed);
        Assert.Equal(RadioResult.Failed, Send(radio, posted));
        Assert.Single(opened);
    }

    [Fact] public void ReplugAndSleepAreRepairedWithoutTheUserNoticing()
    {
        var opened = new List<FakeUsb>();
        var posted = new System.Collections.Concurrent.BlockingCollection<Action>();
        using var radio = new DongleRadio(() => { opened.Add(new()); return opened[^1]; }, posted.Add);
        Send(radio, posted);
        opened[0].Unplugged = true;
        Assert.Equal(RadioResult.Ok, Send(radio, posted));
        Assert.Equal(2, opened.Count); Assert.True(opened[0].Closed);
    }

    [Fact] public void TheReasonIsReportedAndTheNextTryWorks()
    {
        RadioResult? problem = RadioResult.AdapterMissing;
        var posted = new System.Collections.Concurrent.BlockingCollection<Action>();
        using var radio = new DongleRadio(() => problem is { } p ? throw new DongleException(p, "") : new FakeUsb(), posted.Add);
        Assert.Equal(RadioResult.AdapterMissing, Send(radio, posted));
        problem = RadioResult.WrongDriver;
        Assert.Equal(RadioResult.WrongDriver, Send(radio, posted));
        problem = null;
        Assert.Equal(RadioResult.Ok, Send(radio, posted));
    }

    [Fact] public void AnUnexpectedErrorIsAlsoAnAnswer()
    {
        var posted = new System.Collections.Concurrent.BlockingCollection<Action>();
        using var radio = new DongleRadio(() => throw new InvalidOperationException(), posted.Add);
        Assert.Equal(RadioResult.Failed, Send(radio, posted));
    }
}
