using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed class CountryRankingService : IDisposable
{
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0 Safari/537.36 OsuBeatOverlay/1.3";

    private sealed record CachedScoreList(DateTimeOffset FetchedAtUtc, List<BeatmapRankScoreEntry> Scores);

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly ConcurrentDictionary<string, CachedScoreList> _cache = new();
    private readonly ConcurrentDictionary<long, string> _hudCountryBadgeByBeatmap = new();

    public CountryRankingService(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
                AllowAutoRedirect = true,
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(12),
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            _ownsHttp = true;
        }
    }

    public string? GetCachedHudBadge(long beatmapId) =>
        beatmapId > 0 && _hudCountryBadgeByBeatmap.TryGetValue(beatmapId, out var badge) ? badge : null;

    public async Task<BeatmapCountryRankingResult> GetBeatmapCountryRankingAsync(
        BeatmapCountryRankingRequest request,
        string osuDirectory,
        LiveGameplayTelemetry? telemetry = null,
        CancellationToken ct = default,
        ILocalLibraryService? library = null)
    {
        var normalizedMode = OsuProfileService.NormalizeModeOrNull(request.Mode) ?? "osu";
        var modeInt = ModeStringToInt(normalizedMode);
        var countryCode = NormalizeCountryCode(request.CountryCode);
        var username = request.Username?.Trim() ?? string.Empty;

        if (request.BeatmapId <= 0)
        {
            return new BeatmapCountryRankingResult
            {
                BeatmapId = request.BeatmapId,
                BeatmapsetId = request.BeatmapsetId,
                Mode = normalizedMode,
                ModeInt = modeInt,
                CountryCode = countryCode,
                ClassicOnly = request.ClassicOnly,
                Error = "Chưa chọn độ khó beatmap hợp lệ.",
            };
        }

        List<BeatmapRankScoreEntry> globalScores;
        string? fetchError = null;
        try
        {
            globalScores = await FetchPublicTop50Async(request.BeatmapId, normalizedMode, request.ClassicOnly, request.ForceRefresh, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            globalScores = [];
            fetchError = $"Không thể tải BXH từ osu.ppy.sh: {ex.Message}";
        }

        // Lookup user's own local PB from osu! scores.db (Stable) or client.realm (Lazer)
        LocalRecentPlayItem? localPb = null;
        if (library is not null)
        {
            localPb = await Task.Run(
                () => library.FindBestLocalScoreForBeatmap(
                    request.BeatmapId,
                    request.BeatmapChecksum,
                    modeInt,
                    username),
                ct);
        }
        else if (!string.IsNullOrWhiteSpace(osuDirectory))
        {
            localPb = await Task.Run(
                () => LocalRecentPlaysService.FindBestLocalScoreForBeatmap(
                    osuDirectory,
                    request.BeatmapId,
                    request.BeatmapChecksum,
                    modeInt,
                    username),
                ct);
        }

        var result = BuildCountryRankingResult(
            request: request,
            normalizedMode: normalizedMode,
            modeInt: modeInt,
            countryCode: countryCode,
            username: username,
            globalScores: globalScores,
            localPb: localPb,
            telemetry: telemetry,
            fetchError: fetchError);

        if (result.MyCountryRank is > 0)
        {
            _hudCountryBadgeByBeatmap[request.BeatmapId] = $"{result.CountryCode} #{result.MyCountryRank.Value}";
        }

        return result;
    }

    private async Task<List<BeatmapRankScoreEntry>> FetchPublicTop50Async(
        long beatmapId,
        string mode,
        bool classicOnly,
        bool forceRefresh,
        CancellationToken ct)
    {
        var cacheKey = $"{beatmapId}:{mode}:{(classicOnly ? 1 : 0)}";
        if (!forceRefresh &&
            _cache.TryGetValue(cacheKey, out var cached) &&
            (DateTimeOffset.UtcNow - cached.FetchedAtUtc).TotalSeconds < 60)
        {
            return cached.Scores;
        }

        var legacyFlag = classicOnly ? "1" : "0";
        var url = $"https://osu.ppy.sh/beatmaps/{beatmapId}/scores?mode={Uri.EscapeDataString(mode)}&legacy_only={legacyFlag}";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Accept", "application/json");
        using var resp = await _http.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return [];

        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var parsed = ParseBeatmapScoresJson(doc.RootElement, classicOnly);
        _cache[cacheKey] = new CachedScoreList(DateTimeOffset.UtcNow, parsed);
        return parsed;
    }

    public static List<BeatmapRankScoreEntry> ParseBeatmapScoresJson(JsonElement root, bool classicOnly = true)
    {
        var list = new List<BeatmapRankScoreEntry>();
        JsonElement arrEl;
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("scores", out var sEl) &&
            sEl.ValueKind == JsonValueKind.Array)
        {
            arrEl = sEl;
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            arrEl = root;
        }
        else
        {
            return list;
        }

        var rankIdx = 0;
        foreach (var el in arrEl.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            rankIdx++;

            var userEl = el.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object ? u : default;
            var userId = GetLong(el, "user_id");
            if (userId <= 0 && userEl.ValueKind == JsonValueKind.Object)
                userId = GetLong(userEl, "id");

            var username = userEl.ValueKind == JsonValueKind.Object ? GetString(userEl, "username") : $"User #{userId}";
            var avatarUrl = userEl.ValueKind == JsonValueKind.Object ? GetString(userEl, "avatar_url") : string.Empty;
            if (string.IsNullOrWhiteSpace(avatarUrl) && userId > 0)
                avatarUrl = $"https://a.ppy.sh/{userId}";

            var countryCode = userEl.ValueKind == JsonValueKind.Object
                ? GetString(userEl, "country_code").Trim().ToUpperInvariant()
                : string.Empty;
            var countryName = string.Empty;
            if (userEl.ValueKind == JsonValueKind.Object &&
                userEl.TryGetProperty("country", out var cEl) &&
                cEl.ValueKind == JsonValueKind.Object)
            {
                countryName = GetString(cEl, "name");
                if (string.IsNullOrWhiteSpace(countryCode))
                    countryCode = GetString(cEl, "code").Trim().ToUpperInvariant();
            }

            long scoreVal = classicOnly
                ? FirstPositive(GetLong(el, "classic_total_score"), GetLong(el, "legacy_total_score"), GetLong(el, "total_score"), GetLong(el, "score"))
                : FirstPositive(GetLong(el, "total_score"), GetLong(el, "classic_total_score"), GetLong(el, "legacy_total_score"), GetLong(el, "score"));

            var rawAcc = GetDouble(el, "accuracy");
            var accPct = rawAcc <= 1.0001 ? Math.Round(rawAcc * 100.0, 2) : Math.Round(rawAcc, 2);

            double? pp = el.TryGetProperty("pp", out var ppEl) && ppEl.ValueKind == JsonValueKind.Number
                ? Math.Round(ppEl.GetDouble(), 1)
                : null;

            var mods = new List<string>();
            if (el.TryGetProperty("mods", out var modsEl) && modsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in modsEl.EnumerateArray())
                {
                    var acronym = m.ValueKind == JsonValueKind.String
                        ? m.GetString()
                        : (m.ValueKind == JsonValueKind.Object ? GetString(m, "acronym") : null);
                    if (!string.IsNullOrWhiteSpace(acronym) && !string.Equals(acronym, "CL", StringComparison.OrdinalIgnoreCase))
                        mods.Add(acronym);
                }
            }

            int cGeki = 0, c300 = 0, cKatu = 0, c100 = 0, c50 = 0, cMiss = 0;
            if (el.TryGetProperty("statistics", out var statsEl) && statsEl.ValueKind == JsonValueKind.Object)
            {
                cGeki = GetInt(statsEl, "perfect", "count_geki");
                c300 = GetInt(statsEl, "great", "count_300");
                cKatu = GetInt(statsEl, "good", "count_katu");
                c100 = GetInt(statsEl, "ok", "count_100");
                c50 = GetInt(statsEl, "meh", "count_50");
                cMiss = GetInt(statsEl, "miss", "count_miss");
            }

            list.Add(new BeatmapRankScoreEntry
            {
                GlobalRank = rankIdx,
                CountryRank = 0,
                UserId = userId,
                Username = username,
                AvatarUrl = avatarUrl,
                CountryCode = countryCode,
                CountryName = countryName,
                Score = scoreVal,
                Accuracy = accPct,
                Pp = pp,
                MaxCombo = GetInt(el, "max_combo"),
                Rank = NormalizeGrade(GetString(el, "rank")),
                Mods = mods,
                CountGeki = cGeki,
                Count300 = c300,
                CountKatu = cKatu,
                Count100 = c100,
                Count50 = c50,
                CountMiss = cMiss,
                EndedAt = GetString(el, "ended_at", "created_at"),
                SourceTag = "online",
            });
        }

        return list;
    }

    public static BeatmapCountryRankingResult BuildCountryRankingResult(
        BeatmapCountryRankingRequest request,
        string normalizedMode,
        int modeInt,
        string countryCode,
        string username,
        List<BeatmapRankScoreEntry> globalScores,
        LocalRecentPlayItem? localPb,
        LiveGameplayTelemetry? telemetry,
        string? fetchError = null)
    {
        // Clone entries so shared cached list is never mutated by per-user IsCurrentUser flags
        var globalCloned = globalScores.Select(CloneEntry).ToList();
        var countryCloned = new List<BeatmapRankScoreEntry>();

        BeatmapRankScoreEntry? matchedInGlobal = null;
        var cRank = 0;
        foreach (var entry in globalCloned)
        {
            var isMe = !string.IsNullOrWhiteSpace(username) &&
                       string.Equals(entry.Username, username, StringComparison.OrdinalIgnoreCase);
            entry.IsCurrentUser = isMe;
            if (isMe && matchedInGlobal is null)
                matchedInGlobal = entry;

            if (string.Equals(entry.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase))
            {
                cRank++;
                entry.CountryRank = cRank;
                countryCloned.Add(entry);
            }
        }

        // Check if tosu has live in-game Country leaderboard data for this exact beatmap (Supporter in-game Country tab)
        var hasTosuCountry = telemetry is not null &&
                             telemetry.Connected &&
                             telemetry.BeatmapId == request.BeatmapId &&
                             string.Equals(telemetry.LeaderboardType, "country", StringComparison.OrdinalIgnoreCase) &&
                             (telemetry.InGameRank > 0 || telemetry.InGameLeaderboardSlots.Count > 0) &&
                             (string.IsNullOrWhiteSpace(telemetry.ProfileCountryCode) ||
                              string.Equals(telemetry.ProfileCountryCode, countryCode, StringComparison.OrdinalIgnoreCase));

        var source = "osu-public-top50";
        if (hasTosuCountry && telemetry is not null)
        {
            // When osu! in-game leaderboard is set to Country (Supporter), tosu gives the FULL country leaderboard slots
            if (telemetry.InGameLeaderboardSlots.Count > countryCloned.Count)
            {
                source = countryCloned.Count > 0 ? "mixed" : "tosu-ingame-country";
                var enriched = new List<BeatmapRankScoreEntry>(telemetry.InGameLeaderboardSlots.Count);
                foreach (var slot in telemetry.InGameLeaderboardSlots)
                {
                    var existing = globalCloned.FirstOrDefault(g =>
                        string.Equals(g.Username, slot.Name, StringComparison.OrdinalIgnoreCase));
                    var isMe = slot.IsCurrentPlayer ||
                               (!string.IsNullOrWhiteSpace(username) &&
                                string.Equals(slot.Name, username, StringComparison.OrdinalIgnoreCase));
                    enriched.Add(new BeatmapRankScoreEntry
                    {
                        GlobalRank = existing?.GlobalRank ?? 0,
                        CountryRank = slot.Position,
                        UserId = existing?.UserId ?? 0,
                        Username = slot.Name,
                        AvatarUrl = existing?.AvatarUrl ?? string.Empty,
                        CountryCode = countryCode,
                        CountryName = existing?.CountryName ?? string.Empty,
                        Score = slot.Score > 0 ? slot.Score : (existing?.Score ?? 0),
                        Accuracy = slot.Accuracy > 0 ? slot.Accuracy : (existing?.Accuracy ?? 0),
                        Pp = existing?.Pp,
                        MaxCombo = slot.MaxCombo > 0 ? slot.MaxCombo : (existing?.MaxCombo ?? 0),
                        Rank = existing?.Rank ?? "A",
                        Mods = !string.IsNullOrWhiteSpace(slot.Mods)
                            ? SplitModsString(slot.Mods)
                            : (existing?.Mods ?? []),
                        EndedAt = existing?.EndedAt ?? string.Empty,
                        IsCurrentUser = isMe,
                        SourceTag = existing is not null ? "online" : "tosu",
                    });
                }
                countryCloned = enriched;
            }
        }

        BeatmapRankScoreEntry? myBest = null;
        int? myCountryRank = null;
        int? myGlobalRank = null;
        var myRankSource = "not_played";

        var matchedInCountry = countryCloned.FirstOrDefault(c => c.IsCurrentUser);
        if (matchedInCountry is not null)
        {
            myBest = matchedInCountry;
            myCountryRank = matchedInCountry.CountryRank > 0 ? matchedInCountry.CountryRank : null;
            myGlobalRank = matchedInCountry.GlobalRank > 0 ? matchedInCountry.GlobalRank : null;
            myRankSource = matchedInCountry.SourceTag == "tosu" ? "tosu_ingame_country" : "top50_match";
        }
        else if (matchedInGlobal is not null)
        {
            myBest = matchedInGlobal;
            myGlobalRank = matchedInGlobal.GlobalRank;
            myRankSource = "top50_match";
        }
        else if (hasTosuCountry && telemetry is not null && telemetry.InGameRank > 0)
        {
            myCountryRank = telemetry.InGameRank;
            myRankSource = "tosu_ingame_country";
            myBest = new BeatmapRankScoreEntry
            {
                CountryRank = telemetry.InGameRank,
                Username = !string.IsNullOrWhiteSpace(username) ? username : telemetry.ProfileName,
                CountryCode = countryCode,
                Score = telemetry.InGameScore > 0 ? telemetry.InGameScore : (localPb?.Score ?? 0),
                Accuracy = localPb?.Accuracy ?? 0,
                MaxCombo = localPb?.MaxCombo ?? 0,
                Rank = localPb?.Rank ?? "A",
                Mods = localPb?.Mods ?? [],
                IsCurrentUser = true,
                SourceTag = "tosu",
            };
        }
        else if (localPb is not null)
        {
            myRankSource = "local_pb";
            myBest = new BeatmapRankScoreEntry
            {
                Username = !string.IsNullOrWhiteSpace(localPb.PlayerName) ? localPb.PlayerName : username,
                CountryCode = countryCode,
                Score = localPb.Score,
                Accuracy = localPb.Accuracy,
                MaxCombo = localPb.MaxCombo,
                Rank = NormalizeGrade(localPb.Rank),
                Mods = localPb.Mods,
                CountGeki = localPb.CountGeki,
                Count300 = localPb.Count300,
                CountKatu = localPb.CountKatu,
                Count100 = localPb.Count100,
                Count50 = localPb.Count50,
                CountMiss = localPb.CountMiss,
                EndedAt = localPb.PlayedAt,
                IsCurrentUser = true,
                SourceTag = "local",
            };
        }

        // Compute score gap to next target in country + Top 50 global cutoff
        long? pointsToNextCountry = null;
        string? nextTargetName = null;
        int? nextTargetRank = null;
        long? top50Cutoff = globalCloned.Count > 0 ? globalCloned[^1].Score : null;
        long? pointsToTop50 = null;

        if (myBest is not null && myBest.Score > 0)
        {
            if (myCountryRank is > 1)
            {
                var above = countryCloned.FirstOrDefault(c => c.CountryRank == myCountryRank.Value - 1);
                if (above is not null && above.Score >= myBest.Score)
                {
                    pointsToNextCountry = Math.Max(1, above.Score - myBest.Score + 1);
                    nextTargetName = above.Username;
                    nextTargetRank = above.CountryRank;
                }
            }
            else if (myCountryRank is null && countryCloned.Count > 0)
            {
                // Find the lowest-ranked country entry still above our local score (or #1 if we're close)
                var target = countryCloned.LastOrDefault(c => c.Score > myBest.Score);
                if (target is not null)
                {
                    pointsToNextCountry = target.Score - myBest.Score + 1;
                    nextTargetName = target.Username;
                    nextTargetRank = target.CountryRank;
                }
            }

            if (myGlobalRank is null && top50Cutoff.HasValue && top50Cutoff.Value >= myBest.Score)
            {
                pointsToTop50 = top50Cutoff.Value - myBest.Score + 1;
            }
        }

        return new BeatmapCountryRankingResult
        {
            BeatmapId = request.BeatmapId,
            BeatmapsetId = request.BeatmapsetId,
            Title = telemetry is not null && telemetry.BeatmapId == request.BeatmapId
                ? telemetry.BeatmapTitle
                : (localPb?.Title ?? string.Empty),
            Artist = telemetry is not null && telemetry.BeatmapId == request.BeatmapId
                ? telemetry.BeatmapArtist
                : (localPb?.Artist ?? string.Empty),
            Version = telemetry is not null && telemetry.BeatmapId == request.BeatmapId
                ? telemetry.BeatmapVersion
                : (localPb?.Version ?? string.Empty),
            Mode = normalizedMode,
            ModeInt = modeInt,
            CountryCode = countryCode,
            ClassicOnly = request.ClassicOnly,
            Source = source,
            TotalGlobalFetched = globalCloned.Count,
            CountryScores = countryCloned,
            GlobalScores = globalCloned,
            MyBestScore = myBest,
            MyCountryRank = myCountryRank,
            MyGlobalRank = myGlobalRank,
            MyRankSource = myRankSource,
            PointsToNextCountryRank = pointsToNextCountry,
            NextCountryTargetName = nextTargetName,
            NextCountryTargetRank = nextTargetRank,
            PointsToTop50Global = pointsToTop50,
            Top50CutoffScore = top50Cutoff,
            HasTosuCountryData = hasTosuCountry,
            Error = fetchError,
        };
    }

    public static string NormalizeCountryCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return "VN";
        var cleaned = code.Trim().ToUpperInvariant();
        return cleaned.Length == 2 && char.IsLetter(cleaned[0]) && char.IsLetter(cleaned[1])
            ? cleaned
            : "VN";
    }

    private static int ModeStringToInt(string mode) => mode switch
    {
        "taiko" => 1,
        "fruits" => 2,
        "mania" => 3,
        _ => 0,
    };

    private static string NormalizeGrade(string raw) => raw.ToUpperInvariant() switch
    {
        "X" => "SS",
        "XH" => "SSH",
        "" => "A",
        var other => other,
    };

    private static List<string> SplitModsString(string modsStr)
    {
        var list = new List<string>();
        var cleaned = modsStr.Replace("+", string.Empty).Replace(",", string.Empty).Trim();
        for (var i = 0; i + 1 < cleaned.Length; i += 2)
        {
            var token = cleaned.Substring(i, 2).ToUpperInvariant();
            if (token != "NM" && token != "CL")
                list.Add(token);
        }
        return list;
    }

    private static BeatmapRankScoreEntry CloneEntry(BeatmapRankScoreEntry s) => new()
    {
        GlobalRank = s.GlobalRank,
        CountryRank = s.CountryRank,
        UserId = s.UserId,
        Username = s.Username,
        AvatarUrl = s.AvatarUrl,
        CountryCode = s.CountryCode,
        CountryName = s.CountryName,
        Score = s.Score,
        Accuracy = s.Accuracy,
        Pp = s.Pp,
        MaxCombo = s.MaxCombo,
        Rank = s.Rank,
        Mods = [.. s.Mods],
        CountGeki = s.CountGeki,
        Count300 = s.Count300,
        CountKatu = s.CountKatu,
        Count100 = s.Count100,
        Count50 = s.Count50,
        CountMiss = s.CountMiss,
        EndedAt = s.EndedAt,
        IsCurrentUser = false,
        SourceTag = s.SourceTag,
    };

    private static long FirstPositive(params long[] vals)
    {
        foreach (var v in vals)
        {
            if (v > 0) return v;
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

    private static long GetLong(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var val))
                return val;
        }
        return 0;
    }

    private static int GetInt(JsonElement el, params string[] names) => (int)GetLong(el, names);

    private static double GetDouble(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var val))
                return val;
        }
        return 0;
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
