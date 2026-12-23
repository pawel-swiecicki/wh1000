using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Wh1000.Tray;

/// <summary>Ikona z procentem baterii i menu trybów.</summary>
sealed class TrayIcon : IDisposable
{
    static readonly (SoundMode Mode, string Label)[] Modes =
    [
        (SoundMode.NoiseCancelling, "Redukcja hałasu"),
        (SoundMode.WindReduction, "Redukcja szumu wiatru"),
        (SoundMode.Ambient, "Dźwięk otoczenia"),
        (SoundMode.Off, "Wyłączone"),
    ];

    readonly HeadphonesController _controller;
    readonly Forms.NotifyIcon _icon = new();
    readonly List<(SoundMode Mode, Forms.ToolStripMenuItem Item)> _modeItems = [];
    readonly Forms.ToolStripMenuItem _pauseItem;
    (string Text, bool Light)? _drawn;
    nint _iconHandle;

    public TrayIcon(HeadphonesController controller, Action toggleWindow, Action exit)
    {
        _controller = controller;
        var menu = new Forms.ContextMenuStrip();
        foreach (var (mode, label) in Modes)
        {
            var item = new Forms.ToolStripMenuItem(label, null, (_, _) => _ = controller.SetModeAsync(mode));
            _modeItems.Add((mode, item));
            menu.Items.Add(item);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        _pauseItem = new("Wstrzymaj połączenie", null, (_, _) => controller.SetPaused(!controller.Paused));
        menu.Items.Add(_pauseItem);
        var autostart = new Forms.ToolStripMenuItem("Uruchamiaj razem z Windows", null, (_, _) =>
        {
            try { Autostart.Set(!Autostart.IsEnabled); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                Forms.MessageBox.Show($"Nie udało się zmienić autostartu: {e.Message}", "WH-1000XM4");
            }
        });
        // Stan mógł się zmienić poza aplikacją, więc odczytujemy go przy każdym otwarciu menu.
        menu.Opening += (_, _) => autostart.Checked = Autostart.IsEnabled;
        menu.Items.Add(autostart);
        menu.Items.Add("Zakończ", null, (_, _) => exit());

        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) toggleWindow(); };
        controller.Changed += Refresh;
        Refresh();
        _icon.Visible = true;
    }

    void Refresh()
    {
        foreach (var (mode, item) in _modeItems)
        {
            item.Enabled = _controller.IsConnected;
            item.Checked = _controller.Sound?.Mode == mode;
        }
        _pauseItem.Checked = _controller.Paused;

        var battery = _controller.IsConnected ? _controller.Battery : null;
        var tip = battery is null
            ? $"WH-1000XM4: {_controller.Status}"
            : $"WH-1000XM4: {battery.Percent}%{(battery.Charging ? ", ładowanie" : "")}\n"
              + Modes.First(m => m.Mode == _controller.Sound!.Mode).Label;
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;
        Draw(battery?.Percent.ToString() ?? "–");
    }

    void Draw(string text)
    {
        var light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is 1;
        if (_drawn == (text, light)) return;
        _drawn = (text, light);

        var size = Forms.SystemInformation.SmallIconSize;
        using var bitmap = new Bitmap(size.Width, size.Height);
        using (var g = Graphics.FromImage(bitmap))
        using (var brush = new SolidBrush(light ? Color.Black : Color.White))
        using (var font = new Font("Segoe UI", size.Height * (text.Length > 2 ? 0.56f : 0.78f), FontStyle.Bold, GraphicsUnit.Pixel))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var measured = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
            g.DrawString(text, font, brush, (size.Width - measured.Width) / 2, (size.Height - measured.Height) / 2,
                StringFormat.GenericTypographic);
        }

        var previous = _iconHandle;
        _iconHandle = bitmap.GetHicon();
        _icon.Icon = Icon.FromHandle(_iconHandle);
        if (previous != 0) DestroyIcon(previous); // FromHandle nie przejmuje uchwytu na własność.
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_iconHandle != 0) DestroyIcon(_iconHandle);
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
}
