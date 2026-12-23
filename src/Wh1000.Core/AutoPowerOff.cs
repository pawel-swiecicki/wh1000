namespace Wh1000;

/// <summary>
/// Wartość to dwa bajty kodu z protokołu. Protokół zna też czasy (5 min do 3 h),
/// ale WH-1000XM4 zamienia je na WhenTakenOff.
/// </summary>
public enum AutoPowerOff : ushort
{
    WhenTakenOff = 0x1000,
    Never = 0x1100,
}

public static class AutoPowerOffs
{
    /// <summary>Key to nazwa używana w wierszu poleceń.</summary>
    public static readonly IReadOnlyList<(AutoPowerOff Value, string Key, string Name)> All =
    [
        (AutoPowerOff.Never, "never", "Nigdy"),
        (AutoPowerOff.WhenTakenOff, "removed", "Po zdjęciu słuchawek"),
    ];

    public static AutoPowerOff? Parse(byte[] p)
    {
        if (p.Length != 5 || p[0] is not (0xF7 or 0xF9) || p[1] != 0x04) return null;
        var value = (AutoPowerOff)(p[3] << 8 | p[4]);
        return Enum.IsDefined(value) ? value : null;
    }
}
