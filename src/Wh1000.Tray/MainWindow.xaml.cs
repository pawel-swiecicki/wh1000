using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Wh1000.Tray;

public partial class MainWindow : Window
{
    readonly HeadphonesController _controller;
    // Suwaki wysyłają zmianę dopiero po krótkiej przerwie, a nie przy każdym kroku.
    readonly DispatcherTimer _levelTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly DispatcherTimer _equalizerTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Slider[] _bands;
    readonly TextBlock[] _bandTexts;
    long _hiddenAt;
    bool _refreshing;

    internal MainWindow(HeadphonesController controller, string hotkeys)
    {
        _controller = controller;
        _refreshing = true;
        InitializeComponent();
        _bands = [Band0, Band1, Band2, Band3, Band4];
        _bandTexts = [Band0Text, Band1Text, Band2Text, Band3Text, Band4Text];
        Preset.ItemsSource = EqualizerState.Presets.Select(p => p.Name).ToArray();
        ChatSensitivity.ItemsSource = SpeakToChatConfig.Sensitivities.Select(s => s.Name).ToArray();
        ChatTimeout.ItemsSource = SpeakToChatConfig.Timeouts.Select(t => t.Name).ToArray();
        _refreshing = false;
        HotkeysText.Text = hotkeys;

        _levelTimer.Tick += (_, _) =>
        {
            _levelTimer.Stop();
            SendAmbient();
        };
        _equalizerTimer.Tick += (_, _) =>
        {
            _equalizerTimer.Stop();
            _ = _controller.SetEqualizerAsync((int)ClearBass.Value, [.. _bands.Select(b => (int)b.Value)]);
        };
        Deactivated += (_, _) => HideFlyout();
        SizeChanged += (_, _) => MoveToCorner();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideFlyout(); };
        controller.Changed += Refresh;
        Refresh();
    }

    public void Toggle()
    {
        // Kliknięcie ikony najpierw odbiera oknu fokus i je chowa; nie otwieramy go wtedy ponownie.
        if (IsVisible || Environment.TickCount64 - _hiddenAt < 300) HideFlyout();
        else ShowFlyout();
    }

    public void ShowFlyout()
    {
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        Show();
        MoveToCorner();
        Activate();
    }

    void HideFlyout()
    {
        if (!IsVisible) return;
        _hiddenAt = Environment.TickCount64;
        Hide();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 chowa okno; aplikację kończy menu w zasobniku.
        e.Cancel = true;
        HideFlyout();
    }

    void MoveToCorner()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 12;
        Top = area.Bottom - ActualHeight - 12;
    }

    void Refresh()
    {
        _refreshing = true;
        var connected = _controller.IsConnected;
        var battery = connected ? _controller.Battery : null;
        var mode = _controller.Sound?.Mode;

        StatusText.Text = battery?.Charging == true ? $"{_controller.Status}, ładowanie" : _controller.Status;
        BatteryText.Text = battery is null ? "" : $"{battery.Percent}%";
        BatteryBar.Value = battery?.Percent ?? 0;
        BatteryBar.Visibility = battery is null ? Visibility.Collapsed : Visibility.Visible;

        Controls.IsEnabled = connected;
        NoiseCancelling.IsChecked = mode == SoundMode.NoiseCancelling;
        WindReduction.IsChecked = mode == SoundMode.WindReduction;
        Ambient.IsChecked = mode == SoundMode.Ambient;
        Off.IsChecked = mode == SoundMode.Off;
        AmbientPanel.IsEnabled = mode == SoundMode.Ambient;

        // Nie cofaj suwaka, gdy użytkownik właśnie go przesuwa.
        if (!_levelTimer.IsEnabled && !Level.IsMouseCaptureWithin)
        {
            Level.Value = _controller.AmbientLevel;
            VoiceFocus.IsChecked = _controller.FocusOnVoice;
        }
        LevelText.Text = ((int)Level.Value).ToString();

        RefreshEqualizer();
        RefreshMoreSettings();

        ErrorText.Text = _controller.Error;
        ErrorText.Visibility = _controller.Error is null ? Visibility.Collapsed : Visibility.Visible;
        _refreshing = false;
    }

    void RefreshEqualizer()
    {
        var equalizer = _controller.IsConnected ? _controller.Equalizer : null;
        EqualizerPanel.Visibility = equalizer is null ? Visibility.Collapsed : Visibility.Visible;
        if (equalizer is null)
        {
            _equalizerTimer.Stop();
            return;
        }
        if (_equalizerTimer.IsEnabled || ClearBass.IsMouseCaptureWithin || _bands.Any(b => b.IsMouseCaptureWithin)) return;

        Preset.SelectedIndex = EqualizerState.Presets.Select(p => p.Preset).ToList().IndexOf(equalizer.Preset);
        EqualizerLevels.Visibility = equalizer.Preset == EqualizerPreset.Off ? Visibility.Collapsed : Visibility.Visible;
        ClearBass.Value = equalizer.ClearBass;
        for (var i = 0; i < _bands.Length; i++) _bands[i].Value = equalizer.Bands[i];
        ShowEqualizerValues();
    }

    void ShowEqualizerValues()
    {
        static string Format(double value) => value.ToString("+0;-0;0");
        ClearBassText.Text = Format(ClearBass.Value);
        for (var i = 0; i < _bands.Length; i++) _bandTexts[i].Text = Format(_bands[i].Value);
    }

    void OnPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || Preset.SelectedIndex < 0) return;
        _equalizerTimer.Stop();
        _ = _controller.SetEqualizerPresetAsync(EqualizerState.Presets[Preset.SelectedIndex].Preset);
    }

    void OnEqualizerChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing) return;
        ShowEqualizerValues();
        _equalizerTimer.Stop();
        _equalizerTimer.Start();
    }

    void RefreshMoreSettings()
    {
        var chat = _controller.SpeakToChat;
        var config = _controller.SpeakToChatConfig;
        var powerOff = _controller.AutoPowerOff;
        static Visibility VisibleIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        MoreSettings.Visibility = VisibleIf(_controller.Dsee is not null || chat is not null || powerOff is not null);
        Dsee.Visibility = VisibleIf(_controller.Dsee is not null);
        Dsee.IsChecked = _controller.Dsee == true;
        ChatPanel.Visibility = VisibleIf(chat is not null);
        ChatEnabled.IsChecked = chat == true;
        ChatConfigPanel.Visibility = VisibleIf(config is not null);
        ChatConfigPanel.IsEnabled = chat == true;
        if (config is not null)
        {
            ChatSensitivity.SelectedIndex = SpeakToChatConfig.Sensitivities.Select(s => s.Value).ToList().IndexOf(config.Sensitivity);
            ChatTimeout.SelectedIndex = SpeakToChatConfig.Timeouts.Select(t => t.Value).ToList().IndexOf(config.Timeout);
            ChatVoice.IsChecked = config.FocusOnVoice;
        }
        PowerOff.Visibility = VisibleIf(powerOff is not null);
        PowerOff.IsChecked = powerOff == AutoPowerOff.WhenTakenOff;
    }

    void OnDseeChanged(object sender, RoutedEventArgs e)
    {
        if (!_refreshing) _ = _controller.SetDseeAsync(Dsee.IsChecked == true);
    }

    // Checked/Unchecked zamiast Click, bo czytniki ekranu zmieniają stan bez zdarzenia Click.
    void OnChatEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (!_refreshing) _ = _controller.SetSpeakToChatAsync(ChatEnabled.IsChecked == true);
    }

    void OnChatConfigChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing || ChatSensitivity.SelectedIndex < 0 || ChatTimeout.SelectedIndex < 0) return;
        _ = _controller.SetSpeakToChatConfigAsync(new(
            SpeakToChatConfig.Sensitivities[ChatSensitivity.SelectedIndex].Value,
            ChatVoice.IsChecked == true,
            SpeakToChatConfig.Timeouts[ChatTimeout.SelectedIndex].Value));
    }

    void OnPowerOffChanged(object sender, RoutedEventArgs e)
    {
        if (!_refreshing) _ = _controller.SetAutoPowerOffAsync(PowerOff.IsChecked == true ? AutoPowerOff.WhenTakenOff : AutoPowerOff.Never);
    }

    void OnModeChecked(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        _levelTimer.Stop();
        _ = _controller.SetModeAsync(Enum.Parse<SoundMode>(((RadioButton)sender).Name));
    }

    void OnLevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing) return;
        LevelText.Text = ((int)Level.Value).ToString();
        _levelTimer.Stop();
        _levelTimer.Start();
    }

    void OnFocusChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        _levelTimer.Stop();
        SendAmbient();
    }

    void SendAmbient() => _ = _controller.SetAmbientAsync((int)Level.Value, VoiceFocus.IsChecked == true);
}
