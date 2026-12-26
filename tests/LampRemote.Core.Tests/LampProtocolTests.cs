namespace LampRemote.Tests;

/// <summary>Real captured packets from the ha-ble-adv test suite (MIT, @NicoIIT).</summary>
public class LampProtocolTests
{
    static string Fan(Cmd cmd, int counter) =>
        Convert.ToHexString(LampProtocol.Encode(cmd, 0xD2135C22, counter, 0x2B53, [0x20, 0x80, 0], 0x0400, 2));

    [Fact] public void LampSmartNight() => Assert.Equal("F0083082367AFD5A553140281A76770F9180FFFCBDC6532BA5A9",
        Convert.ToHexString(LampProtocol.Encode(Commands.Night, 0x712950E6, 83, 0x2B53, [0x30, 0x82, 0])));
    [Fact] public void Pair() => Assert.Equal("F0082080B801E122C6F2D3A76744A49F67F6B678458B532BB91B", Fan(Commands.Pair, 117));
    [Fact] public void Cold() => Assert.Equal("F0082080B830E122C6F2D3A7674DA49F6709B612058B532B197B", Fan(Commands.White(255, 0), 68));
    [Fact] public void Warm() => Assert.Equal("F0082080B83EE122C6F2D3A7674DA49F67F649C2828B532B1E45", Fan(Commands.White(0, 255), 74));

    [Fact] public void CounterNeverReaches125()
    {
        int c = 0;
        for (int i = 0; i < 500; i++) { c = LampLogic.NextCounter(c); Assert.InRange(c, 0, 124); }
        Assert.Equal(1, LampLogic.NextCounter(125));
    }

    [Fact] public void WhiteLevels()
    {
        Assert.Equal((0, 255), LampLogic.White(1, 0));
        Assert.Equal((255, 255), LampLogic.White(1, 0.5));
        Assert.Equal((255, 0), LampLogic.White(1, 1));
    }

    /// <summary>76.5 must become 77, as on the phone. Math.Round would give 76.</summary>
    [Fact] public void HalvesGoUp() => Assert.Equal((0, 77), LampLogic.White(0.3, 0));
}
