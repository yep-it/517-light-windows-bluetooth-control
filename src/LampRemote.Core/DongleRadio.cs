namespace LampRemote;

/// <summary>Keeps the adapter open and sends in the background. Opens it again after it was unplugged or the PC slept.</summary>
/// <param name="open">Finds and opens the adapter.</param>
/// <param name="post">Runs something later on the thread that uses the radio.</param>
public sealed class DongleRadio(Func<IUsbDevice> open, Action<Action> post) : ILampRadio, IDisposable
{
    readonly Lock gate = new();
    Dongle? dongle;
    bool disposed;

    public void Send(byte[] packet, int holdMs, Action<RadioResult> done) => Task.Run(() =>
    {
        var result = Broadcast(packet, holdMs);
        post(() => done(result));
    });

    RadioResult Broadcast(byte[] packet, int holdMs)
    {
        lock (gate)
        {
            while (!disposed)
            {
                bool wasOpen = dongle != null;
                try
                {
                    dongle ??= new Dongle(open());
                    dongle.Broadcast(packet, holdMs);
                    return RadioResult.Ok;
                }
                catch (Exception e)
                {
                    dongle?.Dispose();
                    dongle = null;
                    // A connection from before a sleep or replug is dead, so try once more with a new one.
                    // Hearing the same packet twice does no harm: the lamp hears each one many times anyway.
                    if (!wasOpen) return (e as DongleException)?.Result ?? RadioResult.Failed;
                }
            }
            return RadioResult.Failed;
        }
    }

    /// <summary>Waits for the packet being sent.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            dongle?.Dispose();
            dongle = null;
        }
    }
}
