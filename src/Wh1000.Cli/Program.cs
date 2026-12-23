using Wh1000;

Console.OutputEncoding = System.Text.Encoding.UTF8;
const string Usage = """
    Użycie: wh1000 <komenda> [--verbose]
      status                    bateria, firmware i tryb dźwięku
      anc                       włącz redukcję hałasu
      wind                      włącz redukcję szumu wiatru
      ambient [1-20] [--voice]  włącz dźwięk otoczenia (domyślnie 20)
      off                       wyłącz ANC i dźwięk otoczenia
      eq                        pokaż korektor
      eq <preset>               off, bright, excited, mellow, relaxed, vocal, treble,
                                bass, speech, manual, custom1, custom2
      eq set <CB> <400> <1k> <2.5k> <6.3k> <16k>
                                Clear Bass i pasma, każde od -10 do 10
      dsee [on|off]             pokaż, włącz lub wyłącz DSEE Extreme
      stc [on|off]              pokaż, włącz lub wyłącz Speak-to-Chat
      stc set <auto|high|low> <short|standard|long|never> [--voice]
                                czułość, czas do powrotu muzyki, skupienie na głosie
      poweroff [never|removed]  pokaż lub ustaw automatyczne wyłączanie
      monitor                   pokazuj zmiany na żywo (Ctrl+C kończy)
    """;

var options = args.Where(a => a.StartsWith("--")).ToHashSet();
var words = args.Where(a => !a.StartsWith("--")).ToArray();
var command = words.FirstOrDefault() ?? "status";
var level = 20;

EqualizerPreset preset = default;
int[]? levels = null;

bool ValidEqualizer()
{
    if (words.Length == 1) return true;
    if (words[1] != "set")
        return words.Length == 2 && !int.TryParse(words[1], out _)
            && Enum.TryParse(words[1], true, out preset) && Enum.IsDefined(preset);
    levels = [.. words.Skip(2).Select(w => int.TryParse(w, out var l) ? l : int.MaxValue)];
    return levels.Length == EqualizerState.BandCount + 1
        && levels.All(l => l is >= -EqualizerState.Limit and <= EqualizerState.Limit);
}

SpeakToChatConfig? chatConfig = null;

bool ValidSpeakToChat()
{
    if (words.Length == 4 && words[1] == "set"
        && !int.TryParse(words[2], out _) && Enum.TryParse(words[2], true, out SpeakToChatSensitivity sensitivity)
        && !int.TryParse(words[3], out _) && Enum.TryParse(words[3], true, out SpeakToChatTimeout timeout))
    {
        chatConfig = new(sensitivity, options.Contains("--voice"), timeout);
        return true;
    }
    return !options.Contains("--voice") && (words.Length == 1 || (words.Length == 2 && words[1] is ("on" or "off")));
}

var valid = options.All(o => o == "--verbose" || (o == "--voice" && command is ("ambient" or "stc"))) && command switch
{
    "eq" => ValidEqualizer(),
    "dsee" => words.Length == 1 || (words.Length == 2 && words[1] is ("on" or "off")),
    "stc" => ValidSpeakToChat(),
    "poweroff" => words.Length == 1 || (words.Length == 2 && AutoPowerOffs.All.Any(a => a.Key == words[1])),
    "ambient" => words.Length == 1 || (words.Length == 2 && int.TryParse(words[1], out level) && level is >= 1 and <= 20),
    "status" or "anc" or "wind" or "off" or "monitor" => words.Length == 1,
    _ => false,
};
if (!valid)
{
    Console.Error.WriteLine(Usage);
    return 2;
}

try
{
    Action<string>? log = options.Contains("--verbose") ? m => Console.Error.WriteLine($"  {m}") : null;
    using var headphones = await SonyHeadphones.ConnectAsync(log);

    if (command == "eq")
    {
        if (levels is not null) await headphones.SetEqualizerAsync(levels[0], levels[1..]);
        else if (words.Length == 2) await headphones.SetEqualizerPresetAsync(preset);
        if (words.Length > 1) await Task.Delay(300);

        var equalizer = await headphones.GetEqualizerAsync();
        Console.WriteLine(DescribeEqualizer(equalizer));
        if (levels is not null ? !levels.SequenceEqual([equalizer.ClearBass, .. equalizer.Bands])
            : words.Length == 2 && equalizer.Preset != preset)
            throw new HeadphonesException("Słuchawki nie przyjęły zmiany korektora.");
        return 0;
    }

    if (command == "dsee")
    {
        bool? wanted = words.Length == 2 ? words[1] == "on" : null;
        if (wanted is { } w)
        {
            await headphones.SetDseeAsync(w);
            await Task.Delay(300);
        }
        var actual = await headphones.GetDseeAsync();
        Console.WriteLine(DescribeDsee(actual));
        if ((wanted ?? actual) != actual) throw new HeadphonesException("Słuchawki nie przyjęły zmiany DSEE.");
        return 0;
    }

    if (command == "stc")
    {
        bool? enable = words.Length == 2 ? words[1] == "on" : null;
        if (enable is { } e) await headphones.SetSpeakToChatEnabledAsync(e);
        if (chatConfig is not null) await headphones.SetSpeakToChatConfigAsync(chatConfig);
        if (words.Length > 1) await Task.Delay(300);

        var enabled = await headphones.GetSpeakToChatEnabledAsync();
        var config = await headphones.GetSpeakToChatConfigAsync();
        Console.WriteLine(DescribeSpeakToChat(enabled));
        Console.WriteLine(DescribeSpeakToChatConfig(config));
        if ((enable ?? enabled) != enabled || (chatConfig ?? config) != config)
            throw new HeadphonesException("Słuchawki nie przyjęły zmiany Speak-to-Chat.");
        return 0;
    }

    if (command == "poweroff")
    {
        AutoPowerOff? wanted = words.Length == 2 ? AutoPowerOffs.All.First(a => a.Key == words[1]).Value : null;
        if (wanted is { } w)
        {
            await headphones.SetAutoPowerOffAsync(w);
            await Task.Delay(300);
        }
        var actual = await headphones.GetAutoPowerOffAsync();
        Console.WriteLine(DescribePowerOff(actual));
        if ((wanted ?? actual) != actual) throw new HeadphonesException("Słuchawki nie przyjęły tej wartości.");
        return 0;
    }

    SoundMode? target = command switch
    {
        "anc" => SoundMode.NoiseCancelling,
        "wind" => SoundMode.WindReduction,
        "ambient" => SoundMode.Ambient,
        "off" => SoundMode.Off,
        _ => null,
    };

    if (target is { } mode)
    {
        await headphones.SetSoundAsync(new(mode, options.Contains("--voice"), level));
        // Odczyt z urządzenia, żeby pokazać stan faktyczny, a nie żądany.
        await Task.Delay(300);
        var actual = await headphones.GetSoundAsync();
        Console.WriteLine(Describe(actual));
        if (actual.Mode != mode) throw new HeadphonesException("Słuchawki nie przyjęły zmiany trybu.");
        return 0;
    }

    Console.WriteLine($"{headphones.Name}, firmware {await headphones.GetFirmwareAsync()}");
    Console.WriteLine(DescribeBattery(await headphones.GetBatteryAsync()));
    Console.WriteLine(Describe(await headphones.GetSoundAsync()));

    if (command == "monitor")
    {
        headphones.Received += p =>
        {
            if (SonyHeadphones.ParseSound(p) is { } s) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {Describe(s)}");
            else if (EqualizerState.Parse(p) is { } eq) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {DescribeEqualizer(eq)}");
            else if (SpeakToChatConfig.ParseEnabled(p) is { } on) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {DescribeSpeakToChat(on)}");
            else if (SpeakToChatConfig.Parse(p) is { } config) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {DescribeSpeakToChatConfig(config)}");
            else if (SonyHeadphones.ParseDsee(p) is { } dsee) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {DescribeDsee(dsee)}");
            else if (AutoPowerOffs.Parse(p) is { } off) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {DescribePowerOff(off)}");
            else if (SonyHeadphones.ParseBattery(p) is { } b) Console.WriteLine($"{DateTime.Now:HH:mm:ss} {DescribeBattery(b)}");
        };
        await headphones.Completion;
        Console.WriteLine("Połączenie zakończone.");
    }
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"Błąd: {(options.Contains("--verbose") ? e : e.Message)}");
    return 1;
}

static string DescribeEqualizer(EqualizerState e) =>
    $"Korektor: {EqualizerState.Presets.FirstOrDefault(p => p.Preset == e.Preset).Name ?? $"0x{(byte)e.Preset:X2}"}, "
    + $"Clear Bass {e.ClearBass}, pasma {string.Join(" ", e.Bands)}";

static string DescribeSpeakToChat(bool enabled) => $"Speak-to-Chat: {(enabled ? "włączone" : "wyłączone")}";

static string DescribeSpeakToChatConfig(SpeakToChatConfig c) =>
    $"  czułość: {SpeakToChatConfig.Sensitivities.First(s => s.Value == c.Sensitivity).Name}, "
    + $"powrót muzyki: {SpeakToChatConfig.Timeouts.First(t => t.Value == c.Timeout).Name}, "
    + $"skupienie na głosie: {(c.FocusOnVoice ? "tak" : "nie")}";

static string DescribeDsee(bool enabled) => $"DSEE Extreme: {(enabled ? "włączone" : "wyłączone")}";

static string DescribePowerOff(AutoPowerOff value) =>
    $"Automatyczne wyłączanie: {AutoPowerOffs.All.First(a => a.Value == value).Name}";

static string DescribeBattery(BatteryState b) => $"Bateria: {b.Percent}%{(b.Charging ? ", ładowanie" : "")}";

static string Describe(SoundState s) => "Tryb: " + s.Mode switch
{
    SoundMode.NoiseCancelling => "redukcja hałasu",
    SoundMode.WindReduction => "redukcja szumu wiatru",
    SoundMode.Ambient => $"dźwięk otoczenia, poziom {s.AmbientLevel}{(s.FocusOnVoice ? ", skupienie na głosie" : "")}",
    _ => "wyłączony",
};
