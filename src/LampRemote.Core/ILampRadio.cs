namespace LampRemote;

public enum RadioResult { Ok, AdapterMissing, WrongDriver, InUse, Failed }

public interface ILampRadio
{
    /// <summary>Broadcasts the packet for this time, then calls <paramref name="done"/> later on the same thread.</summary>
    void Send(byte[] packet, int holdMs, Action<RadioResult> done);
}
