using System.Runtime.InteropServices;
using System.Windows.Forms;
using OsuBeatOverlay.Core.Services;

namespace OsuBeatOverlay.App.Native;

public sealed class GlobalHotkeyManager : IDisposable
{
    private const int HotkeyId = 0x5055;

    private sealed class MessageSinkWindow : NativeWindow
    {
        public event Action? HotkeyFired;

        public MessageSinkWindow()
        {
            CreateHandle(new CreateParams { Caption = "OsuBeatOverlay_HotkeySink" });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32Interop.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                HotkeyFired?.Invoke();
                return;
            }

            base.WndProc(ref m);
        }
    }

    private readonly MessageSinkWindow _sink;
    private bool _registered;

    public event Action? HotkeyPressed;
    public string LastError { get; private set; } = string.Empty;
    public string ActiveHotkey { get; private set; } = string.Empty;

    public GlobalHotkeyManager()
    {
        _sink = new MessageSinkWindow();
        _sink.HotkeyFired += () => HotkeyPressed?.Invoke();
    }

    public bool TryRegister(string hotkeyText)
    {
        Unregister();
        LastError = string.Empty;

        if (!HotkeyParser.TryParse(hotkeyText, out var parsed) || parsed is null)
        {
            LastError = $"Invalid hotkey format: '{hotkeyText}'";
            return false;
        }

        var mods = (uint)(parsed.Modifiers | HotkeyModifiers.NoRepeat);
        if (!Win32Interop.RegisterHotKey(_sink.Handle, HotkeyId, mods, parsed.VirtualKey))
        {
            var err = Marshal.GetLastWin32Error();
            LastError = $"Could not register '{parsed.NormalizedText}' (in use by another app, Win32={err})";
            return false;
        }

        _registered = true;
        ActiveHotkey = parsed.NormalizedText;
        return true;
    }

    public void Unregister()
    {
        if (_registered)
        {
            Win32Interop.UnregisterHotKey(_sink.Handle, HotkeyId);
            _registered = false;
        }
    }

    public void Dispose()
    {
        Unregister();
        _sink.DestroyHandle();
    }
}
