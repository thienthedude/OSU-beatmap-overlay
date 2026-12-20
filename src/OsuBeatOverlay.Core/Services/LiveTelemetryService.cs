using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed class LiveTelemetryService : IDisposable
{
    private readonly object _lock = new();
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private bool _enabled;
    private string _baseEndpoint = "http://127.0.0.1:24050";
    private LiveGameplayTelemetry _latest = LiveGameplayTelemetry.Disconnected;
    private volatile bool _isSocketConnected;
    private volatile string _activeSource = string.Empty;

    public event Action<LiveGameplayTelemetry>? TelemetryUpdated;
    public event Action<bool, string>? ConnectionStateChanged;

    public LiveGameplayTelemetry Latest => _latest;
    public bool IsConnected => _isSocketConnected || _latest.Connected;
    public string ActiveSource => !string.IsNullOrEmpty(_activeSource) ? _activeSource : _latest.SourceName;

    public void Configure(bool enabled, string endpoint)
    {
        var normalized = string.IsNullOrWhiteSpace(endpoint)
            ? "http://127.0.0.1:24050"
            : endpoint.Trim().TrimEnd('/');

        lock (_lock)
        {
            if (_enabled == enabled && string.Equals(_baseEndpoint, normalized, StringComparison.OrdinalIgnoreCase))
                return;

            _enabled = enabled;
            _baseEndpoint = normalized;
            RestartLoopLocked();
        }
    }

    public void ForceReconnect()
    {
        lock (_lock)
        {
            if (!_enabled) return;
            RestartLoopLocked();
        }
    }

    private void RestartLoopLocked()
    {
        _loopCts?.Cancel();
        _loopCts?.Dispose();
        _loopCts = null;

        if (!_enabled)
        {
            PublishDisconnected();
            return;
        }

        var cts = new CancellationTokenSource();
        _loopCts = cts;
        var baseUrl = _baseEndpoint;
        _loopTask = Task.Run(() => RunReconnectLoopAsync(baseUrl, cts.Token));
    }

    private async Task RunReconnectLoopAsync(string baseUrl, CancellationToken ct)
    {
        var wsBase = ToWebSocketBase(baseUrl);
        var endpoints = new (string Source, Uri Uri)[]
        {
            ("tosu v2", new Uri($"{wsBase}/websocket/v2")),
            ("gosumemory", new Uri($"{wsBase}/ws")),
        };

        while (!ct.IsCancellationRequested)
        {
            var connectedAny = false;
            foreach (var (source, uri) in endpoints)
            {
                if (ct.IsCancellationRequested)
                    break;

                try
                {
                    await ConnectAndStreamAsync(source, uri, ct);
                    connectedAny = true;
                    break;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                    // Try next endpoint (tosu v2 -> gosumemory /ws)
                }
            }

            if (connectedAny || _isSocketConnected || _latest.Connected)
            {
                PublishDisconnected();
            }

            try
            {
                await Task.Delay(1000, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ConnectAndStreamAsync(string sourceName, Uri uri, CancellationToken ct)
    {
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);

        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(TimeSpan.FromSeconds(3));
        await ws.ConnectAsync(uri, connectCts.Token);

        var wasConnected = _isSocketConnected || _latest.Connected;
        var prevSource = _activeSource;
        _isSocketConnected = true;
        _activeSource = sourceName;
        if (!wasConnected || prevSource != sourceName)
        {
            ConnectionStateChanged?.Invoke(true, sourceName);
        }

        var buffer = new byte[65536];
        using var ms = new MemoryStream();

        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    return;

                if (result.Count > 0)
                    ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0)
                continue;

            try
            {
                var json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                var parsed = ParseTelemetryJson(json, sourceName);
                if (parsed is not null)
                {
                    _latest = parsed;
                    TelemetryUpdated?.Invoke(parsed);
                }
            }
            catch
            {
                // Ignore malformed frame
            }
        }
    }

    private void PublishDisconnected()
    {
        var hadConnection = _isSocketConnected || _latest.Connected;
        _isSocketConnected = false;
        _activeSource = string.Empty;
        _latest = LiveGameplayTelemetry.Disconnected;
        TelemetryUpdated?.Invoke(_latest);
        if (hadConnection)
        {
            ConnectionStateChanged?.Invoke(false, string.Empty);
        }
    }

    public static string ToWebSocketBase(string endpoint)
    {
        var trimmed = endpoint.Trim().TrimEnd('/');
        if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return "wss://" + trimmed["https://".Length..];
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return "ws://" + trimmed["http://".Length..];
        if (trimmed.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            return trimmed;
        return "ws://" + trimmed;
    }

    public static LiveGameplayTelemetry? ParseTelemetryJson(string json, string sourceName = "tosu v2")
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        // Detect tosu v2 schema ("state" + "play") vs gosumemory schema ("menu" + "gameplay")
        if (root.TryGetProperty("play", out var playEl) && playEl.ValueKind == JsonValueKind.Object)
        {
            return ParseTosuV2(root, playEl, sourceName);
        }

        if (root.TryGetProperty("gameplay", out var gpEl) && gpEl.ValueKind == JsonValueKind.Object)
        {
            return ParseGosumemory(root, gpEl, sourceName);
        }

        return null;
    }

    private static LiveGameplayTelemetry ParseTosuV2(JsonElement root, JsonElement playEl, string sourceName)
    {
        var stateNum = 0;
        if (root.TryGetProperty("state", out var stateEl))
        {
            stateNum = stateEl.ValueKind == JsonValueKind.Object
                ? GetInt(stateEl, "number")
                : (stateEl.ValueKind == JsonValueKind.Number ? stateEl.GetInt32() : 0);
        }

        var hasResults = stateNum == 7 &&
                         root.TryGetProperty("resultsScreen", out var rsEl) &&
                         rsEl.ValueKind == JsonValueKind.Object &&
                         (GetInt(rsEl, "score") > 0 || GetDouble(rsEl, "accuracy") > 0 ||
                          (rsEl.TryGetProperty("pp", out var rsPpCheck) && rsPpCheck.ValueKind == JsonValueKind.Object && GetDouble(rsPpCheck, "current") > 0));

        var activeScoreEl = hasResults && root.TryGetProperty("resultsScreen", out var rsObj) ? rsObj : playEl;

        var modeInt = ResolveTosuV2Mode(root, playEl, activeScoreEl, stateNum, hasResults);

        var osuFullscreen = false;
        if (root.TryGetProperty("settings", out var sEl) && sEl.ValueKind == JsonValueKind.Object &&
            sEl.TryGetProperty("resolution", out var resEl) && resEl.ValueKind == JsonValueKind.Object &&
            resEl.TryGetProperty("fullscreen", out var fsEl) &&
            (fsEl.ValueKind == JsonValueKind.True || fsEl.ValueKind == JsonValueKind.False))
        {
            osuFullscreen = fsEl.GetBoolean();
        }

        double currentPp = 0, fcPp = 0, ssPp = 0, pp99 = 0, pp98 = 0, pp95 = 0;
        if (activeScoreEl.TryGetProperty("pp", out var ppEl) && ppEl.ValueKind == JsonValueKind.Object)
        {
            currentPp = GetDouble(ppEl, "current");
            fcPp = GetDouble(ppEl, "fc", "ifFC");
        }
        if (root.TryGetProperty("performance", out var perfEl) && perfEl.ValueKind == JsonValueKind.Object &&
            perfEl.TryGetProperty("accuracy", out var accPerfEl) && accPerfEl.ValueKind == JsonValueKind.Object)
        {
            ssPp = GetDouble(accPerfEl, "100");
            pp99 = GetDouble(accPerfEl, "99");
            pp98 = GetDouble(accPerfEl, "98");
            pp95 = GetDouble(accPerfEl, "95");
        }

        double liveStars = 0, totalStars = 0;
        int keyCount = 0;
        if (root.TryGetProperty("beatmap", out var bmStatsParent) && bmStatsParent.ValueKind == JsonValueKind.Object &&
            bmStatsParent.TryGetProperty("stats", out var bmStatsEl) && bmStatsEl.ValueKind == JsonValueKind.Object)
        {
            if (bmStatsEl.TryGetProperty("stars", out var starsEl) && starsEl.ValueKind == JsonValueKind.Object)
            {
                liveStars = GetDouble(starsEl, "live");
                totalStars = GetDouble(starsEl, "total");
            }
            if (modeInt == 3 && bmStatsEl.TryGetProperty("cs", out var csEl) && csEl.ValueKind == JsonValueKind.Object)
            {
                keyCount = (int)Math.Round(GetDouble(csEl, "converted", "original"));
            }
        }

        var activeMods = string.Empty;
        if (activeScoreEl.TryGetProperty("mods", out var modsEl) && modsEl.ValueKind == JsonValueKind.Object)
        {
            activeMods = GetString(modsEl, "name");
        }
        else if (playEl.TryGetProperty("mods", out var playModsEl) && playModsEl.ValueKind == JsonValueKind.Object)
        {
            activeMods = GetString(playModsEl, "name");
        }
        if (string.Equals(activeMods, "NM", StringComparison.OrdinalIgnoreCase))
            activeMods = string.Empty;

        int combo = 0, maxCombo = 0;
        if (activeScoreEl.TryGetProperty("combo", out var comboEl))
        {
            if (comboEl.ValueKind == JsonValueKind.Object)
            {
                combo = GetInt(comboEl, "current");
                maxCombo = GetInt(comboEl, "max");
            }
            else if (comboEl.ValueKind == JsonValueKind.Number)
            {
                combo = comboEl.GetInt32();
                maxCombo = GetInt(activeScoreEl, "maxCombo");
            }
        }
        else
        {
            maxCombo = GetInt(activeScoreEl, "maxCombo");
            combo = maxCombo;
        }

        int geki = 0, c300 = 0, katu = 0, c100 = 0, c50 = 0, miss = 0, sb = 0;
        double ur = 0;
        if (activeScoreEl.TryGetProperty("hits", out var hitsEl) && hitsEl.ValueKind == JsonValueKind.Object)
        {
            geki = GetInt(hitsEl, "geki", "300g");
            c300 = GetInt(hitsEl, "300");
            katu = GetInt(hitsEl, "katu", "200");
            c100 = GetInt(hitsEl, "100");
            c50 = GetInt(hitsEl, "50");
            miss = GetInt(hitsEl, "0", "miss");
            sb = GetInt(hitsEl, "sliderBreaks");
            ur = GetDouble(hitsEl, "unstableRate");
        }
        if (ur <= 0)
            ur = GetDouble(activeScoreEl, "unstableRate");
        if (ur <= 0)
            ur = GetDouble(playEl, "unstableRate");

        return new LiveGameplayTelemetry
        {
            Connected = true,
            SourceName = sourceName,
            GameState = stateNum,
            ModeInt = modeInt,
            OsuFullscreen = osuFullscreen,
            LiveStars = Math.Round(liveStars > 0 ? liveStars : totalStars, 2),
            TotalStars = Math.Round(totalStars > 0 ? totalStars : liveStars, 2),
            ActiveMods = activeMods,
            KeyCount = keyCount,
            UnstableRate = Math.Round(ur, 1),
            CurrentPp = Math.Round(currentPp, 1),
            FcPp = Math.Round(fcPp, 1),
            SsPp = Math.Round(ssPp, 1),
            Pp99 = Math.Round(pp99, 1),
            Pp98 = Math.Round(pp98, 1),
            Pp95 = Math.Round(pp95, 1),
            Accuracy = Math.Round(GetDouble(activeScoreEl, "accuracy"), 2),
            Combo = combo,
            MaxCombo = maxCombo,
            CountGeki = geki,
            Count300 = c300,
            CountKatu = katu,
            Count100 = c100,
            Count50 = c50,
            CountMiss = miss,
            SliderBreaks = sb,
        };
    }

    private static int ResolveTosuV2Mode(
        JsonElement root,
        JsonElement playEl,
        JsonElement activeScoreEl,
        int stateNum,
        bool hasResults)
    {
        // During active gameplay (state 2) or populated results screen (state 7), read mode from play/resultsScreen.
        // In Song Select / Menu, tosu resets play.mode.number to 0 ("osu"), so prefer settings.mode -> beatmap.mode!
        if (stateNum == 2 || hasResults)
        {
            if (TryReadModeNumber(activeScoreEl, out var activeMode))
                return activeMode;
            if (TryReadModeNumber(playEl, out var playMode))
                return playMode;
        }

        if (root.TryGetProperty("settings", out var settingsEl) &&
            settingsEl.ValueKind == JsonValueKind.Object &&
            TryReadModeNumber(settingsEl, out var settingsMode))
        {
            return settingsMode;
        }

        if (root.TryGetProperty("beatmap", out var bmEl) &&
            bmEl.ValueKind == JsonValueKind.Object &&
            TryReadModeNumber(bmEl, out var bmMode))
        {
            return bmMode;
        }

        if (TryReadModeNumber(playEl, out var fallbackPlayMode))
            return fallbackPlayMode;

        return 0;
    }

    private static bool TryReadModeNumber(JsonElement parent, out int modeInt)
    {
        modeInt = 0;
        if (!parent.TryGetProperty("mode", out var modeEl))
            return false;

        if (modeEl.ValueKind == JsonValueKind.Object && modeEl.TryGetProperty("number", out var numEl) && numEl.ValueKind == JsonValueKind.Number)
        {
            if (numEl.TryGetInt32(out modeInt))
                return true;
        }
        else if (modeEl.ValueKind == JsonValueKind.Number && modeEl.TryGetInt32(out modeInt))
        {
            return true;
        }

        return false;
    }

    private static LiveGameplayTelemetry ParseGosumemory(JsonElement root, JsonElement gpEl, string sourceName)
    {
        var stateNum = 0;
        var modeInt = GetInt(gpEl, "gameMode");
        double ssPp = 0, pp99 = 0, pp98 = 0, pp95 = 0;
        double liveStars = 0, totalStars = 0;
        int keyCount = 0;
        var activeMods = string.Empty;

        if (root.TryGetProperty("menu", out var menuEl) && menuEl.ValueKind == JsonValueKind.Object)
        {
            stateNum = GetInt(menuEl, "state");
            if (modeInt == 0 && menuEl.TryGetProperty("gameMode", out _))
                modeInt = GetInt(menuEl, "gameMode");
            if (menuEl.TryGetProperty("pp", out var mppEl) && mppEl.ValueKind == JsonValueKind.Object)
            {
                ssPp = GetDouble(mppEl, "100");
                pp99 = GetDouble(mppEl, "99");
                pp98 = GetDouble(mppEl, "98");
                pp95 = GetDouble(mppEl, "95");
            }
            if (menuEl.TryGetProperty("mods", out var mmEl) && mmEl.ValueKind == JsonValueKind.Object)
            {
                activeMods = GetString(mmEl, "str");
                if (string.Equals(activeMods, "NM", StringComparison.OrdinalIgnoreCase))
                    activeMods = string.Empty;
            }
            if (menuEl.TryGetProperty("bm", out var bmEl) && bmEl.ValueKind == JsonValueKind.Object &&
                bmEl.TryGetProperty("stats", out var bmStEl) && bmStEl.ValueKind == JsonValueKind.Object)
            {
                liveStars = GetDouble(bmStEl, "SR");
                totalStars = GetDouble(bmStEl, "fullSR", "SR");
                if (modeInt == 3)
                    keyCount = (int)Math.Round(GetDouble(bmStEl, "CS"));
            }
        }

        double currentPp = 0, fcPp = 0;
        if (gpEl.TryGetProperty("pp", out var ppEl) && ppEl.ValueKind == JsonValueKind.Object)
        {
            currentPp = GetDouble(ppEl, "current");
            fcPp = GetDouble(ppEl, "fc", "ifFC");
        }

        int combo = 0, maxCombo = 0;
        if (gpEl.TryGetProperty("combo", out var comboEl) && comboEl.ValueKind == JsonValueKind.Object)
        {
            combo = GetInt(comboEl, "current");
            maxCombo = GetInt(comboEl, "max");
        }

        int geki = 0, c300 = 0, katu = 0, c100 = 0, c50 = 0, miss = 0, sb = 0;
        double ur = 0;
        if (gpEl.TryGetProperty("hits", out var hitsEl) && hitsEl.ValueKind == JsonValueKind.Object)
        {
            geki = GetInt(hitsEl, "geki", "300g");
            c300 = GetInt(hitsEl, "300");
            katu = GetInt(hitsEl, "katu", "200");
            c100 = GetInt(hitsEl, "100");
            c50 = GetInt(hitsEl, "50");
            miss = GetInt(hitsEl, "0", "miss");
            sb = GetInt(hitsEl, "sliderBreaks");
            ur = GetDouble(hitsEl, "unstableRate");
        }

        return new LiveGameplayTelemetry
        {
            Connected = true,
            SourceName = sourceName,
            GameState = stateNum,
            ModeInt = modeInt,
            OsuFullscreen = false,
            LiveStars = Math.Round(liveStars > 0 ? liveStars : totalStars, 2),
            TotalStars = Math.Round(totalStars > 0 ? totalStars : liveStars, 2),
            ActiveMods = activeMods,
            KeyCount = keyCount,
            UnstableRate = Math.Round(ur, 1),
            CurrentPp = Math.Round(currentPp, 1),
            FcPp = Math.Round(fcPp, 1),
            SsPp = Math.Round(ssPp, 1),
            Pp99 = Math.Round(pp99, 1),
            Pp98 = Math.Round(pp98, 1),
            Pp95 = Math.Round(pp95, 1),
            Accuracy = Math.Round(GetDouble(gpEl, "accuracy"), 2),
            Combo = combo,
            MaxCombo = maxCombo,
            CountGeki = geki,
            Count300 = c300,
            CountKatu = katu,
            Count100 = c100,
            Count50 = c50,
            CountMiss = miss,
            SliderBreaks = sb,
        };
    }

    private static int GetInt(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number)
            {
                if (v.TryGetInt32(out var i)) return i;
                if (v.TryGetDouble(out var d)) return (int)Math.Round(d);
            }
        }
        return 0;
    }

    private static double GetDouble(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d))
                return d;
        }
        return 0;
    }

    private static string GetString(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _loopCts?.Cancel();
            _loopCts?.Dispose();
            _loopCts = null;
        }
    }
}
