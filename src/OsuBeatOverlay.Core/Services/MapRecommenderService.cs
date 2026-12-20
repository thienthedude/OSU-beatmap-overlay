using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

/// <summary>
/// Analyzes a player's Top Plays (via OsuProfileService) to build their Skill DNA (comfort star rating,
/// preferred BPM, Mania key count, target PP) and recommends unowned beatmaps for Farm PP, Skill Push, or Warm-Up.
/// </summary>
public sealed class MapRecommenderService
{
    private readonly OsuProfileService _profileService;
    private readonly MirrorApiService _mirrorApi;

    public MapRecommenderService(OsuProfileService profileService, MirrorApiService mirrorApi)
    {
        _profileService = profileService;
        _mirrorApi = mirrorApi;
    }

    public async Task<RecommendationResult> GetRecommendationsAsync(
        RecommendationRequest request,
        string preferredMirror,
        Func<long, bool> isOwned,
        CancellationToken ct = default)
    {
        var preset = NormalizePreset(request.Preset);
        var requestedMode = NormalizeMode(request.Mode);

        List<OsuScoreItem> topPlays = [];
        var resolvedUsername = request.Username?.Trim() ?? string.Empty;
        var resolvedMode = requestedMode == "auto" ? "osu" : requestedMode;

        if (!string.IsNullOrWhiteSpace(resolvedUsername))
        {
            try
            {
                var modeParam = requestedMode == "auto" ? null : requestedMode;
                var (profile, _, best, _) = await _profileService.FetchProfileAsync(
                    resolvedUsername,
                    modeParam,
                    isOwned,
                    ct);

                if (profile is not null)
                {
                    resolvedUsername = profile.Username;
                    resolvedMode = string.IsNullOrWhiteSpace(profile.Mode)
                        ? resolvedMode
                        : profile.Mode.ToLowerInvariant();
                }

                if (best.Count > 0)
                {
                    topPlays = best;
                }
            }
            catch
            {
                // Fall back gracefully to manual/default DNA if profile lookup is temporarily unreachable
            }
        }

        var dna = BuildSkillDna(
            resolvedUsername,
            resolvedMode,
            preset,
            topPlays,
            request.ManualStars,
            request.KeyCountFilter);

        var query = BuildSearchQuery(dna, preset, request.KeyCountFilter);
        var searchRes = await _mirrorApi.SearchAsync(query, preferredMirror, isOwned, ct);

        // If strict BPM/CS filters yielded too few candidates, widen search automatically
        if (searchRes.Items.Count < 6 && (query.MinBpm.HasValue || query.MaxBpm.HasValue))
        {
            query.MinBpm = null;
            query.MaxBpm = null;
            var broader = await _mirrorApi.SearchAsync(query, preferredMirror, isOwned, ct);
            if (broader.Items.Count > searchRes.Items.Count)
                searchRes = broader;
        }

        var ranked = ScoreAndRankCandidates(searchRes.Items, dna, preset, request.KeyCountFilter, isOwned)
            .Take(Math.Clamp(request.Limit, 6, 36))
            .ToList();

        return new RecommendationResult
        {
            Preset = preset,
            Dna = dna,
            Items = ranked,
            MirrorUsed = searchRes.MirrorUsed,
            Error = searchRes.Error,
        };
    }

    public static SkillProfileDna BuildSkillDna(
        string username,
        string mode,
        string preset,
        IReadOnlyList<OsuScoreItem> topPlays,
        double? manualStarsOverride = null,
        int? keyCountFilter = null)
    {
        var normalizedMode = NormalizeMode(mode);
        if (normalizedMode == "auto") normalizedMode = "osu";
        var modeInt = ModeToInt(normalizedMode);

        double comfortStars = manualStarsOverride is > 0.5 and <= 15.0 ? manualStarsOverride.Value : 4.8;
        double minBpm = 140;
        double maxBpm = 210;
        double targetPp = 200;
        int? preferredKeyCount = keyCountFilter;

        var validPlays = topPlays
            .Where(s => s.DifficultyRating > 0.5)
            .Take(20)
            .ToList();

        if (validPlays.Count >= 3)
        {
            var sortedStars = validPlays.Select(s => s.DifficultyRating).OrderBy(x => x).ToList();
            if (manualStarsOverride is null or <= 0.5)
            {
                comfortStars = Percentile(sortedStars, 0.50);
            }

            var sortedBpms = validPlays.Where(s => s.Bpm > 40).Select(s => s.Bpm).OrderBy(x => x).ToList();
            if (sortedBpms.Count >= 3)
            {
                minBpm = Math.Max(70, Math.Round(Percentile(sortedBpms, 0.20) - 18));
                maxBpm = Math.Min(320, Math.Round(Percentile(sortedBpms, 0.80) + 22));
            }

            var pps = validPlays.Where(s => (s.Pp ?? 0) > 0).Select(s => s.Pp!.Value).OrderByDescending(x => x).Take(12).ToList();
            if (pps.Count > 0)
            {
                targetPp = Math.Round(pps.Average());
            }
        }

        var (minStar, maxStar) = preset switch
        {
            "push" => (Math.Max(1.0, comfortStars + 0.30), Math.Min(12.0, comfortStars + 0.95)),
            "warmup" => (Math.Max(1.0, comfortStars - 0.95), Math.Max(1.6, comfortStars - 0.25)),
            _ => (Math.Max(1.0, comfortStars - 0.20), Math.Min(12.0, comfortStars + 0.35)),
        };

        return new SkillProfileDna
        {
            Username = username,
            Mode = normalizedMode,
            ModeInt = modeInt,
            ComfortStars = Math.Round(comfortStars, 2),
            MinTargetStars = Math.Round(minStar, 2),
            MaxTargetStars = Math.Round(maxStar, 2),
            MinBpm = Math.Round(minBpm),
            MaxBpm = Math.Round(maxBpm),
            TargetPp = Math.Round(targetPp),
            PreferredKeyCount = preferredKeyCount,
            SampledTopPlays = validPlays.Count,
        };
    }

    private static BeatmapSearchQuery BuildSearchQuery(SkillProfileDna dna, string preset, int? keyCountFilter)
    {
        var sort = preset switch
        {
            "push" => "favourites_desc",
            "warmup" => "ranked_desc",
            _ => "plays_desc",
        };

        var status = preset == "push" ? "leaderboard" : "ranked";

        var q = new BeatmapSearchQuery
        {
            Query = string.Empty,
            Mode = dna.ModeInt,
            Status = status,
            Sort = sort,
            Offset = 0,
            Limit = 36,
            MinStars = dna.MinTargetStars,
            MaxStars = dna.MaxTargetStars,
            HideOwned = true,
            IncludeNsfw = false,
        };

        // Soft BPM bracket for warm-up and farm
        if (dna.SampledTopPlays >= 3 && preset != "push")
        {
            q.MinBpm = Math.Max(60, dna.MinBpm - 15);
            q.MaxBpm = Math.Min(340, dna.MaxBpm + 20);
        }

        if (dna.ModeInt == 3 && keyCountFilter is >= 1 and <= 18)
        {
            q.MinCs = keyCountFilter.Value - 0.1;
            q.MaxCs = keyCountFilter.Value + 0.1;
        }

        return q;
    }

    public static List<RecommendedBeatmapItem> ScoreAndRankCandidates(
        IReadOnlyList<BeatmapsetItem> candidates,
        SkillProfileDna dna,
        string preset,
        int? keyCountFilter,
        Func<long, bool> isOwned)
    {
        var idealStars = (dna.MinTargetStars + dna.MaxTargetStars) / 2.0;
        var results = new List<RecommendedBeatmapItem>();

        foreach (var set in candidates)
        {
            if (set.Owned || isOwned(set.Id) || set.Beatmaps.Count == 0)
                continue;

            var matchingDiffs = set.Beatmaps
                .Where(d => d.ModeInt == dna.ModeInt)
                .Where(d => dna.ModeInt != 3 || keyCountFilter is null || (int)Math.Round(d.Cs) == keyCountFilter.Value)
                .ToList();

            if (matchingDiffs.Count == 0)
                continue;

            var bestDiff = matchingDiffs
                .OrderBy(d => Math.Abs(d.DifficultyRating - idealStars))
                .First();

            var ppEst = BeatmapPpEstimator.Estimate(bestDiff);
            var targetAccPp = preset == "farm" ? ppEst.Acc98 : (preset == "push" ? ppEst.Acc95 : ppEst.Acc99);
            var starDist = Math.Abs(bestDiff.DifficultyRating - idealStars);

            // Score 0..100 based on star proximity, BPM comfort, popularity, and PP relevance
            var score = 100.0 - starDist * 28.0;

            if (set.Bpm >= dna.MinBpm && set.Bpm <= dna.MaxBpm)
                score += 10.0;

            if (dna.TargetPp > 0)
            {
                var ppRatio = targetAccPp / dna.TargetPp;
                if (preset == "farm" && ppRatio is >= 0.85 and <= 1.25)
                    score += 14.0;
                else if (preset == "push" && ppRatio >= 1.05)
                    score += 10.0;
                else if (preset == "warmup" && ppRatio is >= 0.55 and <= 0.95)
                    score += 8.0;
            }

            // Reward well-loved / well-tested maps
            score += Math.Min(12.0, Math.Log10(Math.Max(10, set.FavouriteCount)) * 3.5);

            var keyTag = dna.ModeInt == 3 && bestDiff.Cs is >= 1 and <= 18
                ? $"{(int)Math.Round(bestDiff.Cs)}K · "
                : string.Empty;

            var reason = preset switch
            {
                "push" => $"{keyTag}★ {bestDiff.DifficultyRating:0.00} (+{Math.Max(0.1, bestDiff.DifficultyRating - dna.ComfortStars):0.0}★) · ~{Math.Round(ppEst.Ss)}pp SS",
                "warmup" => $"{keyTag}★ {bestDiff.DifficultyRating:0.00} · {Math.Round(set.Bpm)} BPM · Warm-up",
                _ => $"{keyTag}★ {bestDiff.DifficultyRating:0.00} · ~{Math.Round(ppEst.Acc98)}pp (98%) / {Math.Round(ppEst.Ss)}pp SS",
            };

            results.Add(new RecommendedBeatmapItem
            {
                Beatmapset = set,
                MatchScore = Math.Round(Math.Clamp(score, 10, 100), 1),
                MatchedStars = Math.Round(bestDiff.DifficultyRating, 2),
                EstimatedTargetPp = Math.Round(preset == "farm" ? ppEst.Acc98 : ppEst.Ss),
                MatchedDiffName = bestDiff.Version,
                MatchReason = reason,
            });
        }

        return results
            .OrderByDescending(r => r.MatchScore)
            .ToList();
    }

    private static double Percentile(List<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        var idx = Math.Clamp(p * (sorted.Count - 1), 0, sorted.Count - 1);
        var lo = (int)Math.Floor(idx);
        var hi = (int)Math.Ceiling(idx);
        if (lo == hi) return sorted[lo];
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (idx - lo);
    }

    private static string NormalizePreset(string? raw) => (raw ?? string.Empty).ToLowerInvariant() switch
    {
        "push" => "push",
        "warmup" => "warmup",
        _ => "farm",
    };

    private static string NormalizeMode(string? raw) => (raw ?? string.Empty).ToLowerInvariant() switch
    {
        "osu" or "std" => "osu",
        "taiko" => "taiko",
        "fruits" or "catch" => "fruits",
        "mania" => "mania",
        _ => "auto",
    };

    private static int ModeToInt(string mode) => mode switch
    {
        "taiko" => 1,
        "fruits" => 2,
        "mania" => 3,
        _ => 0,
    };
}
