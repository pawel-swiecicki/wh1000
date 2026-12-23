using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Wh1000.Tray;

/// <summary>Globalne skróty. Klawisze F, bo Ctrl+Alt z literami to AltGr i polskie znaki.</summary>
sealed class Hotkeys : IDisposable
{
    const int WmHotkey = 0x0312;
    const uint CtrlAlt = 0x0001 | 0x0002, NoRepeat = 0x4000;

    static readonly (uint Key, string KeyName, SoundMode Mode, string Label)[] Bindings =
    [
        (0x78, "F9", SoundMode.NoiseCancelling, "redukcja hałasu"),
        (0x79, "F10", SoundMode.Ambient, "dźwięk otoczenia"),
        (0x7A, "F11", SoundMode.Off, "wyłączone"),
    ];

    readonly HwndSource _source;

    public string Description { get; }

    public Hotkeys(Action<SoundMode> onMode)
    {
        _source = new HwndSource(new HwndSourceParameters("Wh1000Hotkeys") { ParentWindow = -3 }); // HWND_MESSAGE
        _source.AddHook((nint _, int message, nint id, nint _, ref bool handled) =>
        {
            if (message == WmHotkey)
            {
                onMode(Bindings[(int)id].Mode);
                handled = true;
            }
            return 0;
        });

        var lines = new List<string>();
        for (var i = 0; i < Bindings.Length; i++)
        {
            var ok = RegisterHotKey(_source.Handle, i, CtrlAlt | NoRepeat, Bindings[i].Key);
            lines.Add($"Ctrl+Alt+{Bindings[i].KeyName}: {(ok ? Bindings[i].Label : "zajęty przez inny program")}");
        }
        Description = string.Join("\n", lines);
    }

    public void Dispose()
    {
        for (var i = 0; i < Bindings.Length; i++) UnregisterHotKey(_source.Handle, i);
        _source.Dispose();
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint window, int id);
}
