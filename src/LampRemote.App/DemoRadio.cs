using System.Windows.Threading;

namespace LampRemote;

/// <summary>For trying the screens without an adapter or lamp: 517LightControl.exe --demo. Sends nothing.</summary>
sealed class DemoRadio : ILampRadio
{
    public void Send(byte[] packet, int holdMs, Action<RadioResult> done)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(holdMs) };
        timer.Tick += (_, _) => { timer.Stop(); done(RadioResult.Ok); };
        timer.Start();
    }
}
