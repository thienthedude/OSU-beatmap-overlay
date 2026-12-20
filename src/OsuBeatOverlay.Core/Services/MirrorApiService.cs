using System.Globalization;
using System.Net;
using System.Text.Json;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed record MirrorDownloadCandidate(string MirrorId, string DisplayName, string Url);

public sealed class MirrorApiService : IDisposable
{
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) OsuBeatOverlay/1.0";

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public MirrorApiService(HttpClient? httpClient = null)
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
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
            _ownsHttp = true;
        }
    }

    public async Task<BeatmapSearchResult> SearchAsync(
        BeatmapSearchQuery query,
        string preferredMirror,
        Func<long, bool> isOwned,
        CancellationToken ct = default)
    {
        // 1. Direct beatmap URL or ID shortcut (only on first page)
        if (query.Offset == 0 && BeatmapUrlParser.TryParseSearchReference(query.Query, out var parsed) && parsed is not null)
        {
            var direct = await ResolveReferenceAsync(parsed, preferredMirror, isOwned, ct);
            if (direct is not null)
            {
                return new BeatmapSearchResult
                {
                    Items = [direct],
                    HasMore = false,
                    NextOffset = 1,
                    MirrorUsed = direct.SourceMirror,
                    DirectMatch = true,
                };
            }
        }

        // 2. Search mirrors in fallback order
        var mirrors = GetSearchMirrorOrder(preferredMirror);
        var errors = new List<string>();

        foreach (var mirror in mirrors)
        {
            try
            {
                var result = await SearchWithMirrorAsync(mirror, query, isOwned, ct);
                return result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors.Add($"{mirror}: {ex.Message}");
            }
        }

        return new BeatmapSearchResult
        {
            Items = [],
            HasMore = false,
            NextOffset = query.Offset,
            Error = $"All mirrors unavailable ({string.Join(" | ", errors)})",
        };
    }

    public async Task<BeatmapsetItem?> ResolveReferenceAsync(
        ParsedBeatmapReference reference,
        string preferredMirror,
        Func<long, bool> isOwned,
        CancellationToken ct = default)
    {
        var mirrors = GetSearchMirrorOrder(preferredMirror);
        foreach (var mirror in mirrors)
        {
            try
            {
                BeatmapsetItem? item = null;
                if (reference.BeatmapsetId.HasValue)
                {
                    item = await LookupBeatmapsetAsync(mirror, reference.BeatmapsetId.Value, ct);
                }
                else if (reference.BeatmapId.HasValue)
                {
                    item = await LookupByBeatmapIdAsync(mirror, reference.BeatmapId.Value, ct);
                }

                if (item is not null)
                {
                    item.Owned = isOwned(item.Id);
                    item.SourceMirror = mirror;
                    return item;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Try next mirror
            }
        }

        return null;
    }

    public static IReadOnlyList<MirrorDownloadCandidate> GetDownloadCandidates(
        long beatmapsetId,
        bool noVideo,
        string preferredMirror)
    {
        var all = new Dictionary<string, MirrorDownloadCandidate>(StringComparer.OrdinalIgnoreCase)
        {
            ["osudirect"] = new(
                "osudirect",
                "osu.direct",
                noVideo
                    ? $"https://osu.direct/api/d/{beatmapsetId}n"
                    : $"https://osu.direct/api/d/{beatmapsetId}"),
            ["sayobot"] = new(
                "sayobot",
                "Sayobot",
                noVideo
                    ? $"https://dl.sayobot.cn/beatmaps/download/novideo/{beatmapsetId}"
                    : $"https://dl.sayobot.cn/beatmaps/download/full/{beatmapsetId}"),
            ["beatconnect"] = new(
                "beatconnect",
                "BeatConnect",
                $"https://beatconnect.io/b/{beatmapsetId}"),
            ["nerinyan"] = new(
                "nerinyan",
                "Nerinyan",
                noVideo
                    ? $"https://api.nerinyan.moe/d/{beatmapsetId}?nv=1"
                    : $"https://api.nerinyan.moe/d/{beatmapsetId}"),
            ["catboy"] = new(
                "catboy",
                "Catboy (Mino)",
                noVideo
                    ? $"https://catboy.best/d/{beatmapsetId}n"
                    : $"https://catboy.best/d/{beatmapsetId}"),
        };

        var defaultOrder = new[] { "osudirect", "sayobot", "beatconnect", "nerinyan", "catboy" };
        var result = new List<MirrorDownloadCandidate>();

        if (!string.IsNullOrWhiteSpace(preferredMirror) &&
            !preferredMirror.Equals("auto", StringComparison.OrdinalIgnoreCase) &&
            all.TryGetValue(preferredMirror, out var first))
        {
            result.Add(first);
        }

        foreach (var id in defaultOrder)
        {
            if (result.All(x => !x.MirrorId.Equals(id, StringComparison.OrdinalIgnoreCase)))
                result.Add(all[id]);
        }

        return result;
    }

    public static bool MatchesLocalFilters(BeatmapsetItem item, BeatmapSearchQuery query, Func<long, bool> isOwned)
    {
        if (!query.IncludeNsfw && item.Nsfw)
            return false;

        if (query.HideOwned && isOwned(item.Id))
            return false;

        if (!MatchesStatusFilter(item, query.Status))
            return false;

        if (query.GenreId.HasValue && query.GenreId.Value > 0 && item.GenreId != query.GenreId.Value)
            return false;

        if (query.LanguageId.HasValue && query.LanguageId.Value > 0 && item.LanguageId != query.LanguageId.Value)
            return false;

        var diffs = item.Beatmaps;
        if (query.Mode.HasValue)
        {
            diffs = diffs.Where(d => d.ModeInt == query.Mode.Value).ToList();
            if (diffs.Count == 0)
                return false;
        }

        var hasDiffFilter =
            query.MinStars.HasValue || query.MaxStars.HasValue ||
            query.MinBpm.HasValue || query.MaxBpm.HasValue ||
            query.MinAr.HasValue || query.MaxAr.HasValue ||
            query.MinCs.HasValue || query.MaxCs.HasValue ||
            query.MinOd.HasValue || query.MaxOd.HasValue ||
            query.MinHp.HasValue || query.MaxHp.HasValue ||
            query.MinLength.HasValue || query.MaxLength.HasValue;

        if (!hasDiffFilter)
            return true;

        if (diffs.Count == 0)
        {
            // Fall back to set-level BPM if beatmap list is empty
            if (query.MinBpm.HasValue && item.Bpm < query.MinBpm.Value) return false;
            if (query.MaxBpm.HasValue && item.Bpm > query.MaxBpm.Value) return false;
            return !query.MinStars.HasValue && !query.MaxStars.HasValue &&
                   !query.MinAr.HasValue && !query.MaxAr.HasValue &&
                   !query.MinCs.HasValue && !query.MaxCs.HasValue &&
                   !query.MinOd.HasValue && !query.MaxOd.HasValue &&
                   !query.MinHp.HasValue && !query.MaxHp.HasValue &&
                   !query.MinLength.HasValue && !query.MaxLength.HasValue;
        }

        return diffs.Any(d =>
        {
            var bpm = d.Bpm > 0 ? d.Bpm : item.Bpm;
            if (query.MinStars.HasValue && d.DifficultyRating < query.MinStars.Value) return false;
            if (query.MaxStars.HasValue && d.DifficultyRating > query.MaxStars.Value) return false;
            if (query.MinBpm.HasValue && bpm < query.MinBpm.Value) return false;
            if (query.MaxBpm.HasValue && bpm > query.MaxBpm.Value) return false;
            if (query.MinAr.HasValue && d.Ar < query.MinAr.Value) return false;
            if (query.MaxAr.HasValue && d.Ar > query.MaxAr.Value) return false;
            if (query.MinCs.HasValue && d.Cs < query.MinCs.Value) return false;
            if (query.MaxCs.HasValue && d.Cs > query.MaxCs.Value) return false;
            if (query.MinOd.HasValue && d.Od < query.MinOd.Value) return false;
            if (query.MaxOd.HasValue && d.Od > query.MaxOd.Value) return false;
            if (query.MinHp.HasValue && d.Hp < query.MinHp.Value) return false;
            if (query.MaxHp.HasValue && d.Hp > query.MaxHp.Value) return false;
            if (query.MinLength.HasValue && d.TotalLength < query.MinLength.Value) return false;
            if (query.MaxLength.HasValue && d.TotalLength > query.MaxLength.Value) return false;
            return true;
        });
    }

    private static bool MatchesStatusFilter(BeatmapsetItem item, string status)
    {
        return status.ToLowerInvariant() switch
        {
            "any" or "" => true,
            "leaderboard" => item.Ranked is 1 or 2 or 3 or 4 ||
                             item.Status is "ranked" or "approved" or "qualified" or "loved",
            "ranked" => item.Ranked is 1 or 2 || item.Status is "ranked" or "approved",
            "qualified" => item.Ranked == 3 || item.Status == "qualified",
            "loved" => item.Ranked == 4 || item.Status == "loved",
            "pending" => item.Ranked == 0 || item.Status == "pending",
            "wip" => item.Ranked == -1 || item.Status == "wip",
            "graveyard" => item.Ranked == -2 || item.Status == "graveyard",
            _ => true,
        };
    }

    private static List<string> GetSearchMirrorOrder(string preferredMirror)
    {
        var order = new List<string>();
        var defaults = new[] { "osudirect", "sayobot", "nerinyan", "catboy" };

        if (!string.IsNullOrWhiteSpace(preferredMirror) &&
            !preferredMirror.Equals("auto", StringComparison.OrdinalIgnoreCase) &&
            defaults.Contains(preferredMirror, StringComparer.OrdinalIgnoreCase))
        {
            order.Add(preferredMirror.ToLowerInvariant());
        }

        foreach (var m in defaults)
        {
            if (!order.Contains(m))
                order.Add(m);
        }

        return order;
    }

    private async Task<BeatmapSearchResult> SearchWithMirrorAsync(
        string mirror,
        BeatmapSearchQuery query,
        Func<long, bool> isOwned,
        CancellationToken ct)
    {
        var desiredCount = Math.Clamp(query.Limit, 12, 60);
        var batchSize = query.HasLocalPostFilters ? 80 : desiredCount;
        var maxBatches = query.HasLocalPostFilters ? 4 : 1;

        var collected = new List<BeatmapsetItem>();
        var seenIds = new HashSet<long>();
        var rawOffset = Math.Max(0, query.Offset);
        var reachedEnd = false;

        for (var batch = 0; batch < maxBatches && collected.Count < desiredCount; batch++)
        {
            var rawItems = mirror switch
            {
                "osudirect" => await FetchOsuDirectBatchAsync(query, rawOffset, batchSize, ct),
                "sayobot" => await FetchSayobotBatchAsync(query, rawOffset, batchSize, ct),
                "nerinyan" => await FetchNerinyanBatchAsync(query, rawOffset, batchSize, ct),
                "catboy" => await FetchCatboyBatchAsync(query, rawOffset, batchSize, ct),
                _ => throw new InvalidOperationException($"Unknown mirror {mirror}"),
            };

            if (rawItems.Count == 0)
            {
                reachedEnd = true;
                break;
            }

            rawOffset += rawItems.Count;

            foreach (var item in rawItems)
            {
                if (!seenIds.Add(item.Id))
                    continue;

                item.Owned = isOwned(item.Id);
                item.SourceMirror = mirror;

                if (MatchesLocalFilters(item, query, isOwned))
                {
                    collected.Add(item);
                    if (collected.Count >= desiredCount)
                        break;
                }
            }

            if (rawItems.Count < batchSize)
            {
                reachedEnd = true;
                break;
            }
        }

        return new BeatmapSearchResult
        {
            Items = collected,
            HasMore = !reachedEnd,
            NextOffset = rawOffset,
            MirrorUsed = mirror,
        };
    }

    private async Task<List<BeatmapsetItem>> FetchOsuDirectBatchAsync(
        BeatmapSearchQuery query, int offset, int amount, CancellationToken ct)
    {
        var qs = new List<string>
        {
            $"amount={amount}",
            $"offset={offset}",
        };

        if (!string.IsNullOrWhiteSpace(query.Query))
            qs.Add($"q={Uri.EscapeDataString(query.Query.Trim())}");

        if (query.Mode.HasValue)
            qs.Add($"mode={query.Mode.Value}");

        var statusParam = MapStatusToInt(query.Status);
        if (statusParam.HasValue)
            qs.Add($"status={statusParam.Value}");

        var sortParam = MapSortToOsuDirect(query.Sort, !string.IsNullOrWhiteSpace(query.Query));
        if (!string.IsNullOrWhiteSpace(sortParam))
            qs.Add($"sort={Uri.EscapeDataString(sortParam)}");

        var url = $"https://osu.direct/api/v2/search?{string.Join("&", qs)}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseOsuV2BeatmapsetArray(doc.RootElement);
    }

    private async Task<List<BeatmapsetItem>> FetchNerinyanBatchAsync(
        BeatmapSearchQuery query, int offset, int amount, CancellationToken ct)
    {
        var page = offset / Math.Max(1, amount);
        var qs = new List<string>
        {
            $"ps={amount}",
            $"p={page}",
            $"nsfw={(query.IncludeNsfw ? "true" : "false")}",
        };

        if (!string.IsNullOrWhiteSpace(query.Query))
            qs.Add($"q={Uri.EscapeDataString(query.Query.Trim())}");

        if (query.Mode.HasValue)
            qs.Add($"m={query.Mode.Value}");

        var sParam = query.Status.ToLowerInvariant() switch
        {
            "leaderboard" => "ranked",
            "any" => "all",
            var s => s,
        };
        qs.Add($"s={Uri.EscapeDataString(sParam)}");
        qs.Add($"sort={Uri.EscapeDataString(MapSortToNerinyan(query.Sort))}");

        var url = $"https://api.nerinyan.moe/search?{string.Join("&", qs)}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseOsuV2BeatmapsetArray(doc.RootElement);
    }

    private async Task<List<BeatmapsetItem>> FetchCatboyBatchAsync(
        BeatmapSearchQuery query, int offset, int amount, CancellationToken ct)
    {
        var qs = new List<string>
        {
            $"limit={amount}",
            $"offset={offset}",
        };

        if (!string.IsNullOrWhiteSpace(query.Query))
            qs.Add($"query={Uri.EscapeDataString(query.Query.Trim())}");

        if (query.Mode.HasValue)
            qs.Add($"mode={query.Mode.Value}");

        var statusParam = MapStatusToInt(query.Status);
        if (statusParam.HasValue)
            qs.Add($"status={statusParam.Value}");

        var url = $"https://catboy.best/api/v2/search?{string.Join("&", qs)}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseOsuV2BeatmapsetArray(doc.RootElement);
    }

    private async Task<List<BeatmapsetItem>> FetchSayobotBatchAsync(
        BeatmapSearchQuery query, int offset, int amount, CancellationToken ct)
    {
        // Sayobot API: 0=limit, 1=offset, 2=type (1=hot, 2=new, 4=search), 3=keyword, 5=mode bitmask, 6=status bitmask
        var type = string.IsNullOrWhiteSpace(query.Query)
            ? (query.Sort is "plays_desc" or "favourites_desc" ? 1 : 2)
            : 4;

        var qs = new List<string>
        {
            $"0={amount}",
            $"1={offset}",
            $"2={type}",
        };

        if (!string.IsNullOrWhiteSpace(query.Query))
            qs.Add($"3={Uri.EscapeDataString(query.Query.Trim())}");

        if (query.Mode.HasValue)
            qs.Add($"5={1 << query.Mode.Value}");

        var sayoStatus = query.Status.ToLowerInvariant() switch
        {
            "ranked" => 1,
            "qualified" => 2,
            "loved" => 4,
            "leaderboard" => 1 | 2 | 4,
            "pending" => 8,
            "wip" => 8,
            "graveyard" => 16,
            _ => 0,
        };
        if (sayoStatus > 0)
            qs.Add($"6={sayoStatus}");

        var url = $"https://api.sayobot.cn/beatmaplist?{string.Join("&", qs)}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseSayobotList(doc.RootElement);
    }

    private async Task<BeatmapsetItem?> LookupBeatmapsetAsync(string mirror, long setId, CancellationToken ct)
    {
        if (mirror == "osudirect")
        {
            using var resp = await _http.GetAsync($"https://osu.direct/api/v2/s/{setId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseOsuV2Beatmapset(doc.RootElement);
        }

        if (mirror == "catboy")
        {
            using var resp = await _http.GetAsync($"https://catboy.best/api/v2/s/{setId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseOsuV2Beatmapset(doc.RootElement);
        }

        if (mirror == "sayobot")
        {
            using var resp = await _http.GetAsync($"https://api.sayobot.cn/v2/beatmapinfo?K={setId}&T=0", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseSayobotDetail(doc.RootElement);
        }

        if (mirror == "nerinyan")
        {
            using var resp = await _http.GetAsync($"https://api.nerinyan.moe/search/beatmapset/{setId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseOsuV2Beatmapset(doc.RootElement);
        }

        return null;
    }

    private async Task<BeatmapsetItem?> LookupByBeatmapIdAsync(string mirror, long beatmapId, CancellationToken ct)
    {
        if (mirror == "osudirect")
        {
            using var resp = await _http.GetAsync($"https://osu.direct/api/v2/b/{beatmapId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var setId = GetLong(doc.RootElement, "beatmapset_id", "BeatmapsetId");
            return setId > 0 ? await LookupBeatmapsetAsync(mirror, setId, ct) : null;
        }

        if (mirror == "catboy")
        {
            using var resp = await _http.GetAsync($"https://catboy.best/api/v2/b/{beatmapId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var setId = GetLong(doc.RootElement, "beatmapset_id", "BeatmapsetId");
            return setId > 0 ? await LookupBeatmapsetAsync(mirror, setId, ct) : null;
        }

        if (mirror == "sayobot")
        {
            using var resp = await _http.GetAsync($"https://api.sayobot.cn/v2/beatmapinfo?K={beatmapId}&T=1", ct);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseSayobotDetail(doc.RootElement);
        }

        return null;
    }

    public static List<BeatmapsetItem> ParseOsuV2BeatmapsetArray(JsonElement root)
    {
        var list = new List<BeatmapsetItem>();
        JsonElement arrayEl = root;
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("beatmapsets", out var bms)) arrayEl = bms;
            else if (root.TryGetProperty("data", out var data)) arrayEl = data;
            else return list;
        }

        if (arrayEl.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in arrayEl.EnumerateArray())
        {
            var item = ParseOsuV2Beatmapset(el);
            if (item is not null)
                list.Add(item);
        }

        return list;
    }

    public static BeatmapsetItem? ParseOsuV2Beatmapset(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return null;

        var id = GetLong(el, "id", "Id");
        if (id <= 0)
            return null;

        var ranked = GetInt(el, "ranked", "Ranked");
        var status = GetString(el, "status", "Status");
        if (string.IsNullOrWhiteSpace(status))
            status = RankedIntToStatus(ranked);

        var covers = BeatmapCovers.FromSetId(id);
        if (el.TryGetProperty("covers", out var covEl) && covEl.ValueKind == JsonValueKind.Object)
        {
            covers.Cover = GetString(covEl, "cover") is { Length: > 0 } c ? c : covers.Cover;
            covers.Cover2x = GetString(covEl, "cover@2x") is { Length: > 0 } c2 ? c2 : covers.Cover2x;
            covers.Card = GetString(covEl, "card") is { Length: > 0 } cd ? cd : covers.Card;
            covers.Card2x = GetString(covEl, "card@2x") is { Length: > 0 } cd2 ? cd2 : covers.Card2x;
            covers.List = GetString(covEl, "list") is { Length: > 0 } l ? l : covers.List;
            covers.Slimcover = GetString(covEl, "slimcover") is { Length: > 0 } sl ? sl : covers.Slimcover;
        }

        var previewUrl = GetString(el, "preview_url");
        if (string.IsNullOrWhiteSpace(previewUrl))
            previewUrl = $"https://b.ppy.sh/preview/{id}.mp3";
        else if (previewUrl.StartsWith("//"))
            previewUrl = "https:" + previewUrl;

        var item = new BeatmapsetItem
        {
            Id = id,
            Title = GetString(el, "title", "Title"),
            TitleUnicode = GetString(el, "title_unicode", "TitleUnicode"),
            Artist = GetString(el, "artist", "Artist"),
            ArtistUnicode = GetString(el, "artist_unicode", "ArtistUnicode"),
            Creator = GetString(el, "creator", "Creator"),
            Source = GetString(el, "source", "Source"),
            Tags = GetString(el, "tags", "Tags"),
            Status = status,
            Ranked = ranked,
            Bpm = GetDouble(el, "bpm", "Bpm"),
            FavouriteCount = GetLong(el, "favourite_count", "FavouriteCount"),
            PlayCount = GetLong(el, "play_count", "PlayCount"),
            Nsfw = GetBool(el, "nsfw", "Nsfw"),
            Video = GetBool(el, "video", "Video"),
            Storyboard = GetBool(el, "storyboard", "Storyboard"),
            PreviewUrl = previewUrl,
            RankedDate = GetStringOrNull(el, "ranked_date", "RankedDate"),
            LastUpdated = GetStringOrNull(el, "last_updated", "LastUpdated"),
            GenreId = GetInt(el, "genre_id", "GenreId"),
            LanguageId = GetInt(el, "language_id", "LanguageId"),
            Covers = covers,
        };

        if (string.IsNullOrWhiteSpace(item.TitleUnicode)) item.TitleUnicode = item.Title;
        if (string.IsNullOrWhiteSpace(item.ArtistUnicode)) item.ArtistUnicode = item.Artist;

        if (el.TryGetProperty("beatmaps", out var beatmapsEl) && beatmapsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var bm in beatmapsEl.EnumerateArray())
            {
                var modeStr = GetString(bm, "mode", "Mode");
                var modeInt = bm.TryGetProperty("mode_int", out _)
                    ? GetInt(bm, "mode_int")
                    : ModeStringToInt(modeStr);

                if (string.IsNullOrWhiteSpace(modeStr))
                    modeStr = ModeIntToString(modeInt);

                item.Beatmaps.Add(new BeatmapDifficulty
                {
                    Id = GetLong(bm, "id", "Id"),
                    BeatmapsetId = id,
                    Version = GetString(bm, "version", "Version"),
                    Mode = modeStr,
                    ModeInt = modeInt,
                    DifficultyRating = Math.Round(GetDouble(bm, "difficulty_rating", "DifficultyRating"), 2),
                    TotalLength = GetInt(bm, "total_length", "TotalLength"),
                    HitLength = GetInt(bm, "hit_length", "HitLength"),
                    Ar = Math.Round(GetDouble(bm, "ar", "Ar"), 2),
                    Cs = Math.Round(GetDouble(bm, "cs", "Cs"), 2),
                    Od = Math.Round(GetDouble(bm, "accuracy", "od", "Od"), 2),
                    Hp = Math.Round(GetDouble(bm, "drain", "hp", "Hp"), 2),
                    Bpm = Math.Round(GetDouble(bm, "bpm", "Bpm"), 2),
                    MaxCombo = bm.TryGetProperty("max_combo", out var mc) && mc.ValueKind == JsonValueKind.Number ? mc.GetInt32() : null,
                    CountCircles = GetInt(bm, "count_circles"),
                    CountSliders = GetInt(bm, "count_sliders"),
                    CountSpinners = GetInt(bm, "count_spinners"),
                    Playcount = GetLong(bm, "playcount"),
                    Passcount = GetLong(bm, "passcount"),
                    Status = GetString(bm, "status") is { Length: > 0 } st ? st : item.Status,
                });
            }

            item.Beatmaps = item.Beatmaps
                .OrderBy(d => d.ModeInt)
                .ThenBy(d => d.DifficultyRating)
                .ToList();

            PopulateStarAndPpSummary(item);
        }

        return item;
    }

    private static void PopulateStarAndPpSummary(BeatmapsetItem item)
    {
        if (item.Beatmaps.Count == 0)
            return;

        foreach (var d in item.Beatmaps)
        {
            d.EstimatedSsPp = BeatmapPpEstimator.EstimateSsPp(d);
        }

        item.MinStars = Math.Round(item.Beatmaps.Min(d => d.DifficultyRating), 2);
        item.MaxStars = Math.Round(item.Beatmaps.Max(d => d.DifficultyRating), 2);
        item.MaxSsPp = Math.Round(item.Beatmaps.Max(d => d.EstimatedSsPp));
    }

    private static List<BeatmapsetItem> ParseSayobotList(JsonElement root)
    {
        var items = new List<BeatmapsetItem>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return items;

        foreach (var el in data.EnumerateArray())
        {
            var id = GetLong(el, "sid");
            if (id <= 0) continue;

            var approved = GetInt(el, "approved");
            var item = new BeatmapsetItem
            {
                Id = id,
                Title = GetString(el, "title"),
                TitleUnicode = GetString(el, "titleU") is { Length: > 0 } tu ? tu : GetString(el, "title"),
                Artist = GetString(el, "artist"),
                ArtistUnicode = GetString(el, "artistU") is { Length: > 0 } au ? au : GetString(el, "artist"),
                Creator = GetString(el, "creator"),
                Ranked = approved,
                Status = RankedIntToStatus(approved),
                PlayCount = GetLong(el, "play_count"),
                FavouriteCount = GetLong(el, "favourite_count"),
                PreviewUrl = $"https://b.ppy.sh/preview/{id}.mp3",
                Covers = BeatmapCovers.FromSetId(id),
            };
            items.Add(item);
        }

        return items;
    }

    private static BeatmapsetItem? ParseSayobotDetail(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var el) || el.ValueKind != JsonValueKind.Object)
            return null;

        var id = GetLong(el, "sid");
        if (id <= 0) return null;

        var approved = GetInt(el, "approved");
        var item = new BeatmapsetItem
        {
            Id = id,
            Title = GetString(el, "title"),
            TitleUnicode = GetString(el, "titleU") is { Length: > 0 } tu ? tu : GetString(el, "title"),
            Artist = GetString(el, "artist"),
            ArtistUnicode = GetString(el, "artistU") is { Length: > 0 } au ? au : GetString(el, "artist"),
            Creator = GetString(el, "creator"),
            Source = GetString(el, "source"),
            Tags = GetString(el, "tags"),
            Ranked = approved,
            Status = RankedIntToStatus(approved),
            Bpm = GetDouble(el, "bpm"),
            Video = GetInt(el, "video") == 1,
            Storyboard = GetInt(el, "storyboard") == 1,
            FavouriteCount = GetLong(el, "favourite_count"),
            GenreId = GetInt(el, "genre"),
            LanguageId = GetInt(el, "language"),
            PreviewUrl = $"https://b.ppy.sh/preview/{id}.mp3",
            Covers = BeatmapCovers.FromSetId(id),
        };

        if (el.TryGetProperty("bid_data", out var bids) && bids.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in bids.EnumerateArray())
            {
                var modeInt = GetInt(b, "mode");
                item.Beatmaps.Add(new BeatmapDifficulty
                {
                    Id = GetLong(b, "bid"),
                    BeatmapsetId = id,
                    Version = GetString(b, "version"),
                    Mode = ModeIntToString(modeInt),
                    ModeInt = modeInt,
                    DifficultyRating = Math.Round(GetDouble(b, "star"), 2),
                    TotalLength = GetInt(b, "length"),
                    HitLength = GetInt(b, "length"),
                    Ar = Math.Round(GetDouble(b, "AR"), 2),
                    Cs = Math.Round(GetDouble(b, "CS"), 2),
                    Od = Math.Round(GetDouble(b, "OD"), 2),
                    Hp = Math.Round(GetDouble(b, "HP"), 2),
                    Bpm = Math.Round(item.Bpm, 2),
                    MaxCombo = b.TryGetProperty("maxcombo", out var mc) && mc.ValueKind == JsonValueKind.Number ? mc.GetInt32() : null,
                    CountCircles = GetInt(b, "circles"),
                    CountSliders = GetInt(b, "sliders"),
                    CountSpinners = GetInt(b, "spinners"),
                    Playcount = GetLong(b, "playcount"),
                    Passcount = GetLong(b, "passcount"),
                    Status = item.Status,
                });
            }

            item.Beatmaps = item.Beatmaps.OrderBy(d => d.ModeInt).ThenBy(d => d.DifficultyRating).ToList();
            PopulateStarAndPpSummary(item);
        }

        return item;
    }

    private static int? MapStatusToInt(string status) => status.ToLowerInvariant() switch
    {
        "ranked" => 1,
        "approved" => 2,
        "qualified" => 3,
        "loved" => 4,
        "pending" => 0,
        "wip" => -1,
        "graveyard" => -2,
        _ => null,
    };

    private static string MapSortToOsuDirect(string sort, bool hasQuery) => sort.ToLowerInvariant() switch
    {
        "relevance" => hasQuery ? string.Empty : "ranked_date:desc",
        "ranked_desc" => "ranked_date:desc",
        "ranked_asc" => "ranked_date:asc",
        "plays_desc" => "play_count:desc",
        "favourites_desc" => "favourite_count:desc",
        "difficulty_desc" => "beatmaps.difficulty_rating:desc",
        "difficulty_asc" => "beatmaps.difficulty_rating:asc",
        "updated_desc" => "last_updated:desc",
        "title_asc" => "title:asc",
        "artist_asc" => "artist:asc",
        "bpm_desc" => "bpm:desc",
        _ => "ranked_date:desc",
    };

    private static string MapSortToNerinyan(string sort) => sort.ToLowerInvariant() switch
    {
        "ranked_asc" => "ranked_asc",
        "plays_desc" => "plays_desc",
        "favourites_desc" => "favourites_desc",
        "difficulty_desc" => "difficulty_desc",
        "difficulty_asc" => "difficulty_asc",
        "updated_desc" => "updated_desc",
        "title_asc" => "title_asc",
        "artist_asc" => "artist_asc",
        _ => "ranked_desc",
    };

    private static string RankedIntToStatus(int ranked) => ranked switch
    {
        1 => "ranked",
        2 => "approved",
        3 => "qualified",
        4 => "loved",
        0 => "pending",
        -1 => "wip",
        -2 => "graveyard",
        _ => "ranked",
    };

    private static int ModeStringToInt(string mode) => mode.ToLowerInvariant() switch
    {
        "taiko" => 1,
        "fruits" or "catch" => 2,
        "mania" => 3,
        _ => 0,
    };

    private static string ModeIntToString(int mode) => mode switch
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
            if (!el.TryGetProperty(n, out var v)) continue;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l)) return l;
            if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out var ls)) return ls;
        }
        return 0;
    }

    private static int GetInt(JsonElement el, params string[] names) => (int)GetLong(el, names);

    private static double GetDouble(JsonElement el, params string[] names)
    {
        foreach (var n in names)
        {
            if (!el.TryGetProperty(n, out var v)) continue;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return d;
            if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), CultureInfo.InvariantCulture, out var ds)) return ds;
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
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i != 0;
        }
        return false;
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
