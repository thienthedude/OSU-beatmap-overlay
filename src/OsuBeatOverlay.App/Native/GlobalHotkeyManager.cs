using System.Runtime.InteropServices;
using System.Windows.Forms;
using OsuBeatOverlay.Core.Services;

namespace OsuBeatOverlay.App.Native;

public sealed class GlobalHotkeyManager : IDisposable
{
    private const int OverlayHotkeyId = 0x5055;
    private const int HudToggleHotkeyId = 0x5056;

    private sealed class MessageSinkWindow : NativeWindow
    {
        public event Action<int>? HotkeyFired;

        public MessageSinkWindow()
        {
            CreateHandle(new CreateParams { Caption = "OsuBeatOverlay_HotkeySink" });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32Interop.WM_HOTKEY)
            {
                var id = m.WParam.ToInt32();
                if (id is OverlayHotkeyId or HudToggleHotkeyId)
                {
                    HotkeyFired?.Invoke(id);
                    return;
                }
            }

            base.WndProc(ref m);
        }
    }

    private readonly MessageSinkWindow _sink;
    private bool _overlayRegistered;
    private bool _hudRegistered;

    public event Action? HotkeyPressed;
    public event Action? HudToggleHotkeyPressed;

    public string LastError { get; private set; } = string.Empty;
    public string ActiveHotkey { get; private set; } = string.Empty;
    public string HudLastError { get; private set; } = string.Empty;
    public string ActiveHudHotkey { get; private set; } = string.Empty;

    public GlobalHotkeyManager()
    {
        _sink = new MessageSinkWindow();
        _sink.HotkeyFired += id =>
        {
            if (id == OverlayHotkeyId)
                HotkeyPressed?.Invoke();
            else if (id == HudToggleHotkeyId)
                HudToggleHotkeyPressed?.Invoke();
        };
    }

    public bool TryRegister(string hotkeyText)
    {
        UnregisterOverlay();
        LastError = string.Empty;

        if (!HotkeyParser.TryParse(hotkeyText, out var parsed) || parsed is null)
        {
            LastError = $"Invalid hotkey format: '{hotkeyText}'";
            return false;
        }

        var mods = (uint)(parsed.Modifiers | HotkeyModifiers.NoRepeat);
        if (!Win32Interop.RegisterHotKey(_sink.Handle, OverlayHotkeyId, mods, parsed.VirtualKey))
        {
            var err = Marshal.GetLastWin32Error();
            LastError = $"Could not register '{parsed.NormalizedText}' (in use by another app, Win32={err})";
            return false;
        }

        _overlayRegistered = true;
        ActiveHotkey = parsed.NormalizedText;
        return true;
    }

    public bool TryRegisterHudToggle(string hotkeyText)
    {
        UnregisterHudToggle();
        HudLastError = string.Empty;

        if (string.IsNullOrWhiteSpace(hotkeyText))
            return true;

        if (!HotkeyParser.TryParse(hotkeyText, out var parsed) || parsed is null)
        {
            HudLastError = $"Invalid HUD hotkey format: '{hotkeyText}'";
            return false;
        }

        if (string.Equals(parsed.NormalizedText, ActiveHotkey, StringComparison.OrdinalIgnoreCase))
        {
            HudLastError = $"HUD hotkey '{parsed.NormalizedText}' conflicts with Overlay hotkey.";
            return false;
        }

        var mods = (uint)(parsed.Modifiers | HotkeyModifiers.NoRepeat);
        if (!Win32Interop.RegisterHotKey(_sink.Handle, HudToggleHotkeyId, mods, parsed.VirtualKey))
        {
            var err = Marshal.GetLastWin32Error();
            HudLastError = $"Could not register HUD hotkey '{parsed.NormalizedText}' (Win32={err})";
            return false;
        }

        _hudRegistered = true;
        ActiveHudHotkey = parsed.NormalizedText;
        return true;
    }

    public void Unregister()
    {
        UnregisterOverlay();
        UnregisterHudToggle();
    }

    private void UnregisterOverlay()
    {
        if (_overlayRegistered)
        {
            Win32Interop.UnregisterHotKey(_sink.Handle, OverlayHotkeyId);
            _overlayRegistered = false;
        }
    }

    private void UnregisterHudToggle()
    {
        if (_hudRegistered)
        {
            Win32Interop.UnregisterHotKey(_sink.Handle, HudToggleHotkeyId);
            _hudRegistered = false;
        }
    }

    public void Dispose()
    {
        Unregister();
        _sink.DestroyHandle();
    }
}
