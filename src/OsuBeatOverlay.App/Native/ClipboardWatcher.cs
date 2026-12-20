using System.Windows.Forms;
using OsuBeatOverlay.Core.Services;

namespace OsuBeatOverlay.App.Native;

public sealed class ClipboardWatcher : IDisposable
{
    private sealed class ClipboardSinkWindow : NativeWindow
    {
        public event Action? ClipboardUpdated;

        public ClipboardSinkWindow()
        {
            CreateHandle(new CreateParams { Caption = "OsuBeatOverlay_ClipboardSink" });
            Win32Interop.AddClipboardFormatListener(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32Interop.WM_CLIPBOARDUPDATE)
            {
                ClipboardUpdated?.Invoke();
            }

            base.WndProc(ref m);
        }

        public void Shutdown()
        {
            if (Handle != IntPtr.Zero)
            {
                Win32Interop.RemoveClipboardFormatListener(Handle);
                DestroyHandle();
            }
        }
    }

    private readonly ClipboardSinkWindow _sink;
    private string _lastSeenRaw = string.Empty;
    private DateTimeOffset _lastTriggeredAt = DateTimeOffset.MinValue;

    public event Action<ParsedBeatmapReference>? BeatmapLinkCopied;
    public bool Enabled { get; set; } = true;

    public ClipboardWatcher()
    {
        _sink = new ClipboardSinkWindow();
        _sink.ClipboardUpdated += OnClipboardUpdated;
    }

    private void OnClipboardUpdated()
    {
        if (!Enabled)
            return;

        try
        {
            if (!Clipboard.ContainsText())
                return;

            var text = Clipboard.GetText()?.Trim();
            if (string.IsNullOrWhiteSpace(text))
                return;

            // Debounce duplicate clipboard notifications fired by Windows/apps
            var now = DateTimeOffset.UtcNow;
            if (string.Equals(text, _lastSeenRaw, StringComparison.Ordinal) &&
                (now - _lastTriggeredAt).TotalSeconds < 3)
            {
                return;
            }

            if (BeatmapUrlParser.TryParseClipboardUrl(text, out var reference) && reference is not null)
            {
                _lastSeenRaw = text;
                _lastTriggeredAt = now;
                BeatmapLinkCopied?.Invoke(reference);
            }
        }
        catch
        {
            // Clipboard may be locked momentarily by another process
        }
    }

    public void Dispose()
    {
        _sink.Shutdown();
    }
}
