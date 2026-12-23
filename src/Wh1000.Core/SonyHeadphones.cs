using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;

namespace Wh1000;

public enum SoundMode { Off, NoiseCancelling, WindReduction, Ambient }

public record SoundState(SoundMode Mode, bool FocusOnVoice, int AmbientLevel);
public record BatteryState(int Percent, bool Charging);

public sealed class HeadphonesException(string message) : Exception(message);

/// <summary>Kanał sterowania Sony w wersji 1 (WH-1000XM4).</summary>
public sealed class SonyHeadphones : IDisposable
{
    static readonly Guid ServiceId = new("96CC203E-5068-46AD-B32D-E316F5E069BA");
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    const int Attempts = 3;

    readonly BluetoothDevice _device;
    readonly RfcommDeviceService _service;
    readonly StreamSocket _socket;
    readonly Stream _input, _output;
    readonly Action<string>? _log;
    readonly SemaphoreSlim _commandLock = new(1, 1), _writeLock = new(1, 1);
    readonly Lock _stateLock = new();

    TaskCompletionSource<byte>? _ack;
    (Func<byte[], bool> Match, TaskCompletionSource<byte[]> Result)? _reply;
    byte _sequence;
    int _lastReceivedSequence = -1;

    public string Name => _device.Name;
    public Task Completion { get; }
    public event Action<byte[]>? Received;

    SonyHeadphones(BluetoothDevice device, RfcommDeviceService service, StreamSocket socket, Action<string>? log)
    {
        (_device, _service, _socket, _log) = (device, service, socket, log);
        _input = socket.InputStream.AsStreamForRead(0);
        _output = socket.OutputStream.AsStreamForWrite(0);
        Completion = Task.Run(ReadLoopAsync);
    }

    /// <param name="onlyIfConnected">
    /// Nie wywołuje słuchawek przez radio, jeśli nie są już połączone z komputerem (np. dla dźwięku).
    /// </param>
    public static async Task<SonyHeadphones> ConnectAsync(Action<string>? log = null, bool onlyIfConnected = false)
    {
        var paired = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));
        string? lastError = null;
        foreach (var info in paired)
        {
            if (!info.Name.Contains("WH-1000XM4", StringComparison.OrdinalIgnoreCase)) continue;
            BluetoothDevice? device;
            try { device = await BluetoothDevice.FromIdAsync(info.Id); }
            catch (ArgumentException e)
            {
                // Windows zgłasza to, gdy kanał sterowania trzyma inny proces na tym komputerze.
                log?.Invoke($"FromIdAsync: {e.Message}");
                lastError = "Nie można otworzyć słuchawek. Prawdopodobnie steruje nimi inny program na tym komputerze.";
                continue;
            }
            if (device is null) continue;
            if (onlyIfConnected && device.ConnectionStatus != BluetoothConnectionStatus.Connected)
            {
                lastError = "Słuchawki nie są połączone z tym komputerem.";
                device.Dispose();
                continue;
            }

            var found = await device.GetRfcommServicesForIdAsync(
                RfcommServiceId.FromUuid(ServiceId), BluetoothCacheMode.Uncached);
            if (found.Services.Count == 0)
            {
                lastError = $"{info.Name}: brak kanału sterowania ({found.Error}). Czy słuchawki są włączone i w zasięgu?";
                device.Dispose();
                continue;
            }

            var service = found.Services[0];
            var socket = new StreamSocket();
            SonyHeadphones headphones;
            try
            {
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                    SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication)
                    .AsTask(new CancellationTokenSource(TimeSpan.FromSeconds(15)).Token);
                headphones = new SonyHeadphones(device, service, socket, log);
            }
            catch (Exception e)
            {
                lastError = $"{info.Name}: nie udało się połączyć: {e.Message} Kanał może zajmować aplikacja Sony w telefonie.";
                socket.Dispose();
                service.Dispose();
                device.Dispose();
                continue;
            }

            try
            {
                await headphones.RequestAsync([0x00, 0x00], p => p[0] == 0x01);
                return headphones;
            }
            catch
            {
                headphones.Dispose();
                throw;
            }
        }
        throw new HeadphonesException(lastError ?? "Nie znaleziono sparowanych słuchawek WH-1000XM4.");
    }

    public async Task<string> GetFirmwareAsync()
    {
        var p = await RequestAsync([0x04, 0x02], p => p.Length >= 3 && p[0] == 0x05 && p[1] == 0x02);
        return System.Text.Encoding.ASCII.GetString(p, 3, Math.Min(p[2], p.Length - 3));
    }

    public async Task<BatteryState> GetBatteryAsync() =>
        ParseBattery(await RequestAsync([0x10, 0x00], p => p[0] == 0x11 && ParseBattery(p) is not null))!;

    public async Task<SoundState> GetSoundAsync() =>
        ParseSound(await RequestAsync([0x66, 0x02], p => p[0] == 0x67 && ParseSound(p) is not null))!;

    public Task SetSoundAsync(SoundState s)
    {
        byte mode = s.Mode switch
        {
            SoundMode.NoiseCancelling => 0x02,
            SoundMode.WindReduction => 0x01,
            _ => 0x00,
        };
        var level = s.Mode is SoundMode.Ambient or SoundMode.Off ? (byte)s.AmbientLevel : (byte)0;
        return SendAsync([0x68, 0x02, s.Mode == SoundMode.Off ? (byte)0x00 : (byte)0x11, 0x02,
            mode, 0x01, s.FocusOnVoice ? (byte)1 : (byte)0, level]);
    }

    public async Task<EqualizerState> GetEqualizerAsync() =>
        EqualizerState.Parse(await RequestAsync([0x56, 0x01], p => p[0] == 0x57 && EqualizerState.Parse(p) is not null))!;

    public Task SetEqualizerPresetAsync(EqualizerPreset preset) => SendAsync([0x58, 0x01, (byte)preset, 0x00]);

    /// <summary>Zmienia pasma. Preset FF: o miejscu zapisu decydują słuchawki; kod konkretnego presetu ignorują.</summary>
    public Task SetEqualizerAsync(int clearBass, int[] bands)
    {
        int[] levels = [clearBass, .. bands];
        if (levels.Length != EqualizerState.BandCount + 1 || levels.Any(l => Math.Abs(l) > EqualizerState.Limit))
            throw new ArgumentOutOfRangeException(nameof(bands));
        return SendAsync([0x58, 0x01, 0xFF, (byte)levels.Length,
            .. levels.Select(l => (byte)(l + EqualizerState.Limit))]);
    }

    public async Task<bool> GetSpeakToChatEnabledAsync() =>
        SpeakToChatConfig.ParseEnabled(await RequestAsync([0xF6, 0x05],
            p => p[0] == 0xF7 && SpeakToChatConfig.ParseEnabled(p) is not null))!.Value;

    public Task SetSpeakToChatEnabledAsync(bool enabled) =>
        SendAsync([0xF8, 0x05, 0x01, enabled ? (byte)1 : (byte)0]);

    public async Task<SpeakToChatConfig> GetSpeakToChatConfigAsync() =>
        SpeakToChatConfig.Parse(await RequestAsync([0xFA, 0x05],
            p => p[0] == 0xFB && SpeakToChatConfig.Parse(p) is not null))!;

    public Task SetSpeakToChatConfigAsync(SpeakToChatConfig c) =>
        SendAsync([0xFC, 0x05, 0x00, (byte)c.Sensitivity, c.FocusOnVoice ? (byte)1 : (byte)0, (byte)c.Timeout]);

    public async Task<AutoPowerOff> GetAutoPowerOffAsync() =>
        AutoPowerOffs.Parse(await RequestAsync([0xF6, 0x04],
            p => p[0] == 0xF7 && AutoPowerOffs.Parse(p) is not null))!.Value;

    public Task SetAutoPowerOffAsync(AutoPowerOff value) =>
        SendAsync([0xF8, 0x04, 0x01, (byte)((ushort)value >> 8), (byte)value]);

    public async Task<bool> GetDseeAsync() =>
        ParseDsee(await RequestAsync([0xE6, 0x02], p => p[0] == 0xE7 && ParseDsee(p) is not null))!.Value;

    public Task SetDseeAsync(bool enabled) => SendAsync([0xE8, 0x02, 0x00, enabled ? (byte)1 : (byte)0]);

    public static bool? ParseDsee(byte[] p) =>
        p.Length == 4 && p[0] is (0xE7 or 0xE9) && p[1] == 0x02 && p[3] <= 1 ? p[3] == 1 : null;

    public static BatteryState? ParseBattery(byte[] p) =>
        p.Length >= 4 && p[0] is 0x11 or 0x13 && p[1] == 0x00 ? new(p[2], p[3] == 1) : null;

    public static SoundState? ParseSound(byte[] p)
    {
        if (p.Length != 8 || p[0] is not (0x67 or 0x69) || p[1] != 0x02) return null;
        SoundMode? mode = (p[2], p[3], p[4]) switch
        {
            (0x00, _, _) => SoundMode.Off,
            (_, _, 0x00) => SoundMode.Ambient,
            (_, 0x02, 0x01) => SoundMode.WindReduction,
            (_, 0x02, 0x02) or (_, 0x00, 0x01) => SoundMode.NoiseCancelling,
            _ => null,
        };
        return mode is { } m ? new(m, p[6] == 1, p[7]) : null;
    }

    async Task<byte[]> RequestAsync(byte[] payload, Func<byte[], bool> match)
    {
        await _commandLock.WaitAsync();
        try
        {
            // Rejestracja przed wysłaniem, bo odpowiedź może wyprzedzić dalszy kod.
            var result = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_stateLock) _reply = (match, result);
            await SendCoreAsync(payload);
            return await result.Task.WaitAsync(Timeout);
        }
        catch (TimeoutException)
        {
            throw new HeadphonesException($"Brak odpowiedzi na żądanie {Convert.ToHexString(payload)}.");
        }
        finally
        {
            lock (_stateLock) _reply = null;
            _commandLock.Release();
        }
    }

    async Task SendAsync(byte[] payload)
    {
        await _commandLock.WaitAsync();
        try { await SendCoreAsync(payload); }
        finally { _commandLock.Release(); }
    }

    async Task SendCoreAsync(byte[] payload)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (Completion.IsCompleted) throw new HeadphonesException("Połączenie zostało zamknięte.");
            var ack = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_stateLock) _ack = ack;
            await WriteAsync(new SonyFrame(MessageType.Command1, _sequence, payload));
            try
            {
                // ACK niesie numer sekwencji, którego trzeba użyć w następnej komendzie.
                _sequence = await ack.Task.WaitAsync(Timeout);
                return;
            }
            catch (TimeoutException) { _log?.Invoke("brak ACK, ponawiam"); }
        }
        throw new HeadphonesException($"Słuchawki nie potwierdziły komendy {Convert.ToHexString(payload)}.");
    }

    async Task WriteAsync(SonyFrame frame)
    {
        await _writeLock.WaitAsync();
        try
        {
            _log?.Invoke($"-> {frame.Type} seq={frame.Sequence} {Convert.ToHexString(frame.Payload)}");
            await _output.WriteAsync(frame.Encode());
            await _output.FlushAsync();
        }
        finally { _writeLock.Release(); }
    }

    async Task ReadLoopAsync()
    {
        var parser = new FrameParser();
        var buffer = new byte[2048];
        try
        {
            int count;
            while ((count = await _input.ReadAsync(buffer)) > 0)
                foreach (var frame in parser.Feed(buffer, count))
                    await HandleAsync(frame);
        }
        catch (Exception e) { _log?.Invoke($"koniec odczytu: {e.Message}"); }
    }

    async Task HandleAsync(SonyFrame frame)
    {
        _log?.Invoke($"<- {frame.Type} seq={frame.Sequence} {Convert.ToHexString(frame.Payload)}");
        if (frame.Type == MessageType.Ack)
        {
            lock (_stateLock) _ack?.TrySetResult(frame.Sequence);
            return;
        }

        await WriteAsync(new SonyFrame(MessageType.Ack, (byte)(1 - (frame.Sequence & 1)), []));
        // Powtórzony numer oznacza retransmisję: potwierdzamy, ale nie przetwarzamy drugi raz.
        if (frame.Sequence == _lastReceivedSequence) return;
        _lastReceivedSequence = frame.Sequence;
        if (frame.Type != MessageType.Command1 || frame.Payload.Length == 0) return;

        lock (_stateLock)
            if (_reply is { } reply && reply.Match(frame.Payload)) reply.Result.TrySetResult(frame.Payload);
        Received?.Invoke(frame.Payload);
    }

    public void Dispose()
    {
        _socket.Dispose();
        _service.Dispose();
        _device.Dispose();
    }
}
