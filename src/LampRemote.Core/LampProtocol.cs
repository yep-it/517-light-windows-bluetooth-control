using System.Security.Cryptography;

namespace LampRemote;

public readonly record struct Cmd(int Code, int A0 = 0, int A1 = 0, int A2 = 0);

/// <summary>Every command confirmed on the real lamp.</summary>
public static class Commands
{
    public static readonly Cmd Pair = new(0x28);
    public static readonly Cmd LampOn = new(0x10);
    public static readonly Cmd LampOff = new(0x11);
    public static readonly Cmd GlowOn = new(0x12);
    public static readonly Cmd GlowOff = new(0x13);
    public static readonly Cmd Night = new(0x23);
    public static readonly Cmd Brighter = new(0x21, A0: 0x14);
    public static readonly Cmd Dimmer = new(0x21, A0: 0x28);
    public static readonly Cmd Colder = new(0x21, A0: 0x18);
    public static readonly Cmd Warmer = new(0x21, A0: 0x24);
    public static Cmd White(int cold, int warm) => new(0x21, A1: cold, A2: warm);
    /// <summary>
    /// The lamp counts down by itself and then goes off. It blinks when this is set, which may move the backlight.
    /// Going off was confirmed on the real lamp with 2 minutes. That 0 cancels it is an assumption.
    /// </summary>
    public static Cmd Timer(int minutes) => new(TimerCode, A0: minutes % 256, A1: minutes / 256);
    internal const int TimerCode = 0x41;
}

/// <summary>
/// LampSmart Pro v3 packets, translated from LampProtocol.kt of the Android app.
/// Ported from ha-ble-adv, https://github.com/NicoIIT/ha-ble-adv
/// MIT License, Copyright (c) 2019 - 2025 @NicoIIT
/// </summary>
public static class LampProtocol
{
    public const int SeedMax = 0xFFF5;
    static readonly byte[] DefaultPrefix = [0x30, 0x80, 0x00];

    internal static readonly byte[] Box =
    [
        0xB7, 0xFD, 0x93, 0x26, 0x36, 0x3F, 0xF7, 0xCC, 0x34, 0xA5, 0xE5, 0xF1, 0x71, 0xD8, 0x31, 0x15,
        0x04, 0xC7, 0x23, 0xC3, 0x18, 0x96, 0x05, 0x9A, 0x07, 0x12, 0x80, 0xE2, 0xEB, 0x27, 0xB2, 0x75,
        0xD0, 0xEF, 0xAA, 0xFB, 0x43, 0x4D, 0x33, 0x85, 0x45, 0xF9, 0x02, 0x7F, 0x50, 0x3C, 0x9F, 0xA8,
        0x51, 0xA3, 0x40, 0x8F, 0x92, 0x9D, 0x38, 0xF5, 0xBC, 0xB6, 0xDA, 0x21, 0x10, 0xFF, 0xF3, 0xD2,
        0xE0, 0x32, 0x3A, 0x0A, 0x49, 0x06, 0x24, 0x5C, 0xC2, 0xD3, 0xAC, 0x62, 0x91, 0x95, 0xE4, 0x79,
        0xE7, 0xC8, 0x37, 0x6D, 0x8D, 0xD5, 0x4E, 0xA9, 0x6C, 0x56, 0xF4, 0xEA, 0x65, 0x7A, 0xAE, 0x08,
        0xE1, 0xF8, 0x98, 0x11, 0x69, 0xD9, 0x8E, 0x94, 0x9B, 0x1E, 0x87, 0xE9, 0xCE, 0x55, 0x28, 0xDF,
        0x8C, 0xA1, 0x89, 0x0D, 0xBF, 0xE6, 0x42, 0x68, 0x41, 0x99, 0x2D, 0x0F, 0xB0, 0x54, 0xBB, 0x16,
    ];
    static readonly byte[] KeyTail = [0x0D, 0xBF, 0xE6, 0x42, 0x68, 0x41, 0x99, 0x2D, 0x0F, 0xB0, 0x54, 0xBB, 0x16];

    /// <summary>The 26 payload bytes. Prefix, deviceType and index differ from the defaults only in tests.</summary>
    public static byte[] Encode(Cmd cmd, uint id, int counter, int seed, byte[]? prefix = null, int deviceType = 0x0100, int index = 0)
    {
        prefix ??= DefaultPrefix;
        byte[] head =
        [
            .. prefix, (byte)counter, (byte)deviceType, (byte)(deviceType >> 8),
            (byte)id, (byte)(id >> 8), (byte)(id >> 16), (byte)(id >> 24),
            (byte)index, (byte)cmd.Code, 0, 0, (byte)cmd.A0, (byte)cmd.A1, (byte)cmd.A2,
        ];
        int sign = Sign(head[1..17], counter, seed);
        byte[] clear = [.. head, (byte)sign, (byte)(sign >> 8), 0];
        byte seed8 = (byte)seed;
        int salt = (prefix[1] & 0x3) << 5;
        var hidden = new byte[clear.Length - 2];
        for (int i = 0; i < hidden.Length; i++) hidden[i] = (byte)(Box[((seed8 + i + 9) & 0x1F) + salt] ^ seed8 ^ clear[i + 2]);
        byte[] body = [clear[0], clear[1], .. hidden, seed8, (byte)(seed >> 8)];
        int crc = Crc16(body, seed ^ 0xFFFF);
        return [0xF0, 0x08, .. body, (byte)crc, (byte)(crc >> 8)];
    }

    static int Sign(byte[] block, int counter, int seed)
    {
        using var aes = Aes.Create();
        aes.Key = [(byte)seed, (byte)(seed >> 8), (byte)counter, .. KeyTail];
        byte[] result = aes.EncryptEcb(block, PaddingMode.None);
        int sign = result[0] | result[1] << 8;
        return sign == 0 ? 0xFFFF : sign;
    }

    /// <summary>CRC16-CCITT, polynomial 0x1021.</summary>
    internal static int Crc16(byte[] data, int seed)
    {
        int crc = seed & 0xFFFF;
        foreach (byte b in data)
        {
            crc ^= b << 8;
            for (int i = 0; i < 8; i++) crc = ((crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1) & 0xFFFF;
        }
        return crc;
    }
}
