using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed class LiveTelemetryService : IDisposable
{
    private sealed class PreciseHitErrorSnapshot
    {
        public static readonly PreciseHitErrorSnapshot Empty = new([], 0, 0, double.NaN);

        public double[] Errors { get; }
        public double MeanMs { get; }
        public int RawCount { get; }
        public double LastValue { get; }

        public PreciseHitErrorSnapshot(double[] errors, double meanMs, int rawCount, double lastValue)
        {
            Errors = errors;
            MeanMs = meanMs;
            RawCount = rawCount;
            LastValue = lastValue;
        }
    }

    private readonly object _lock = new();
    private static readonly object StrainCacheLock = new();
    private static string _cachedStrainKey = string.Empty;
    private static double[] _cachedStrainPoints = [];
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private bool _enabled;
    private string _baseEndpoint = "http://127.0.0.1:24050";
    private LiveGameplayTelemetry _latest = LiveGameplayTelemetry.Disconnected;
    private volatile bool _isSocketConnected;
    private volatile bool _isPreciseConnected;
    private volatile string _activeSource = string.Empty;
    private volatile PreciseHitErrorSnapshot _preciseHitErrors = PreciseHitErrorSnapshot.Empty;

    public event Action<LiveGameplayTelemetry>? TelemetryUpdated;
    public event Action<bool, string>? ConnectionStateChanged;

    public LiveGameplayTelemetry Latest => _latest;
    public bool IsConnected => _isSocketConnected || _latest.Connected;
    public bool IsPreciseConnected => _isPreciseConnected;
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
        var endpoints = new (string Source, Uri Uri, Uri? PreciseUri)[]
        {
            ("tosu v2", new Uri($"{wsBase}/websocket/v2"), new Uri($"{wsBase}/websocket/v2/precise")),
            ("gosumemory", new Uri($"{wsBase}/ws"), null),
        };

        while (!ct.IsCancellationRequested)
        {
            var connectedAny = false;
            for (var i = 0; i < endpoints.Length; i++)
            {
                var (source, uri, preciseUri) = endpoints[i];
                if (ct.IsCancellationRequested)
                    break;

                try
                {
                    await ConnectAndStreamAsync(source, uri, preciseUri, ct);
                    connectedAny = true;
                    break;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // CRITICAL: If tosu is still booting (ConnectionRefused / connect timeout), DO NOT fall back
                    // to legacy /ws on the same tick — wait and retry /websocket/v2 first so we never get stuck on v1!
                    if (i == 0 && !ShouldFallbackToLegacyEndpoint(ex))
                        break;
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

    private async Task ConnectAndStreamAsync(string sourceName, Uri uri, Uri? preciseUri, CancellationToken ct)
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

        // Launch companion /websocket/v2/precise subscriber for real-time hitErrors in tosu v2
        using var preciseCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task? preciseTask = preciseUri is not null
            ? Task.Run(() => RunPreciseHitErrorLoopAsync(preciseUri, preciseCts.Token))
            : null;

        try
        {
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
                    var preciseSnap = _preciseHitErrors;
                    var parsed = ParseTelemetryJson(
                        json,
                        sourceName,
                        preciseHitErrors: preciseSnap.Errors,
                        preciseMeanMs: preciseSnap.MeanMs,
                        preciseConnected: _isPreciseConnected);

                    if (parsed is not null)
                    {
                        if (!parsed.IsPlayingOrResults && _preciseHitErrors.Errors.Length > 0)
                        {
                            _preciseHitErrors = PreciseHitErrorSnapshot.Empty;
                        }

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
        finally
        {
            preciseCts.Cancel();
            _isPreciseConnected = false;
            _preciseHitErrors = PreciseHitErrorSnapshot.Empty;
            if (preciseTask is not null)
            {
                try { await preciseTask; } catch { }
            }
        }
    }

    private async Task RunPreciseHitErrorLoopAsync(Uri preciseUri, CancellationToken ct)
    {
        var buffer = new byte[32768];
        using var ms = new MemoryStream();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var ws = new ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);

                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connectCts.CancelAfter(TimeSpan.FromSeconds(3));
                await ws.ConnectAsync(preciseUri, connectCts.Token);
                _isPreciseConnected = true;

                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await ws.ReceiveAsync(buffer, ct);
                        if (result.MessageType == WebSocketMessageType.Close)
                            break;

                        if (result.Count > 0)
                            ms.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Close)
                        break;

                    if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0)
                        continue;

                    try
                    {
                        var json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                        var prev = _preciseHitErrors;
                        var next = ParsePreciseSnapshotIfChanged(json, prev);
                        if (!ReferenceEquals(next, prev))
                        {
                            _preciseHitErrors = next;
                        }
                    }
                    catch
                    {
                        // Ignore malformed precise frame
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Companion socket is optional; retry softly without disturbing main telemetry
            }
            finally
            {
                _isPreciseConnected = false;
            }

            try
            {
                await Task.Delay(1500, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private static PreciseHitErrorSnapshot ParsePreciseSnapshotIfChanged(string json, PreciseHitErrorSnapshot prev)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return prev;

        if (!root.TryGetProperty("hitErrors", out var arrEl) || arrEl.ValueKind != JsonValueKind.Array)
            return prev;

        var total = arrEl.GetArrayLength();
        if (total == 0)
            return prev.RawCount == 0 ? prev : PreciseHitErrorSnapshot.Empty;

        var lastRaw = arrEl[total - 1];
        var lastVal = lastRaw.ValueKind == JsonValueKind.Number && lastRaw.TryGetDouble(out var lv) ? lv : double.NaN;
        if (total == prev.RawCount && (double.IsNaN(lastVal) ? double.IsNaN(prev.LastValue) : Math.Abs(lastVal - prev.LastValue) < 0.001))
        {
            return prev;
        }

        var (errors, meanMs) = ParseHitErrorArrayElement(arrEl);
        return new PreciseHitErrorSnapshot(errors, meanMs, total, lastVal);
    }

    public static (double[] Errors, double MeanMs) ParsePreciseHitErrorsJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return ([], 0);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("hitErrors", out var arrEl) ||
            arrEl.ValueKind != JsonValueKind.Array)
        {
            return ([], 0);
        }

        return ParseHitErrorArrayElement(arrEl);
    }

    private void PublishDisconnected()
    {
        var hadConnection = _isSocketConnected || _latest.Connected;
        _isSocketConnected = false;
        _isPreciseConnected = false;
        _preciseHitErrors = PreciseHitErrorSnapshot.Empty;
        _activeSource = string.Empty;
        _latest = LiveGameplayTelemetry.Disconnected;
        TelemetryUpdated?.Invoke(_latest);
        if (hadConnection)
        {
            ConnectionStateChanged?.Invoke(false, string.Empty);
        }
    }

    public static bool ShouldFallbackToLegacyEndpoint(Exception ex)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is OperationCanceledException or TimeoutException)
                return false;

            if (cur is SocketException se &&
                se.SocketErrorCode is SocketError.ConnectionRefused
                    or SocketError.TimedOut
                    or SocketError.HostNotFound
                    or SocketError.NetworkUnreachable
                    or SocketError.ConnectionReset)
            {
                return false;
            }
        }

        // Only fall back to legacy gosumemory /ws when the server actually responded and rejected /websocket/v2 (e.g. HTTP 404)
        return true;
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

    public static LiveGameplayTelemetry? ParseTelemetryJson(
        string json,
        string sourceName = "tosu v2",
        double[]? preciseHitErrors = null,
        double preciseMeanMs = 0,
        bool preciseConnected = false)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        // Detect tosu v2 schema ("state" + "play") vs gosumemory schema ("menu" + "gameplay")
        if (root.TryGetProperty("play", out var playEl) && playEl.ValueKind == JsonValueKind.Object)
        {
            return ParseTosuV2(root, playEl, sourceName, preciseHitErrors, preciseMeanMs, preciseConnected);
        }

        if (root.TryGetProperty("gameplay", out var gpEl) && gpEl.ValueKind == JsonValueKind.Object)
        {
            return ParseGosumemory(root, gpEl, sourceName);
        }

        return null;
    }

    private static LiveGameplayTelemetry ParseTosuV2(
        JsonElement root,
        JsonElement playEl,
        string sourceName,
        double[]? preciseHitErrors,
        double preciseMeanMs,
        bool preciseConnected)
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
        var leaderboardType = string.Empty;
        var leaderboardVisible = false;
        if (root.TryGetProperty("settings", out var sEl) && sEl.ValueKind == JsonValueKind.Object)
        {
            if (sEl.TryGetProperty("resolution", out var resEl) && resEl.ValueKind == JsonValueKind.Object &&
                resEl.TryGetProperty("fullscreen", out var fsEl) &&
                (fsEl.ValueKind == JsonValueKind.True || fsEl.ValueKind == JsonValueKind.False))
            {
                osuFullscreen = fsEl.GetBoolean();
            }

            if (sEl.TryGetProperty("leaderboard", out var lbSetEl) && lbSetEl.ValueKind == JsonValueKind.Object)
            {
                if (lbSetEl.TryGetProperty("visible", out var visEl) && visEl.ValueKind == JsonValueKind.True)
                    leaderboardVisible = true;
                if (lbSetEl.TryGetProperty("type", out var lbTypeEl))
                {
                    leaderboardType = lbTypeEl.ValueKind == JsonValueKind.Object
                        ? GetString(lbTypeEl, "name")
                        : (lbTypeEl.ValueKind == JsonValueKind.String ? (lbTypeEl.GetString() ?? string.Empty) : string.Empty);
                }
            }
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
        long beatmapsetId = 0, beatmapId = 0;
        string beatmapChecksum = string.Empty, beatmapTitle = string.Empty, beatmapArtist = string.Empty,
            beatmapVersion = string.Empty, beatmapMapper = string.Empty;
        int mapCurrentMs = 0, mapLengthMs = 0;
        double mapProgressRatio = 0;

        if (root.TryGetProperty("beatmap", out var bmParent) && bmParent.ValueKind == JsonValueKind.Object)
        {
            beatmapsetId = GetLong(bmParent, "set");
            beatmapId = GetLong(bmParent, "id");
            beatmapChecksum = GetString(bmParent, "checksum");
            beatmapTitle = GetString(bmParent, "title");
            beatmapArtist = GetString(bmParent, "artist");
            beatmapVersion = GetString(bmParent, "version");
            beatmapMapper = GetString(bmParent, "mapper");

            if (bmParent.TryGetProperty("time", out var timeEl) && timeEl.ValueKind == JsonValueKind.Object)
            {
                mapCurrentMs = GetInt(timeEl, "live");
                var firstObj = GetInt(timeEl, "firstObject");
                var lastObj = GetInt(timeEl, "lastObject");
                var mp3Len = GetInt(timeEl, "mp3Length");
                mapLengthMs = lastObj > firstObj ? lastObj : mp3Len;
                if (mapLengthMs > 0)
                {
                    var span = Math.Max(1, mapLengthMs - Math.Max(0, firstObj));
                    mapProgressRatio = Math.Clamp((double)(mapCurrentMs - Math.Max(0, firstObj)) / span, 0.0, 1.0);
                }
            }

            if (bmParent.TryGetProperty("stats", out var bmStatsEl) && bmStatsEl.ValueKind == JsonValueKind.Object)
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
        }

        // Parse and cache normalized 48-point difficulty strain graph from tosu performance.graph
        var strainPoints = ParseStrainPointsCached(root, beatmapChecksum, totalStars);

        // Parse Early / Late hit error array (prefer live /websocket/v2/precise stream in tosu v2, fallback to play.hitErrorArray)
        var (hitErrors, meanHitErrorMs) = ParseHitErrors(playEl);
        if (hitErrors.Length == 0 && (stateNum == 2 || stateNum == 7) && preciseHitErrors is { Length: > 0 })
        {
            hitErrors = preciseHitErrors;
            meanHitErrorMs = preciseMeanMs;
        }
        else if (stateNum != 2 && stateNum != 7)
        {
            hitErrors = [];
            meanHitErrorMs = 0;
        }

        // Parse score, fail flag, live HP, grade, and profile snapshot (for Session Tracker & Country Ranking)
        var isFailed = playEl.TryGetProperty("failed", out var failedEl) && failedEl.ValueKind == JsonValueKind.True;
        var healthHp = -1.0;
        if (playEl.TryGetProperty("healthBar", out var hpEl) && hpEl.ValueKind == JsonValueKind.Object)
        {
            if (hpEl.TryGetProperty("normal", out var normEl) && normEl.ValueKind == JsonValueKind.Number && normEl.TryGetDouble(out var normHp))
                healthHp = normHp;
            else if (hpEl.TryGetProperty("smooth", out var smEl) && smEl.ValueKind == JsonValueKind.Number && smEl.TryGetDouble(out var smHp))
                healthHp = smHp;
        }
        var score = GetLong(activeScoreEl, "score");
        var grade = string.Empty;
        if (activeScoreEl.TryGetProperty("rank", out var rankEl))
        {
            grade = rankEl.ValueKind == JsonValueKind.Object
                ? GetString(rankEl, "current")
                : (rankEl.ValueKind == JsonValueKind.String ? (rankEl.GetString() ?? string.Empty) : string.Empty);
        }

        string profileName = string.Empty;
        string profileCountryCode = string.Empty;
        double profilePp = 0;
        int profileGlobalRank = 0, profileModeInt = modeInt;
        if (root.TryGetProperty("profile", out var profEl) && profEl.ValueKind == JsonValueKind.Object)
        {
            profileName = GetString(profEl, "name");
            profilePp = GetDouble(profEl, "pp");
            profileGlobalRank = GetInt(profEl, "globalRank");
            if (TryReadModeNumber(profEl, out var pm))
                profileModeInt = pm;

            if (profEl.TryGetProperty("countryCode", out var ccEl))
            {
                profileCountryCode = ccEl.ValueKind == JsonValueKind.Object
                    ? GetString(ccEl, "name")
                    : (ccEl.ValueKind == JsonValueKind.String ? (ccEl.GetString() ?? string.Empty) : string.Empty);
                profileCountryCode = profileCountryCode.Trim().ToUpperInvariant();
                if (profileCountryCode.Length != 2)
                    profileCountryCode = string.Empty;
            }
        }

        var playerNameForMatch = !string.IsNullOrWhiteSpace(profileName)
            ? profileName
            : GetString(playEl, "playerName");
        var (inGameRank, inGameScore, lbSlots) = ParseTosuLeaderboard(root, playerNameForMatch);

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
            PreciseConnected = preciseConnected,
            SourceName = sourceName,
            GameState = stateNum,
            ModeInt = modeInt,
            OsuFullscreen = osuFullscreen,
            BeatmapsetId = beatmapsetId,
            BeatmapId = beatmapId,
            BeatmapChecksum = beatmapChecksum,
            BeatmapTitle = beatmapTitle,
            BeatmapArtist = beatmapArtist,
            BeatmapVersion = beatmapVersion,
            BeatmapMapper = beatmapMapper,
            MapCurrentMs = mapCurrentMs,
            MapLengthMs = mapLengthMs,
            MapProgressRatio = Math.Round(mapProgressRatio, 4),
            StrainPoints = strainPoints,
            HitErrors = hitErrors,
            MeanHitErrorMs = Math.Round(meanHitErrorMs, 1),
            IsFailed = isFailed,
            HealthHp = healthHp >= 0 ? Math.Round(healthHp, 2) : -1,
            Score = score,
            Grade = grade,
            ProfileName = profileName,
            ProfileCountryCode = profileCountryCode,
            ProfilePp = Math.Round(profilePp, 1),
            ProfileGlobalRank = profileGlobalRank,
            ProfileModeInt = profileModeInt,
            LeaderboardType = leaderboardType,
            LeaderboardVisible = leaderboardVisible,
            InGameRank = inGameRank,
            InGameScore = inGameScore,
            InGameLeaderboardSlots = lbSlots,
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

    private static (int InGameRank, long InGameScore, List<TosuLeaderboardSlot> Slots) ParseTosuLeaderboard(
        JsonElement root,
        string currentPlayerName)
    {
        if (!root.TryGetProperty("leaderboard", out var lbEl))
            return (0, 0, []);

        var slots = new List<TosuLeaderboardSlot>();
        int myRank = 0;
        long myScore = 0;

        if (lbEl.ValueKind == JsonValueKind.Array)
        {
            var idx = 0;
            foreach (var item in lbEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                idx++;
                var slot = ParseSingleLeaderboardSlot(item, idx, currentPlayerName);
                slots.Add(slot);
                if (slot.IsCurrentPlayer && slot.Position > 0)
                {
                    myRank = slot.Position;
                    myScore = slot.Score;
                }
            }
        }
        else if (lbEl.ValueKind == JsonValueKind.Object)
        {
            if (lbEl.TryGetProperty("ourplayer", out var ourEl) && ourEl.ValueKind == JsonValueKind.Object)
            {
                myRank = GetInt(ourEl, "position");
                myScore = GetLong(ourEl, "score");
            }

            if (lbEl.TryGetProperty("slots", out var slotsEl) && slotsEl.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var item in slotsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    idx++;
                    var slot = ParseSingleLeaderboardSlot(item, idx, currentPlayerName);
                    slots.Add(slot);
                    if (myRank <= 0 && slot.IsCurrentPlayer && slot.Position > 0)
                    {
                        myRank = slot.Position;
                        myScore = slot.Score;
                    }
                }
            }
        }

        return (myRank, myScore, slots);
    }

    private static TosuLeaderboardSlot ParseSingleLeaderboardSlot(JsonElement item, int fallbackPos, string currentPlayerName)
    {
        var pos = GetInt(item, "position");
        if (pos <= 0) pos = fallbackPos;
        var name = GetString(item, "name");
        var score = GetLong(item, "score");

        var combo = 0;
        var maxCombo = 0;
        if (item.TryGetProperty("combo", out var cEl))
        {
            if (cEl.ValueKind == JsonValueKind.Object)
            {
                combo = GetInt(cEl, "current");
                maxCombo = GetInt(cEl, "max");
            }
            else if (cEl.ValueKind == JsonValueKind.Number)
            {
                combo = cEl.GetInt32();
                maxCombo = GetInt(item, "maxCombo");
            }
        }

        var mods = string.Empty;
        if (item.TryGetProperty("mods", out var mEl))
        {
            mods = mEl.ValueKind == JsonValueKind.Object
                ? GetString(mEl, "name")
                : (mEl.ValueKind == JsonValueKind.String ? (mEl.GetString() ?? string.Empty) : string.Empty);
        }
        if (string.Equals(mods, "NM", StringComparison.OrdinalIgnoreCase))
            mods = string.Empty;

        var isMe = !string.IsNullOrWhiteSpace(currentPlayerName) &&
                   string.Equals(name, currentPlayerName, StringComparison.OrdinalIgnoreCase);

        return new TosuLeaderboardSlot
        {
            Position = pos,
            Name = name,
            Score = score,
            Combo = combo,
            MaxCombo = maxCombo,
            Mods = mods,
            Accuracy = Math.Round(GetDouble(item, "accuracy"), 2),
            IsCurrentPlayer = isMe,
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
        long beatmapsetId = 0, beatmapId = 0;
        string beatmapChecksum = string.Empty, beatmapTitle = string.Empty, beatmapArtist = string.Empty,
            beatmapVersion = string.Empty, beatmapMapper = string.Empty;
        int mapCurrentMs = 0, mapLengthMs = 0;
        double mapProgressRatio = 0;
        double[] strainPoints = [];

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
                if (mppEl.TryGetProperty("strains", out var strainsEl) && strainsEl.ValueKind == JsonValueKind.Array)
                {
                    strainPoints = NormalizeFlatStrains(strainsEl);
                }
            }
            if (menuEl.TryGetProperty("mods", out var mmEl) && mmEl.ValueKind == JsonValueKind.Object)
            {
                activeMods = GetString(mmEl, "str");
                if (string.Equals(activeMods, "NM", StringComparison.OrdinalIgnoreCase))
                    activeMods = string.Empty;
            }
            if (menuEl.TryGetProperty("bm", out var bmEl) && bmEl.ValueKind == JsonValueKind.Object)
            {
                beatmapId = GetLong(bmEl, "id");
                beatmapsetId = GetLong(bmEl, "set");
                beatmapChecksum = GetString(bmEl, "md5");

                if (bmEl.TryGetProperty("metadata", out var metaEl) && metaEl.ValueKind == JsonValueKind.Object)
                {
                    beatmapTitle = GetString(metaEl, "title", "titleOriginal");
                    beatmapArtist = GetString(metaEl, "artist", "artistOriginal");
                    beatmapVersion = GetString(metaEl, "difficulty");
                    beatmapMapper = GetString(metaEl, "mapper");
                }

                if (bmEl.TryGetProperty("time", out var timeEl) && timeEl.ValueKind == JsonValueKind.Object)
                {
                    mapCurrentMs = GetInt(timeEl, "current");
                    var firstObj = GetInt(timeEl, "firstObj");
                    var fullLen = GetInt(timeEl, "full");
                    var mp3Len = GetInt(timeEl, "mp3");
                    mapLengthMs = fullLen > firstObj ? fullLen : mp3Len;
                    if (mapLengthMs > 0)
                    {
                        var span = Math.Max(1, mapLengthMs - Math.Max(0, firstObj));
                        mapProgressRatio = Math.Clamp((double)(mapCurrentMs - Math.Max(0, firstObj)) / span, 0.0, 1.0);
                    }
                }

                if (bmEl.TryGetProperty("stats", out var bmStEl) && bmStEl.ValueKind == JsonValueKind.Object)
                {
                    liveStars = GetDouble(bmStEl, "SR");
                    totalStars = GetDouble(bmStEl, "fullSR", "SR");
                    if (modeInt == 3)
                        keyCount = (int)Math.Round(GetDouble(bmStEl, "CS"));
                }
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

        var score = GetLong(gpEl, "score");
        var profileName = GetString(gpEl, "name");
        var grade = string.Empty;
        var healthHp = -1.0;
        if (gpEl.TryGetProperty("hp", out var gHpEl) && gHpEl.ValueKind == JsonValueKind.Object)
        {
            if (gHpEl.TryGetProperty("normal", out var nEl) && nEl.ValueKind == JsonValueKind.Number && nEl.TryGetDouble(out var nHp))
                healthHp = nHp;
            else if (gHpEl.TryGetProperty("smooth", out var sEl2) && sEl2.ValueKind == JsonValueKind.Number && sEl2.TryGetDouble(out var sHp))
                healthHp = sHp;
        }

        int geki = 0, c300 = 0, katu = 0, c100 = 0, c50 = 0, miss = 0, sb = 0;
        double ur = 0;
        double[] hitErrors = [];
        double meanHitErrorMs = 0;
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
            (hitErrors, meanHitErrorMs) = ParseHitErrors(hitsEl);
            if (hitsEl.TryGetProperty("grade", out var gradeEl) && gradeEl.ValueKind == JsonValueKind.Object)
            {
                grade = GetString(gradeEl, "current");
            }
        }

        return new LiveGameplayTelemetry
        {
            Connected = true,
            SourceName = sourceName,
            GameState = stateNum,
            ModeInt = modeInt,
            OsuFullscreen = false,
            BeatmapsetId = beatmapsetId,
            BeatmapId = beatmapId,
            BeatmapChecksum = beatmapChecksum,
            BeatmapTitle = beatmapTitle,
            BeatmapArtist = beatmapArtist,
            BeatmapVersion = beatmapVersion,
            BeatmapMapper = beatmapMapper,
            MapCurrentMs = mapCurrentMs,
            MapLengthMs = mapLengthMs,
            MapProgressRatio = Math.Round(mapProgressRatio, 4),
            StrainPoints = strainPoints,
            HitErrors = hitErrors,
            MeanHitErrorMs = Math.Round(meanHitErrorMs, 1),
            HealthHp = healthHp >= 0 ? Math.Round(healthHp, 2) : -1,
            Score = score,
            Grade = grade,
            ProfileName = profileName,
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

    private static double[] NormalizeFlatStrains(JsonElement arrEl)
    {
        var rawLen = arrEl.GetArrayLength();
        if (rawLen < 4)
            return [];

        var vals = new double[rawLen];
        var anyPos = false;
        var idx = 0;
        foreach (var item in arrEl.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var v) && v > 0)
            {
                vals[idx] = v;
                anyPos = true;
            }
            idx++;
        }

        if (!anyPos)
            return [];

        const int targetBuckets = 48;
        var buckets = new double[targetBuckets];
        double maxVal = 0.0001;
        for (var b = 0; b < targetBuckets; b++)
        {
            var start = (int)Math.Floor((double)b * rawLen / targetBuckets);
            var end = Math.Clamp((int)Math.Ceiling((double)(b + 1) * rawLen / targetBuckets), start + 1, rawLen);
            double sum = 0, peak = 0;
            for (var i = start; i < end; i++)
            {
                sum += vals[i];
                if (vals[i] > peak) peak = vals[i];
            }
            var v = (sum / (end - start)) * 0.45 + peak * 0.55;
            buckets[b] = v;
            if (v > maxVal) maxVal = v;
        }
        for (var b = 0; b < targetBuckets; b++)
            buckets[b] = Math.Round(Math.Clamp(buckets[b] / maxVal, 0.0, 1.0), 3);

        return buckets;
    }

    private static double[] ParseStrainPointsCached(JsonElement root, string checksum, double totalStars)
    {
        if (!root.TryGetProperty("performance", out var perfEl) || perfEl.ValueKind != JsonValueKind.Object ||
            !perfEl.TryGetProperty("graph", out var graphEl) || graphEl.ValueKind != JsonValueKind.Object ||
            !graphEl.TryGetProperty("series", out var seriesEl) || seriesEl.ValueKind != JsonValueKind.Array ||
            seriesEl.GetArrayLength() == 0)
        {
            return [];
        }

        // Determine maximum data length across all series (some modes place primary strains in non-zero index)
        var rawLen = 0;
        foreach (var s in seriesEl.EnumerateArray())
        {
            if (s.TryGetProperty("data", out var dArr) && dArr.ValueKind == JsonValueKind.Array)
            {
                var len = dArr.GetArrayLength();
                if (len > rawLen) rawLen = len;
            }
        }

        if (rawLen < 4)
            return [];

        var cacheKey = $"{checksum}:{rawLen}:{Math.Round(totalStars, 2)}";
        lock (StrainCacheLock)
        {
            if (string.Equals(_cachedStrainKey, cacheKey, StringComparison.Ordinal) && _cachedStrainPoints.Length > 0)
                return _cachedStrainPoints;
        }

        var combined = new double[rawLen];
        var anyPositive = false;
        foreach (var s in seriesEl.EnumerateArray())
        {
            if (!s.TryGetProperty("data", out var dArr) || dArr.ValueKind != JsonValueKind.Array)
                continue;

            var idx = 0;
            foreach (var item in dArr.EnumerateArray())
            {
                if (idx >= rawLen) break;
                if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var v) && v > 0)
                {
                    combined[idx] += v;
                    anyPositive = true;
                }
                idx++;
            }
        }

        if (!anyPositive)
            return [];

        // Downsample into 48 crisp buckets using peak-weighted average so spikes stay visible
        const int targetBuckets = 48;
        var buckets = new double[targetBuckets];
        double maxVal = 0.0001;

        for (var b = 0; b < targetBuckets; b++)
        {
            var start = (int)Math.Floor((double)b * rawLen / targetBuckets);
            var end = (int)Math.Ceiling((double)(b + 1) * rawLen / targetBuckets);
            end = Math.Clamp(end, start + 1, rawLen);

            double sum = 0;
            double peak = 0;
            var count = 0;
            for (var i = start; i < end; i++)
            {
                var v = combined[i];
                sum += v;
                if (v > peak) peak = v;
                count++;
            }

            var val = count > 0 ? (sum / count * 0.45 + peak * 0.55) : 0;
            buckets[b] = val;
            if (val > maxVal) maxVal = val;
        }

        for (var b = 0; b < targetBuckets; b++)
        {
            buckets[b] = Math.Round(Math.Clamp(buckets[b] / maxVal, 0.0, 1.0), 3);
        }

        lock (StrainCacheLock)
        {
            _cachedStrainKey = cacheKey;
            _cachedStrainPoints = buckets;
        }

        return buckets;
    }

    private static (double[] Errors, double MeanMs) ParseHitErrors(JsonElement containerEl)
    {
        if (containerEl.TryGetProperty("hitErrorArray", out var arrEl) && arrEl.ValueKind == JsonValueKind.Array)
            return ParseHitErrorArrayElement(arrEl);

        if (containerEl.TryGetProperty("hitErrors", out var arrEl2) && arrEl2.ValueKind == JsonValueKind.Array)
            return ParseHitErrorArrayElement(arrEl2);

        return ([], 0);
    }

    private static (double[] Errors, double MeanMs) ParseHitErrorArrayElement(JsonElement arrEl)
    {
        var total = arrEl.GetArrayLength();
        if (total == 0)
            return ([], 0);

        const int maxKeep = 32;
        var start = Math.Max(0, total - maxKeep);
        var list = new List<double>(Math.Min(total, maxKeep));
        double sum = 0;

        for (var i = start; i < total; i++)
        {
            var item = arrEl[i];
            if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var v) && Math.Abs(v) <= 250)
            {
                list.Add(Math.Round(v, 1));
                sum += v;
            }
        }

        return list.Count > 0 ? (list.ToArray(), sum / list.Count) : ([], 0);
    }

    private static long GetLong(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number)
            {
                if (v.TryGetInt64(out var l)) return l;
                if (v.TryGetDouble(out var d)) return (long)Math.Round(d);
            }
        }
        return 0;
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
