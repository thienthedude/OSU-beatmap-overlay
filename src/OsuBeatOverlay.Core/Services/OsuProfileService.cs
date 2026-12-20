using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed partial class OsuProfileService : IDisposable
{
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) OsuBeatOverlay/1.0";

    [GeneratedRegex(@"class=""js-react--profile-page[^""]*""[^>]*data-initial-data=""([^""]+)""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ProfileInitialDataRegex();

    [GeneratedRegex(@"data-initial-data=""([^""]+)""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex GenericInitialDataRegex();

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public OsuProfileService(HttpClient? httpClient = null)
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
                Timeout = TimeSpan.FromSeconds(15),
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            _ownsHttp = true;
        }
    }

    public async Task<(OsuUserProfile? Profile, List<OsuScoreItem> Recent, List<OsuScoreItem> Best, string? Error)>
        FetchProfileAsync(
            string usernameOrId,
            string? requestedMode,
            Func<long, bool> isOwned,
            CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(usernameOrId))
            return (null, [], [], null);

        var cleanedUser = usernameOrId.Trim();
        var normalizedMode = NormalizeModeOrNull(requestedMode);

        var profileUrl = normalizedMode is not null
            ? $"https://osu.ppy.sh/users/{Uri.EscapeDataString(cleanedUser)}/{normalizedMode}"
            : $"https://osu.ppy.sh/users/{Uri.EscapeDataString(cleanedUser)}";

        OsuUserProfile? profile;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, profileUrl);
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
            using var resp = await _http.SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.NotFound)
                return (null, [], [], $"Không tìm thấy tài khoản osu! \"{cleanedUser}\".");

            resp.EnsureSuccessStatusCode();
            var html = await resp.Content.ReadAsStringAsync(ct);
            profile = ParseProfilePageHtml(html, normalizedMode);
            if (profile is null)
                return (null, [], [], "Không thể đọc dữ liệu hồ sơ từ osu.ppy.sh.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (null, [], [], $"Lỗi tải hồ sơ osu!: {ex.Message}");
        }

        var effectiveMode = NormalizeModeOrNull(profile.Mode) ?? "osu";
        var recentTask = FetchScoresEndpointAsync(
            $"https://osu.ppy.sh/users/{profile.Id}/scores/recent?mode={effectiveMode}&include_fails=1&limit=25",
            isOwned,
            ct);
        var bestTask = FetchScoresEndpointAsync(
            $"https://osu.ppy.sh/users/{profile.Id}/scores/best?mode={effectiveMode}&limit=15",
            isOwned,
            ct);

        await Task.WhenAll(recentTask, bestTask);
        return (profile, await recentTask, await bestTask, null);
    }

    private async Task<List<OsuScoreItem>> FetchScoresEndpointAsync(
        string url,
        Func<long, bool> isOwned,
        CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return [];

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseScoresJson(doc.RootElement, isOwned);
        }
        catch
        {
            return [];
        }
    }

    public static OsuUserProfile? ParseProfilePageHtml(string html, string? requestedMode = null)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;

        var match = ProfileInitialDataRegex().Match(html);
        if (!match.Success)
            match = GenericInitialDataRegex().Match(html);

        if (!match.Success)
            return null;

        var decodedJson = WebUtility.HtmlDecode(match.Groups[1].Value);
        using var doc = JsonDocument.Parse(decodedJson);
        return ParseProfileInitialDataJson(doc.RootElement, requestedMode);
    }

    public static OsuUserProfile? ParseProfileInitialDataJson(JsonElement root, string? requestedMode = null)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        if (!root.TryGetProperty("user", out var userEl) || userEl.ValueKind != JsonValueKind.Object)
            return null;

        var id = GetLong(userEl, "id");
        if (id <= 0)
            return null;

        var currentMode = GetString(root, "current_mode");
        var defaultPlaymode = GetString(userEl, "playmode");
        var mode = !string.IsNullOrWhiteSpace(currentMode)
            ? currentMode
            : (!string.IsNullOrWhiteSpace(requestedMode) ? requestedMode : (string.IsNullOrWhiteSpace(defaultPlaymode) ? "osu" : defaultPlaymode));

        var countryName = string.Empty;
        if (userEl.TryGetProperty("country", out var cEl) && cEl.ValueKind == JsonValueKind.Object)
            countryName = GetString(cEl, "name");

        int? highestRank = null;
        if (userEl.TryGetProperty("rank_highest", out var rhEl) && rhEl.ValueKind == JsonValueKind.Object)
            highestRank = GetNullableInt(rhEl, "rank");

        var profile = new OsuUserProfile
        {
            Id = id,
            Username = GetString(userEl, "username"),
            AvatarUrl = GetString(userEl, "avatar_url"),
            CoverUrl = GetString(userEl, "cover_url"),
            CountryCode = GetString(userEl, "country_code"),
            CountryName = countryName,
            Mode = mode,
            DefaultPlaymode = string.IsNullOrWhiteSpace(defaultPlaymode) ? "osu" : defaultPlaymode,
            IsSupporter = GetBool(userEl, "is_supporter"),
            IsOnline = GetBool(userEl, "is_online"),
            Title = GetStringOrNull(userEl, "title"),
            JoinDate = GetStringOrNull(userEl, "join_date"),
            HighestRank = highestRank,
        };

        if (userEl.TryGetProperty("statistics", out var st) && st.ValueKind == JsonValueKind.Object)
        {
            profile.GlobalRank = GetNullableInt(st, "global_rank");
            profile.CountryRank = GetNullableInt(st, "country_rank");
            if (!profile.CountryRank.HasValue && st.TryGetProperty("rank", out var rk) && rk.ValueKind == JsonValueKind.Object)
                profile.CountryRank = GetNullableInt(rk, "country");

            profile.Pp = Math.Round(GetDouble(st, "pp"), 1);
            profile.HitAccuracy = Math.Round(GetDouble(st, "hit_accuracy"), 2);
            profile.PlayCount = GetLong(st, "play_count");
            profile.PlayTimeSeconds = GetLong(st, "play_time");
            profile.RankedScore = GetLong(st, "ranked_score");
            profile.TotalScore = GetLong(st, "total_score");
            profile.MaxCombo = GetInt(st, "maximum_combo");

            if (st.TryGetProperty("level", out var lvl) && lvl.ValueKind == JsonValueKind.Object)
            {
                profile.LevelCurrent = GetInt(lvl, "current");
                profile.LevelProgress = GetInt(lvl, "progress");
            }

            if (st.TryGetProperty("grade_counts", out var gc) && gc.ValueKind == JsonValueKind.Object)
            {
                profile.GradeCounts = new OsuUserGradeCounts
                {
                    Ssh = GetInt(gc, "ssh"),
                    Ss = GetInt(gc, "ss"),
                    Sh = GetInt(gc, "sh"),
                    S = GetInt(gc, "s"),
                    A = GetInt(gc, "a"),
                };
            }
        }

        if (userEl.TryGetProperty("rank_history", out var rhist) &&
            rhist.ValueKind == JsonValueKind.Object &&
            rhist.TryGetProperty("data", out var rdata) &&
            rdata.ValueKind == JsonValueKind.Array)
        {
            foreach (var pt in rdata.EnumerateArray())
            {
                if (pt.ValueKind == JsonValueKind.Number && pt.TryGetInt32(out var rankVal))
                    profile.RankHistory.Add(rankVal);
            }
        }

        return profile;
    }

    public static List<OsuScoreItem> ParseScoresJson(JsonElement root, Func<long, bool> isOwned)
    {
        var list = new List<OsuScoreItem>();
        if (root.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in root.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object)
                continue;

            var bmEl = el.TryGetProperty("beatmap", out var b) && b.ValueKind == JsonValueKind.Object ? b : default;
            var setEl = el.TryGetProperty("beatmapset", out var s) && s.ValueKind == JsonValueKind.Object ? s : default;

            var beatmapId = GetLong(el, "beatmap_id");
            if (beatmapId <= 0 && bmEl.ValueKind == JsonValueKind.Object)
                beatmapId = GetLong(bmEl, "id");

            var beatmapsetId = setEl.ValueKind == JsonValueKind.Object
                ? GetLong(setEl, "id")
                : (bmEl.ValueKind == JsonValueKind.Object ? GetLong(bmEl, "beatmapset_id") : 0);

            var coverUrl = beatmapsetId > 0
                ? $"https://assets.ppy.sh/beatmaps/{beatmapsetId}/covers/list.jpg"
                : string.Empty;
            if (setEl.ValueKind == JsonValueKind.Object &&
                setEl.TryGetProperty("covers", out var cov) &&
                cov.ValueKind == JsonValueKind.Object)
            {
                var card = GetString(cov, "list", "card", "cover");
                if (!string.IsNullOrWhiteSpace(card))
                    coverUrl = card;
            }

            var previewUrl = setEl.ValueKind == JsonValueKind.Object ? GetString(setEl, "preview_url") : string.Empty;
            if (string.IsNullOrWhiteSpace(previewUrl) && beatmapsetId > 0)
                previewUrl = $"https://b.ppy.sh/preview/{beatmapsetId}.mp3";
            else if (previewUrl.StartsWith("//"))
                previewUrl = "https:" + previewUrl;

            var mods = new List<string>();
            if (el.TryGetProperty("mods", out var modsEl) && modsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in modsEl.EnumerateArray())
                {
                    if (m.ValueKind == JsonValueKind.String)
                    {
                        var acronym = m.GetString();
                        if (!string.IsNullOrWhiteSpace(acronym) && acronym != "CL")
                            mods.Add(acronym);
                    }
                    else if (m.ValueKind == JsonValueKind.Object)
                    {
                        var acronym = GetString(m, "acronym");
                        if (!string.IsNullOrWhiteSpace(acronym) && acronym != "CL")
                            mods.Add(acronym);
                    }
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

            var rawAcc = GetDouble(el, "accuracy");
            var accPct = rawAcc <= 1.0001 ? Math.Round(rawAcc * 100.0, 2) : Math.Round(rawAcc, 2);

            double? pp = el.TryGetProperty("pp", out var ppEl) && ppEl.ValueKind == JsonValueKind.Number
                ? Math.Round(ppEl.GetDouble(), 1)
                : null;

            var scoreVal = GetLong(el, "legacy_total_score");
            if (scoreVal <= 0) scoreVal = GetLong(el, "classic_total_score");
            if (scoreVal <= 0) scoreVal = GetLong(el, "total_score", "score");

            var modeInt = bmEl.ValueKind == JsonValueKind.Object
                ? GetInt(bmEl, "mode_int")
                : GetInt(el, "ruleset_id");
            var modeStr = bmEl.ValueKind == JsonValueKind.Object ? GetString(bmEl, "mode") : ModeIntToString(modeInt);

            var rank = GetString(el, "rank");
            var passed = el.TryGetProperty("passed", out _)
                ? GetBool(el, "passed")
                : !string.Equals(rank, "F", StringComparison.OrdinalIgnoreCase);

            var endedAt = GetString(el, "ended_at", "created_at");

            list.Add(new OsuScoreItem
            {
                Id = GetLong(el, "id"),
                BeatmapId = beatmapId,
                BeatmapsetId = beatmapsetId,
                Title = setEl.ValueKind == JsonValueKind.Object ? GetString(setEl, "title") : $"Beatmap #{beatmapId}",
                Artist = setEl.ValueKind == JsonValueKind.Object ? GetString(setEl, "artist") : string.Empty,
                Creator = setEl.ValueKind == JsonValueKind.Object ? GetString(setEl, "creator") : string.Empty,
                Version = bmEl.ValueKind == JsonValueKind.Object ? GetString(bmEl, "version") : string.Empty,
                CoverUrl = coverUrl,
                PreviewUrl = previewUrl,
                Status = bmEl.ValueKind == JsonValueKind.Object ? GetString(bmEl, "status") : string.Empty,
                Mode = string.IsNullOrWhiteSpace(modeStr) ? ModeIntToString(modeInt) : modeStr,
                ModeInt = modeInt,
                DifficultyRating = bmEl.ValueKind == JsonValueKind.Object ? Math.Round(GetDouble(bmEl, "difficulty_rating"), 2) : 0,
                Bpm = bmEl.ValueKind == JsonValueKind.Object ? Math.Round(GetDouble(bmEl, "bpm"), 1) : 0,
                TotalLength = bmEl.ValueKind == JsonValueKind.Object ? GetInt(bmEl, "total_length") : 0,
                Rank = string.IsNullOrWhiteSpace(rank) ? (passed ? "A" : "F") : rank,
                Passed = passed,
                Perfect = GetBool(el, "is_perfect_combo", "legacy_perfect", "perfect"),
                Pp = pp,
                Accuracy = accPct,
                Score = scoreVal,
                MaxCombo = GetInt(el, "max_combo"),
                Mods = mods,
                CountGeki = cGeki,
                Count300 = c300,
                CountKatu = cKatu,
                Count100 = c100,
                Count50 = c50,
                CountMiss = cMiss,
                EndedAt = endedAt,
                Owned = beatmapsetId > 0 && isOwned(beatmapsetId),
            });
        }

        return list;
    }

    public static string? NormalizeModeOrNull(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "osu" or "standard" or "0" => "osu",
        "taiko" or "1" => "taiko",
        "fruits" or "catch" or "ctb" or "2" => "fruits",
        "mania" or "3" => "mania",
        _ => null,
    };

    private static string ModeIntToString(int m) => m switch
    {
        1 => "taiko",
        2 => "fruits",
        3 => "mania",
        _ => "osu",
    };

    private static string GetString(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static string? GetStringOrNull(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString();
        }
        return null;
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

    private static int? GetNullableInt(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var val))
                return val;
        }
        return null;
    }

    private static double GetDouble(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var val))
                return val;
        }
        return 0;
    }

    private static bool GetBool(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (!el.TryGetProperty(n, out var v)) continue;
            if (v.ValueKind == JsonValueKind.True) return true;
            if (v.ValueKind == JsonValueKind.False) return false;
        }
        return false;
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
