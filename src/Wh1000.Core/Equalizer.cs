namespace Wh1000;

public enum EqualizerPreset : byte
{
    Off = 0x00,
    Bright = 0x10, Excited, Mellow, Relaxed, Vocal, Treble, Bass, Speech,
    Manual = 0xA0, Custom1, Custom2,
}

/// <summary>Clear Bass i pięć pasm (400 Hz, 1, 2,5, 6,3 i 16 kHz), każde od -10 do 10.</summary>
public sealed record EqualizerState(EqualizerPreset Preset, int ClearBass, int[] Bands)
{
    public const int BandCount = 5, Limit = 10;

    public static readonly IReadOnlyList<(EqualizerPreset Preset, string Name)> Presets =
    [
        (EqualizerPreset.Off, "Wyłączony"),
        (EqualizerPreset.Bright, "Jasny"),
        (EqualizerPreset.Excited, "Energetyczny"),
        (EqualizerPreset.Mellow, "Łagodny"),
        (EqualizerPreset.Relaxed, "Spokojny"),
        (EqualizerPreset.Vocal, "Wokal"),
        (EqualizerPreset.Treble, "Wzmocnione wysokie"),
        (EqualizerPreset.Bass, "Wzmocnione basy"),
        (EqualizerPreset.Speech, "Mowa"),
        (EqualizerPreset.Manual, "Ręczny"),
        (EqualizerPreset.Custom1, "Własny 1"),
        (EqualizerPreset.Custom2, "Własny 2"),
    ];

    public static EqualizerState? Parse(byte[] p)
    {
        const int values = BandCount + 1;
        if (p.Length != 4 + values || p[0] is not (0x57 or 0x59) || p[1] != 0x01 || p[3] != values) return null;
        var levels = p[4..].Select(b => b - Limit).ToArray();
        return levels.All(l => Math.Abs(l) <= Limit) ? new((EqualizerPreset)p[2], levels[0], levels[1..]) : null;
    }
}
