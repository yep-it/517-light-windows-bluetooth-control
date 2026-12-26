namespace LampRemote.Tests;

/// <summary>Behaves the way the owner's lamp did in the tests, and decodes real packets.</summary>
class SimulatedLamp(int mode = 0, bool glow = true) : ILampRadio
{
    public int Mode = mode, Cold, Warm, Clicks;
    public bool Glow = glow, Lit;
    /// <summary>What the lamp's own timer was last set to, or 0.</summary>
    public int Timer;
    /// <summary>How far the backlight moves when the lamp blinks to confirm its timer. Not known for the real one.</summary>
    public int BlinkSteps = 1;
    /// <summary>Fails every packet from this one on.</summary>
    public int FailAfter = int.MaxValue;
    public readonly List<Cmd> Commands = [];
    public readonly List<int> Counters = [];
    Action? pending;

    public void Send(byte[] packet, int holdMs, Action<RadioResult> done)
    {
        Assert.Null(pending); // two packets at once
        var result = Commands.Count >= FailAfter ? RadioResult.AdapterMissing : RadioResult.Ok;
        if (result == RadioResult.Ok) Receive(packet);
        pending = () => done(result);
    }

    /// <summary>Finishes the packet being sent.</summary>
    public bool Tick()
    {
        if (pending is not { } p) return false;
        pending = null;
        p();
        return true;
    }

    public void Tick(int times) { for (int i = 0; i < times; i++) Tick(); }
    public void Finish() { for (int n = 0; Tick(); n++) Assert.True(n < 200, "never stops"); }

    /// <summary>The lamp switches itself off.</summary>
    public void TimerEnds() { Timer = 0; Lit = false; Glow = false; }

    void Receive(byte[] raw)
    {
        Assert.Equal(26, raw.Length);
        Assert.Equal([0xF0, 0x08], raw[..2]);
        int seed = raw[22] | raw[23] << 8;
        Assert.Equal(raw[24] | raw[25] << 8, LampProtocol.Crc16(raw[2..24], seed ^ 0xFFFF));
        var d = Enumerable.Range(0, 18).Select(i => LampProtocol.Box[((raw[22] + i + 9) & 0x1F) + ((raw[3] & 3) << 5)] ^ raw[22] ^ raw[i + 4]).ToArray();
        var cmd = new Cmd(d[9], d[12], d[13], d[14]);
        Commands.Add(cmd);
        Counters.Add(d[1]);
        if (d[1] == 125) return;
        switch (cmd.Code)
        {
            case 0x10: Lit = true; break;
            case 0x11: Lit = false; break;
            case 0x12: if (!Glow) { Glow = true; Mode = (Mode + 1) % 8; Clicks++; } break;
            case 0x13: if (Glow) { Glow = false; Clicks++; } break;
            case 0x41: Timer = cmd.A0 + 256 * cmd.A1; Mode = (Mode + BlinkSteps) % 8; break;
            case 0x21: if (cmd.A0 == 0 && Lit) (Cold, Warm) = (cmd.A1, cmd.A2); break;
        }
    }
}

class FakeMemory(int position = 0, Glow glow = Glow.On) : ILampMemory
{
    public uint Id => 0x12345678;
    public int Counter { get; set; }
    public int Position { get; set; } = position;
    public Glow Glow { get; set; } = glow;
    public DateTimeOffset? TimerEndsAt { get; set; }
    public int TimerMinutes { get; set; }
    public White White { get; set; } = new(100, 50);
    public bool Asking { get; set; }
    public int Wanted { get; set; } = -1;
}

class FakeClock : TimeProvider
{
    public DateTimeOffset Now = new(2026, 12, 25, 18, 0, 0, TimeSpan.Zero);
    public TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    public override DateTimeOffset GetUtcNow() => Now;
    public override TimeZoneInfo LocalTimeZone => Zone;
}
