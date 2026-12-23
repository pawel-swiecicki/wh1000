using System.Windows.Threading;

namespace Wh1000.Tray;

/// <summary>Utrzymuje połączenie i stan słuchawek. Używać wyłącznie z wątku interfejsu.</summary>
sealed class HeadphonesController(Dispatcher dispatcher) : IDisposable
{
    static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    static readonly TimeSpan BatteryInterval = TimeSpan.FromMinutes(5);

    readonly CancellationTokenSource _stop = new();
    readonly Settings _settings = Settings.Load();
    SonyHeadphones? _headphones;

    public bool IsConnected => _headphones is not null && Sound is not null;
    public bool Paused { get; private set; }
    public BatteryState? Battery { get; private set; }
    public SoundState? Sound { get; private set; }
    public EqualizerState? Equalizer { get; private set; }
    public bool? Dsee { get; private set; }
    public bool? SpeakToChat { get; private set; }
    public SpeakToChatConfig? SpeakToChatConfig { get; private set; }
    public AutoPowerOff? AutoPowerOff { get; private set; }
    public string Status { get; private set; } = "Łączenie…";
    public string? Error { get; private set; }

    // Słuchawki poza trybem otoczenia zgłaszają poziom 0, więc ostatni wybór pamiętamy sami.
    public int AmbientLevel => _settings.AmbientLevel;
    public bool FocusOnVoice => _settings.FocusOnVoice;

    public event Action? Changed;

    public void Start() => _ = RunAsync();

    public void SetPaused(bool paused)
    {
        Paused = paused;
        Status = paused ? "Połączenie wstrzymane" : "Łączenie…";
        if (paused) _headphones?.Dispose();
        Changed?.Invoke();
    }

    public Task SetAmbientAsync(int level, bool focusOnVoice)
    {
        _settings.AmbientLevel = level;
        _settings.FocusOnVoice = focusOnVoice;
        _settings.Save();
        return SetModeAsync(SoundMode.Ambient);
    }

    public Task SetModeAsync(SoundMode mode) => ExecuteAsync("Nie udało się zmienić trybu", async headphones =>
    {
        await headphones.SetSoundAsync(new(mode, mode == SoundMode.Ambient && FocusOnVoice, AmbientLevel));
        await Task.Delay(300);
        ApplySound(await headphones.GetSoundAsync());
    });

    public Task SetEqualizerPresetAsync(EqualizerPreset preset) =>
        ChangeEqualizerAsync(headphones => headphones.SetEqualizerPresetAsync(preset));

    public Task SetEqualizerAsync(int clearBass, int[] bands) =>
        ChangeEqualizerAsync(headphones => headphones.SetEqualizerAsync(clearBass, bands));

    Task ChangeEqualizerAsync(Func<SonyHeadphones, Task> change) =>
        ExecuteAsync("Nie udało się zmienić korektora", async headphones =>
        {
            await change(headphones);
            await Task.Delay(300);
            Equalizer = await headphones.GetEqualizerAsync();
        });

    public Task SetDseeAsync(bool enabled) =>
        ExecuteAsync("Nie udało się zmienić DSEE", async headphones =>
        {
            await headphones.SetDseeAsync(enabled);
            await Task.Delay(300);
            Dsee = await headphones.GetDseeAsync();
            ThrowIfRejected(Dsee == enabled);
        });

    public Task SetSpeakToChatAsync(bool enabled) =>
        ExecuteAsync("Nie udało się zmienić Speak-to-Chat", async headphones =>
        {
            await headphones.SetSpeakToChatEnabledAsync(enabled);
            await Task.Delay(300);
            SpeakToChat = await headphones.GetSpeakToChatEnabledAsync();
            ThrowIfRejected(SpeakToChat == enabled);
        });

    public Task SetSpeakToChatConfigAsync(SpeakToChatConfig config) =>
        ExecuteAsync("Nie udało się zmienić Speak-to-Chat", async headphones =>
        {
            await headphones.SetSpeakToChatConfigAsync(config);
            await Task.Delay(300);
            SpeakToChatConfig = await headphones.GetSpeakToChatConfigAsync();
            ThrowIfRejected(SpeakToChatConfig == config);
        });

    public Task SetAutoPowerOffAsync(AutoPowerOff value) =>
        ExecuteAsync("Nie udało się zmienić automatycznego wyłączania", async headphones =>
        {
            await headphones.SetAutoPowerOffAsync(value);
            await Task.Delay(300);
            AutoPowerOff = await headphones.GetAutoPowerOffAsync();
            ThrowIfRejected(AutoPowerOff == value);
        });

    static void ThrowIfRejected(bool accepted)
    {
        if (!accepted) throw new HeadphonesException("słuchawki odrzuciły tę wartość.");
    }

    async Task ExecuteAsync(string failure, Func<SonyHeadphones, Task> action)
    {
        if (_headphones is not { } headphones || !IsConnected) return;
        Error = null;
        try { await action(headphones); }
        catch (Exception e)
        {
            if (_headphones == headphones) Error = $"{failure}: {e.Message}";
        }
        Changed?.Invoke();
    }

    async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            if (!Paused)
            {
                try { await RunConnectionAsync(); }
                catch (Exception e) { Status = e.Message; }
                _headphones = null;
                Battery = null;
                Sound = null;
                Equalizer = null;
                Dsee = null;
                SpeakToChat = null;
                SpeakToChatConfig = null;
                AutoPowerOff = null;
                Error = null;
                if (Paused) Status = "Połączenie wstrzymane";
                Changed?.Invoke();
            }
            try { await Task.Delay(RetryDelay, _stop.Token); }
            catch (OperationCanceledException) { }
        }
    }

    async Task RunConnectionAsync()
    {
        using var headphones = await SonyHeadphones.ConnectAsync(onlyIfConnected: true);
        if (Paused || _stop.IsCancellationRequested) return;
        _headphones = headphones;
        headphones.Received += p => dispatcher.BeginInvoke(() =>
        {
            if (_headphones != headphones) return;
            if (SonyHeadphones.ParseSound(p) is { } sound) ApplySound(sound);
            else if (EqualizerState.Parse(p) is { } equalizer) Equalizer = equalizer;
            else if (Wh1000.SpeakToChatConfig.ParseEnabled(p) is { } enabled) SpeakToChat = enabled;
            else if (Wh1000.SpeakToChatConfig.Parse(p) is { } config) SpeakToChatConfig = config;
            else if (SonyHeadphones.ParseDsee(p) is { } dsee) Dsee = dsee;
            else if (AutoPowerOffs.Parse(p) is { } powerOff) AutoPowerOff = powerOff;
            else if (SonyHeadphones.ParseBattery(p) is { } battery) Battery = battery;
            else return;
            Changed?.Invoke();
        });

        Battery = await headphones.GetBatteryAsync();
        ApplySound(await headphones.GetSoundAsync());
        // Brak odpowiedzi na jedno z ustawień nie może blokować reszty sterowania.
        await TryReadAsync(async () => Equalizer = await headphones.GetEqualizerAsync());
        await TryReadAsync(async () => Dsee = await headphones.GetDseeAsync());
        await TryReadAsync(async () => SpeakToChat = await headphones.GetSpeakToChatEnabledAsync());
        await TryReadAsync(async () => SpeakToChatConfig = await headphones.GetSpeakToChatConfigAsync());
        await TryReadAsync(async () => AutoPowerOff = await headphones.GetAutoPowerOffAsync());
        Status = "Połączono";
        Changed?.Invoke();

        while (await Task.WhenAny(headphones.Completion, Task.Delay(BatteryInterval, _stop.Token)) != headphones.Completion
               && !_stop.IsCancellationRequested)
        {
            Battery = await headphones.GetBatteryAsync();
            Changed?.Invoke();
        }
        Status = "Rozłączono";
    }

    static async Task TryReadAsync(Func<Task> read)
    {
        try { await read(); }
        catch (HeadphonesException) { }
    }

    void ApplySound(SoundState sound)
    {
        Sound = sound;
        if (sound.Mode != SoundMode.Ambient || sound.AmbientLevel < 1) return;
        if (sound.AmbientLevel == AmbientLevel && sound.FocusOnVoice == FocusOnVoice) return;
        _settings.AmbientLevel = sound.AmbientLevel;
        _settings.FocusOnVoice = sound.FocusOnVoice;
        _settings.Save();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _headphones?.Dispose();
    }
}
