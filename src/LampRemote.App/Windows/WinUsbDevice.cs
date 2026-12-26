using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace LampRemote.Windows;

/// <summary>The CSR8510 Bluetooth adapter through the WinUSB driver: control transfers out, interrupt pipe in.</summary>
sealed partial class WinUsbDevice : IUsbDevice
{
    const string UsbId = "VID_0A12&PID_0001";
    static readonly Guid UsbDevice = new("A5DCBF10-6530-11D2-901F-00C04FB951ED");
    const uint PipeTransferTimeout = 3;
    const int InterruptPipe = 3;

    readonly SafeFileHandle file;
    readonly IntPtr usb;
    readonly byte eventPipe;
    readonly int packetSize;

    /// <summary>Whether the adapter is plugged in with the right driver. Does not open it.</summary>
    public static RadioResult Check() => Find() switch
    {
        null => RadioResult.AdapterMissing,
        var path => HasWinUsb(path) ? RadioResult.Ok : RadioResult.WrongDriver,
    };

    public static WinUsbDevice Open()
    {
        string path = Find() ?? throw new DongleException(RadioResult.AdapterMissing, "Not plugged in");
        if (!HasWinUsb(path)) throw new DongleException(RadioResult.WrongDriver, "Not the WinUSB driver");
        return new(path);
    }

    static string? Find()
    {
        Guid guid = UsbDevice;
        if (CM_Get_Device_Interface_List_Size(out uint length, ref guid, null, 0) != 0 || length < 2) return null;
        var buffer = new char[length];
        if (CM_Get_Device_Interface_List(ref guid, null, buffer, length, 0) != 0) return null;
        return new string(buffer).Split('\0').FirstOrDefault(p => p.Contains(UsbId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>\\?\usb#vid_0a12&amp;pid_0001#instance#{guid} is described in the registry under Enum\USB\VID_...\instance.</summary>
    static bool HasWinUsb(string path)
    {
        string[] parts = path.Split('#');
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\USB\{parts[1]}\{parts[2]}");
        return "WINUSB".Equals(key?.GetValue("Service") as string, StringComparison.OrdinalIgnoreCase);
    }

    WinUsbDevice(string path)
    {
        const uint readWrite = 0xC0000000, shareReadWrite = 3, openExisting = 3, overlapped = 0x40000000;
        file = CreateFile(path, readWrite, shareReadWrite, IntPtr.Zero, openExisting, overlapped, IntPtr.Zero);
        if (file.IsInvalid) throw Error("Cannot open the adapter");
        if (!WinUsb_Initialize(file, out usb))
        {
            var error = Error("WinUSB does not start");
            file.Dispose();
            throw error;
        }
        for (byte i = 0; WinUsb_QueryPipe(usb, 0, i, out PipeInfo pipe); i++)
        {
            if (pipe.Type != InterruptPipe || (pipe.Id & 0x80) == 0) continue;
            eventPipe = pipe.Id;
            packetSize = pipe.MaximumPacketSize;
        }
        if (eventPipe == 0)
        {
            Dispose();
            throw new DongleException(RadioResult.Failed, "No event pipe");
        }
    }

    /// <summary>Sends a Bluetooth command: a class request to the device.</summary>
    public void Control(byte[] data)
    {
        var setup = new SetupPacket { RequestType = 0x20, Length = (ushort)data.Length };
        if (!WinUsb_ControlTransfer(usb, setup, data, (uint)data.Length, out _, IntPtr.Zero)) throw Error("Command not taken");
    }

    /// <summary>One USB packet from the adapter, or null if none came in time.</summary>
    public byte[]? Read(int timeoutMs)
    {
        uint timeout = (uint)timeoutMs;
        if (!WinUsb_SetPipePolicy(usb, eventPipe, PipeTransferTimeout, 4, ref timeout)) throw Error("No time limit");
        var buffer = new byte[packetSize];
        if (WinUsb_ReadPipe(usb, eventPipe, buffer, (uint)buffer.Length, out uint read, IntPtr.Zero)) return buffer[..(int)read];
        const int timedOut = 121;
        return Marshal.GetLastPInvokeError() == timedOut ? null : throw Error("Cannot read");
    }

    public void Dispose()
    {
        WinUsb_Free(usb);
        file.Dispose();
    }

    static DongleException Error(string what)
    {
        const int accessDenied = 5, sharingViolation = 32;
        int code = Marshal.GetLastPInvokeError();
        return new(code is accessDenied or sharingViolation ? RadioResult.InUse : RadioResult.Failed, $"{what}: {new Win32Exception(code).Message}");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PipeInfo { public int Type; public byte Id; public ushort MaximumPacketSize; public byte Interval; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct SetupPacket { public byte RequestType, Request; public ushort Value, Index, Length; }

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_Interface_List_Size(out uint length, ref Guid guid, string? device, uint flags);
    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_Interface_List(ref Guid guid, string? device, [Out] char[] buffer, uint length, uint flags);
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [LibraryImport("winusb.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinUsb_Initialize(SafeFileHandle file, out IntPtr usb);
    [LibraryImport("winusb.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinUsb_Free(IntPtr usb);
    [LibraryImport("winusb.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinUsb_QueryPipe(IntPtr usb, byte setting, byte index, out PipeInfo pipe);
    [LibraryImport("winusb.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinUsb_SetPipePolicy(IntPtr usb, byte pipe, uint policy, uint length, ref uint value);
    [LibraryImport("winusb.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinUsb_ControlTransfer(IntPtr usb, SetupPacket setup, byte[] data, uint length, out uint sent, IntPtr overlapped);
    [LibraryImport("winusb.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WinUsb_ReadPipe(IntPtr usb, byte pipe, [Out] byte[] buffer, uint length, out uint read, IntPtr overlapped);
}
