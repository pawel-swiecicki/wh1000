using System.Windows;

namespace Wh1000.Tray;

public partial class App : Application
{
    const string InstanceName = @"Local\Wh1000Tray";

    EventWaitHandle? _showRequest;
    HeadphonesController? _controller;
    TrayIcon? _tray;
    Hotkeys? _hotkeys;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args is ["--autostart", "on" or "off"])
        {
            Autostart.Set(e.Args[1] == "on");
            Shutdown();
            return;
        }

        // Drugie uruchomienie tylko otwiera okno działającej już aplikacji.
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var first);
        if (!first)
        {
            _showRequest.Set();
            Shutdown();
            return;
        }

        _controller = new HeadphonesController(Dispatcher);
        _hotkeys = new Hotkeys(mode => _ = _controller.SetModeAsync(mode));
        var window = new MainWindow(_controller, _hotkeys.Description);
        _tray = new TrayIcon(_controller, window.Toggle, Shutdown);

        ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.BeginInvoke(window.ShowFlyout), null, Timeout.Infinite, false);

        _controller.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _controller?.Dispose();
        base.OnExit(e);
    }
}
