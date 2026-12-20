using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed record ModFlags(bool Hd = false, bool Hr = false, bool Dt = false, bool Ez = false, bool Ht = false);

public sealed record EstimatedPpBreakdown(
    double AdjustedStars,
    double Ss,
    double Acc99,
    double Acc98,
    double Acc95);

/// <summary>
/// Fast, deterministic PP estimation across all 4 osu! rulesets using official BeatmapDifficulty metadata.
/// Useful for instant browse-time PP previews without downloading .osu files.
/// </summary>
public static class BeatmapPpEstimator
{
    public static EstimatedPpBreakdown Estimate(BeatmapDifficulty diff, ModFlags? mods = null)
    {
        var m = mods ?? new ModFlags();
        var sr = Math.Max(0.05, diff.DifficultyRating);
        var ar = diff.Ar;
        var cs = diff.Cs;
        var od = diff.Od;
        var circles = Math.Max(0, diff.CountCircles);
        var totalObjects = Math.Max(1, diff.CountCircles + diff.CountSliders + diff.CountSpinners);
        if (totalObjects <= 1 && diff.TotalLength > 0)
        {
            // Fallback estimate when a mirror omits hit-object counts
            totalObjects = Math.Max(80, (int)Math.Round(diff.TotalLength * Math.Max(1.5, sr * 0.85)));
            circles = (int)(totalObjects * 0.65);
        }

        // 1. Apply HR / EZ
        if (m.Hr)
        {
            cs = Math.Min(10.0, cs * 1.3);
            ar = Math.Min(10.0, ar * 1.4);
            od = Math.Min(10.0, od * 1.4);
        }
        else if (m.Ez)
        {
            cs *= 0.5;
            ar *= 0.5;
            od *= 0.5;
        }

        // 2. Apply DT / HT clock scaling
        var speedRate = m.Dt ? 1.5 : (m.Ht ? 0.75 : 1.0);
        if (Math.Abs(speedRate - 1.0) > 0.01)
        {
            var preemptMs = ar <= 5.0 ? 1800.0 - 120.0 * ar : 1200.0 - 150.0 * (ar - 5.0);
            var scaledPreempt = preemptMs / speedRate;
            ar = scaledPreempt > 1200.0
                ? (1800.0 - scaledPreempt) / 120.0
                : 5.0 + (1200.0 - scaledPreempt) / 150.0;
            ar = Math.Clamp(ar, 0.0, 11.0);

            if (diff.ModeInt == 1)
            {
                var hitWin = (50.0 - 3.0 * od) / speedRate;
                od = Math.Clamp((50.0 - hitWin) / 3.0, 0.0, 11.11);
            }
            else
            {
                var hitWin = (80.0 - 6.0 * od) / speedRate;
                od = Math.Clamp((80.0 - hitWin) / 6.0, 0.0, 11.11);
            }
        }

        // 3. Mod-adjusted Star Rating approximation
        var circleRatio = Math.Clamp((double)circles / totalObjects, 0.2, 1.0);
        if (m.Hr)
        {
            sr *= diff.ModeInt switch
            {
                0 => 1.04 + 0.012 * Math.Max(0.0, cs - 4.0),
                2 => 1.08,
                _ => 1.0,
            };
        }
        else if (m.Ez)
        {
            sr *= 0.88;
        }

        if (m.Dt)
        {
            sr *= diff.ModeInt switch
            {
                0 => 1.36 + 0.10 * circleRatio,
                1 => 1.35,
                2 => 1.36,
                3 => 1.38,
                _ => 1.36,
            };
        }
        else if (m.Ht)
        {
            sr *= 0.74;
        }

        if (m.Hd && diff.ModeInt == 0)
        {
            sr *= 1.015;
        }

        sr = Math.Round(sr, 2);

        return new EstimatedPpBreakdown(
            AdjustedStars: sr,
            Ss: Math.Round(ComputeModePp(diff.ModeInt, sr, ar, od, circles, totalObjects, m, 1.00)),
            Acc99: Math.Round(ComputeModePp(diff.ModeInt, sr, ar, od, circles, totalObjects, m, 0.99)),
            Acc98: Math.Round(ComputeModePp(diff.ModeInt, sr, ar, od, circles, totalObjects, m, 0.98)),
            Acc95: Math.Round(ComputeModePp(diff.ModeInt, sr, ar, od, circles, totalObjects, m, 0.95)));
    }

    public static double EstimateSsPp(BeatmapDifficulty diff) => Estimate(diff).Ss;

    private static double ComputeModePp(
        int modeInt,
        double sr,
        double ar,
        double od,
        int circles,
        int totalObjects,
        ModFlags mods,
        double acc)
    {
        return modeInt switch
        {
            1 => ComputeTaikoPp(sr, od, totalObjects, mods, acc),
            2 => ComputeCatchPp(sr, ar, totalObjects, mods, acc),
            3 => ComputeManiaPp(sr, totalObjects, acc),
            _ => ComputeStandardPp(sr, ar, od, circles, totalObjects, mods, acc),
        };
    }

    private static double ComputeStandardPp(
        double sr, double ar, double od, int circles, int totalObjects, ModFlags mods, double acc)
    {
        // Official osu! SR identity: SR = aim + speed + 0.5 * |aim - speed| -> balanced 0.51 / 0.47
        var aimSr = sr * 0.51;
        var speedSr = sr * 0.47;

        static double BaseStrain(double s) => Math.Pow(5.0 * Math.Max(1.0, s / 0.0675) - 4.0, 3.0) / 100000.0;

        var lenBonus = 0.95 + 0.4 * Math.Min(1.0, totalObjects / 2000.0)
                       + (totalObjects > 2000 ? Math.Log10(totalObjects / 2000.0) * 0.5 : 0.0);

        var arBonus = 0.0;
        if (ar > 10.33) arBonus = 0.3 * (ar - 10.33);
        else if (ar < 8.0) arBonus = 0.01 * (8.0 - ar);
        var arFactor = 1.0 + arBonus * Math.Min(1.0, totalObjects / 1000.0);

        var hdFactor = mods.Hd ? 1.0 + 0.04 * Math.Max(0.0, 12.0 - ar) : 1.0;

        var aimPp = BaseStrain(aimSr) * lenBonus * arFactor * hdFactor * (0.5 + acc / 2.0) * (0.98 + Math.Pow(od, 2) / 2500.0);
        var speedPp = BaseStrain(speedSr) * lenBonus * (0.95 + Math.Pow(od, 2) / 750.0) * Math.Pow(acc, (14.5 - Math.Max(od, 8.0)) / 2.0);
        var accPp = Math.Pow(1.52163, od) * Math.Pow(acc, 24.0) * 2.83 * Math.Min(1.15, Math.Pow(Math.Max(1, circles) / 1000.0, 0.3));
        if (mods.Hd) accPp *= 1.08;

        var combined = Math.Pow(
            Math.Pow(Math.Max(0, aimPp), 1.1) +
            Math.Pow(Math.Max(0, speedPp), 1.1) +
            Math.Pow(Math.Max(0, accPp), 1.1),
            1.0 / 1.1);

        var mult = 1.15;
        return Math.Max(0.0, combined * mult);
    }

    private static double ComputeTaikoPp(double sr, double od, int totalObjects, ModFlags mods, double acc)
    {
        var diffPp = Math.Pow(5.0 * Math.Max(1.0, sr / 0.115) - 4.0, 2.25) / 1150.0
                     * (1.0 + 0.1 * Math.Min(1.0, totalObjects / 1500.0));
        var hitWindow = Math.Max(15.0, 50.0 - 3.0 * od);
        var accPp = Math.Pow(60.0 / hitWindow, 1.1) * Math.Pow(acc, 15.0) * 1000.0
                    * Math.Min(1.15, Math.Pow(totalObjects / 1500.0, 0.3));

        var combined = Math.Pow(Math.Pow(diffPp, 1.1) + Math.Pow(accPp, 1.1), 1.0 / 1.1);
        var mult = 1.13 * (mods.Hd ? 1.025 : 1.0) * (mods.Hr ? 1.05 : 1.0);
        return Math.Max(0.0, combined * mult);
    }

    private static double ComputeCatchPp(double sr, double ar, int totalObjects, ModFlags mods, double acc)
    {
        var lenBonus = 0.95 + 0.3 * Math.Min(1.0, totalObjects / 2500.0)
                       + (totalObjects > 2500 ? Math.Log10(totalObjects / 2500.0) * 0.475 : 0.0);
        var arBonus = ar > 9.0 ? 1.0 + 0.1 * (ar - 9.0) : (ar < 8.0 ? 1.0 + 0.025 * (8.0 - ar) : 1.0);
        var hdFactor = mods.Hd ? 1.05 + 0.075 * Math.Max(0.0, 10.0 - ar) : 1.0;

        var pp = Math.Pow(5.0 * Math.Max(1.0, sr / 0.0049) - 4.0, 2.0) / 100000.0
                 * lenBonus * Math.Pow(acc, 5.5) * arBonus * hdFactor;
        return Math.Max(0.0, pp);
    }

    private static double ComputeManiaPp(double sr, int totalObjects, double acc)
    {
        // Modern osu!mania strain PP scaling
        var accScale = Math.Max(0.0, 5.0 * (acc * 0.996) - 4.0);
        if (acc >= 0.9999) accScale = 1.0;
        var lenBonus = 1.0 + 0.1 * Math.Min(1.0, totalObjects / 1500.0);
        var pp = 8.0 * Math.Pow(Math.Max(sr - 0.15, 0.05), 2.2) * accScale * lenBonus;
        return Math.Max(0.0, pp);
    }
}
