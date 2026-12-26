using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace LampRemote.Windows;

/// <summary>The microphones that are plugged in and switched on in Windows. Asking takes a moment, so not on the thread of the panel.</summary>
public static class Microphones
{
    public static IReadOnlyList<Microphone> All()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            return [.. devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).Select(Describe)];
        }
        catch (COMException) { return []; }
    }

    /// <summary>The one to listen with, or null if it is not there.</summary>
    /// <param name="chosen">Null for the default of Windows.</param>
    public static Microphone? Find(Microphone? chosen)
    {
        if (chosen == null) return Default();
        var all = All();
        // In another USB socket the same microphone gets another ID.
        return all.FirstOrDefault(m => m.Id == chosen.Id) ?? all.FirstOrDefault(m => m.Name == chosen.Name);
    }

    static Microphone? Default()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console)) return null;
            return Describe(devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console));
        }
        catch (COMException) { return null; }
    }

    static Microphone Describe(MMDevice device) { using (device) return new(device.ID, device.FriendlyName); }
}
