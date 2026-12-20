import type { BeatmapDifficulty, BeatmapsetItem } from '../types/api';

export interface ModSelection {
  hd: boolean;
  hr: boolean;
  dt: boolean;
  ez: boolean;
  ht: boolean;
}

export const NO_MODS: ModSelection = {
  hd: false,
  hr: false,
  dt: false,
  ez: false,
  ht: false,
};

export interface AdjustedDifficultyStats {
  sr: number;
  ar: number;
  cs: number;
  od: number;
  hp: number;
  bpm: number;
  totalLength: number;
  hitLength: number;
  arPreemptMs: number;
  odWindowMs: number;
}

export interface PpEstimateResult {
  ss: number;
  acc99: number;
  acc98: number;
  acc95: number;
  adjusted: AdjustedDifficultyStats;
}

export function applyModStats(diff: BeatmapDifficulty, mods: ModSelection = NO_MODS): AdjustedDifficultyStats {
  let sr = Math.max(0.05, diff.difficultyRating);
  let ar = diff.ar;
  let cs = diff.cs;
  let od = diff.od;
  let hp = diff.hp;
  let bpm = diff.bpm;
  let totalLength = diff.totalLength;
  let hitLength = diff.hitLength;

  const totalObj = Math.max(1, diff.countCircles + diff.countSliders + diff.countSpinners);
  const circleRatio = Math.max(0.2, Math.min(1.0, diff.countCircles / totalObj));

  // HR / EZ
  if (mods.hr) {
    cs = Math.min(10, cs * 1.3);
    ar = Math.min(10, ar * 1.4);
    od = Math.min(10, od * 1.4);
    hp = Math.min(10, hp * 1.4);
  } else if (mods.ez) {
    cs *= 0.5;
    ar *= 0.5;
    od *= 0.5;
    hp *= 0.5;
  }

  // DT / HT clock scaling
  const rate = mods.dt ? 1.5 : mods.ht ? 0.75 : 1.0;
  let arPreemptMs = ar <= 5 ? 1800 - 120 * ar : 1200 - 150 * (ar - 5);
  let odWindowMs = diff.modeInt === 1 ? 50 - 3 * od : 80 - 6 * od;

  if (Math.abs(rate - 1) > 0.01) {
    bpm = bpm * rate;
    totalLength = Math.round(totalLength / rate);
    hitLength = Math.round(hitLength / rate);

    arPreemptMs = arPreemptMs / rate;
    ar = arPreemptMs > 1200 ? (1800 - arPreemptMs) / 120 : 5 + (1200 - arPreemptMs) / 150;
    ar = Math.max(0, Math.min(11, ar));

    odWindowMs = odWindowMs / rate;
    od = diff.modeInt === 1 ? (50 - odWindowMs) / 3 : (80 - odWindowMs) / 6;
    od = Math.max(0, Math.min(11.11, od));
  }

  // Star rating mod approximation
  if (mods.hr) {
    if (diff.modeInt === 0) sr *= 1.04 + 0.012 * Math.max(0, cs - 4);
    else if (diff.modeInt === 2) sr *= 1.08;
  } else if (mods.ez) {
    sr *= 0.88;
  }

  if (mods.dt) {
    if (diff.modeInt === 0) sr *= 1.36 + 0.1 * circleRatio;
    else if (diff.modeInt === 1) sr *= 1.35;
    else if (diff.modeInt === 2) sr *= 1.36;
    else sr *= 1.38;
  } else if (mods.ht) {
    sr *= 0.74;
  }

  if (mods.hd && diff.modeInt === 0) {
    sr *= 1.015;
  }

  return {
    sr: Math.round(sr * 100) / 100,
    ar: Math.round(ar * 10) / 10,
    cs: Math.round(cs * 10) / 10,
    od: Math.round(od * 10) / 10,
    hp: Math.round(hp * 10) / 10,
    bpm: Math.round(bpm),
    totalLength,
    hitLength,
    arPreemptMs: Math.round(arPreemptMs),
    odWindowMs: Math.round(odWindowMs * 10) / 10,
  };
}

function computeModePp(
  modeInt: number,
  sr: number,
  ar: number,
  od: number,
  circles: number,
  totalObjects: number,
  mods: ModSelection,
  acc: number
): number {
  if (modeInt === 1) {
    // osu!taiko
    const diffPp =
      (Math.pow(5 * Math.max(1, sr / 0.115) - 4, 2.25) / 1150) *
      (1 + 0.1 * Math.min(1, totalObjects / 1500));
    const hitWindow = Math.max(15, 50 - 3 * od);
    const accPp =
      Math.pow(60 / hitWindow, 1.1) *
      Math.pow(acc, 15) *
      1000 *
      Math.min(1.15, Math.pow(totalObjects / 1500, 0.3));
    const combined = Math.pow(Math.pow(diffPp, 1.1) + Math.pow(accPp, 1.1), 1 / 1.1);
    return Math.max(0, combined * 1.13 * (mods.hd ? 1.025 : 1) * (mods.hr ? 1.05 : 1));
  }

  if (modeInt === 2) {
    // osu!catch
    const lenBonus =
      0.95 +
      0.3 * Math.min(1, totalObjects / 2500) +
      (totalObjects > 2500 ? Math.log10(totalObjects / 2500) * 0.475 : 0);
    const arBonus = ar > 9 ? 1 + 0.1 * (ar - 9) : ar < 8 ? 1 + 0.025 * (8 - ar) : 1;
    const hdFactor = mods.hd ? 1.05 + 0.075 * Math.max(0, 10 - ar) : 1;
    return Math.max(
      0,
      (Math.pow(5 * Math.max(1, sr / 0.0049) - 4, 2) / 100000) *
        lenBonus *
        Math.pow(acc, 5.5) *
        arBonus *
        hdFactor
    );
  }

  if (modeInt === 3) {
    // osu!mania
    const accScale = acc >= 0.9999 ? 1 : Math.max(0, 5 * (acc * 0.996) - 4);
    const lenBonus = 1 + 0.1 * Math.min(1, totalObjects / 1500);
    return Math.max(0, 8 * Math.pow(Math.max(sr - 0.15, 0.05), 2.2) * accScale * lenBonus);
  }

  // Official osu! SR identity: SR = aim + speed + 0.5 * |aim - speed| -> balanced 0.51 / 0.47
  const aimSr = sr * 0.51;
  const speedSr = sr * 0.47;
  const baseStrain = (s: number) => Math.pow(5 * Math.max(1, s / 0.0675) - 4, 3) / 100000;
  const lenBonus =
    0.95 +
    0.4 * Math.min(1, totalObjects / 2000) +
    (totalObjects > 2000 ? Math.log10(totalObjects / 2000) * 0.5 : 0);

  let arBonus = 0;
  if (ar > 10.33) arBonus = 0.3 * (ar - 10.33);
  else if (ar < 8) arBonus = 0.01 * (8 - ar);
  const arFactor = 1 + arBonus * Math.min(1, totalObjects / 1000);
  const hdFactor = mods.hd ? 1 + 0.04 * Math.max(0, 12 - ar) : 1;

  const aimPp =
    baseStrain(aimSr) *
    lenBonus *
    arFactor *
    hdFactor *
    (0.5 + acc / 2) *
    (0.98 + Math.pow(od, 2) / 2500);
  const speedPp =
    baseStrain(speedSr) *
    lenBonus *
    (0.95 + Math.pow(od, 2) / 750) *
    Math.pow(acc, (14.5 - Math.max(od, 8)) / 2);
  let accPp =
    Math.pow(1.52163, od) *
    Math.pow(acc, 24) *
    2.83 *
    Math.min(1.15, Math.pow(Math.max(1, circles) / 1000, 0.3));
  if (mods.hd) accPp *= 1.08;

  const combined = Math.pow(
    Math.pow(Math.max(0, aimPp), 1.1) +
      Math.pow(Math.max(0, speedPp), 1.1) +
      Math.pow(Math.max(0, accPp), 1.1),
    1 / 1.1
  );
  return Math.max(0, combined * 1.15);
}

export function estimateBeatmapPp(diff: BeatmapDifficulty, mods: ModSelection = NO_MODS): PpEstimateResult {
  const adjusted = applyModStats(diff, mods);
  let circles = Math.max(0, diff.countCircles);
  let totalObjects = diff.countCircles + diff.countSliders + diff.countSpinners;
  if (totalObjects <= 1 && diff.totalLength > 0) {
    totalObjects = Math.max(80, Math.round(diff.totalLength * Math.max(1.5, adjusted.sr * 0.85)));
    circles = Math.round(totalObjects * 0.65);
  }
  totalObjects = Math.max(1, totalObjects);

  return {
    ss: Math.round(computeModePp(diff.modeInt, adjusted.sr, adjusted.ar, adjusted.od, circles, totalObjects, mods, 1.0)),
    acc99: Math.round(computeModePp(diff.modeInt, adjusted.sr, adjusted.ar, adjusted.od, circles, totalObjects, mods, 0.99)),
    acc98: Math.round(computeModePp(diff.modeInt, adjusted.sr, adjusted.ar, adjusted.od, circles, totalObjects, mods, 0.98)),
    acc95: Math.round(computeModePp(diff.modeInt, adjusted.sr, adjusted.ar, adjusted.od, circles, totalObjects, mods, 0.95)),
    adjusted,
  };
}

export function getBeatmapsetStarAndPp(
  item: BeatmapsetItem,
  activeModeFilter: number | null = null
): { minStars: number; maxStars: number; maxSsPp: number; maxLength: number } {
  const pool =
    activeModeFilter !== null
      ? item.beatmaps.filter((d) => d.modeInt === activeModeFilter)
      : item.beatmaps;
  const diffs = pool.length > 0 ? pool : item.beatmaps;

  if (diffs.length === 0) {
    return {
      minStars: item.minStars ?? 0,
      maxStars: item.maxStars ?? 0,
      maxSsPp: item.maxSsPp ?? 0,
      maxLength: 0,
    };
  }

  let minStars = Infinity;
  let maxStars = 0;
  let maxSsPp = 0;
  let maxLength = 0;

  for (const d of diffs) {
    if (d.difficultyRating < minStars) minStars = d.difficultyRating;
    if (d.difficultyRating > maxStars) maxStars = d.difficultyRating;
    if (d.totalLength > maxLength) maxLength = d.totalLength;
    const pp = d.estimatedSsPp && d.estimatedSsPp > 0 ? d.estimatedSsPp : estimateBeatmapPp(d).ss;
    if (pp > maxSsPp) maxSsPp = pp;
  }

  return {
    minStars: Number.isFinite(minStars) ? minStars : 0,
    maxStars,
    maxSsPp: Math.round(maxSsPp),
    maxLength,
  };
}
