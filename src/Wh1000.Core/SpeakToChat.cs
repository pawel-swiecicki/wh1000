namespace Wh1000;

public enum SpeakToChatSensitivity : byte { Auto, High, Low }

/// <summary>Czas ciszy, po którym wraca muzyka.</summary>
public enum SpeakToChatTimeout : byte { Short, Standard, Long, Never }

public sealed record SpeakToChatConfig(
    SpeakToChatSensitivity Sensitivity, bool FocusOnVoice, SpeakToChatTimeout Timeout)
{
    public static readonly IReadOnlyList<(SpeakToChatSensitivity Value, string Name)> Sensitivities =
    [
        (SpeakToChatSensitivity.Auto, "Automatyczna"),
        (SpeakToChatSensitivity.High, "Wysoka"),
        (SpeakToChatSensitivity.Low, "Niska"),
    ];

    public static readonly IReadOnlyList<(SpeakToChatTimeout Value, string Name)> Timeouts =
    [
        (SpeakToChatTimeout.Short, "Krótko (ok. 15 s)"),
        (SpeakToChatTimeout.Standard, "Standardowo (ok. 30 s)"),
        (SpeakToChatTimeout.Long, "Długo (ok. 1 min)"),
        (SpeakToChatTimeout.Never, "Bez automatycznego powrotu"),
    ];

    public static SpeakToChatConfig? Parse(byte[] p) =>
        p.Length == 6 && p[0] is (0xFB or 0xFD) && p[1] == 0x05 && p[3] <= 2 && p[4] <= 1 && p[5] <= 3
            ? new((SpeakToChatSensitivity)p[3], p[4] == 1, (SpeakToChatTimeout)p[5])
            : null;

    // Trzeci bajt: 00 w odpowiedzi na odczyt, 01 w powiadomieniu. Powiadomienie z 02 dotyczy czegoś innego
    // (przychodzi po włączeniu funkcji z wartością 0), więc je pomijamy.
    public static bool? ParseEnabled(byte[] p) =>
        p.Length == 4 && p[0] is (0xF7 or 0xF9) && p[1] == 0x05 && p[2] <= 0x01 && p[3] <= 1 ? p[3] == 1 : null;
}
