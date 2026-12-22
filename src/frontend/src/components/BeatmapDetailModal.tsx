import React, { useMemo, useState } from 'react';
import {
  Check,
  Clock,
  Download,
  ExternalLink,
  Film,
  Gauge,
  Heart,
  Info,
  Layers,
  Pause,
  Play,
  Sparkles,
  Star,
  Timer,
  VideoOff,
  X,
} from 'lucide-react';
import type { BeatmapDifficulty, BeatmapsetItem } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { formatCompactNumber, formatLength, getStarColor, getStatusStyle } from '../utils/osuColors';
import { estimateBeatmapPp, NO_MODS, type ModSelection } from '../utils/ppEstimator';
import { hostBridge } from '../services/hostBridge';
import { CountryRankingPanel } from './CountryRankingPanel';
import { ModeIcon } from './ModeIcon';

interface BeatmapDetailModalProps {
  lang: LangCode;
  item: BeatmapsetItem;
  isOwned: boolean;
  isPlayingPreview: boolean;
  username?: string;
  defaultCountryCode?: string;
  isLazerEdition?: boolean;
  onTogglePreview: (item: BeatmapsetItem) => void;
  onDownload: (item: BeatmapsetItem, noVideo: boolean) => void;
  onSearchTag: (tag: string) => void;
  onClose: () => void;
}

const DualStatBar: React.FC<{
  label: string;
  baseValue: number;
  effectiveValue: number;
  max?: number;
  color?: string;
  tooltip?: string;
}> = ({
  label,
  baseValue,
  effectiveValue,
  max = 10,
  color = 'hsl(var(--osu-hue) 86% 65%)',
  tooltip,
}) => {
  const basePct = Math.min(100, Math.max(0, (baseValue / max) * 100));
  const effPct = Math.min(100, Math.max(0, (effectiveValue / max) * 100));
  const delta = Math.round((effectiveValue - baseValue) * 100) / 100;

  return (
    <div title={tooltip} className="flex items-center gap-3">
      <span className="w-28 text-xs font-semibold text-white/70 shrink-0">{label}</span>
      <div className="relative flex-1 h-2 bg-black/55 rounded-full overflow-hidden">
        {/* Ghost base value bar */}
        <div
          className="absolute inset-y-0 left-0 bg-white/15 rounded-full"
          style={{ width: `${basePct}%` }}
        />
        {/* Mod-adjusted effective bar */}
        <div
          className="relative h-full rounded-full transition-all duration-200 ease-osu-out"
          style={{ width: `${effPct}%`, backgroundColor: color }}
        />
      </div>
      <div className="w-20 text-right text-xs font-bold tabular-nums shrink-0">
        <span className={delta > 0.05 ? 'text-rose-300' : delta < -0.05 ? 'text-emerald-300' : 'text-white'}>
          {effectiveValue.toFixed(max > 11 ? 2 : 1)}
        </span>
        {Math.abs(delta) >= 0.05 && (
          <span className={`ml-1 text-[10px] ${delta > 0 ? 'text-rose-400' : 'text-emerald-400'}`}>
            ({delta > 0 ? '+' : ''}
            {delta.toFixed(1)})
          </span>
        )}
      </div>
    </div>
  );
};

export const BeatmapDetailModal: React.FC<BeatmapDetailModalProps> = ({
  lang,
  item,
  isOwned,
  isPlayingPreview,
  username,
  defaultCountryCode,
  isLazerEdition = false,
  onTogglePreview,
  onDownload,
  onSearchTag,
  onClose,
}) => {
  const t = TRANSLATIONS[lang];
  const sortedDiffs = useMemo(
    () => [...item.beatmaps].sort((a, b) => a.modeInt - b.modeInt || a.difficultyRating - b.difficultyRating),
    [item.beatmaps]
  );

  const [selectedDiffId, setSelectedDiffId] = useState<number>(
    sortedDiffs[sortedDiffs.length - 1]?.id ?? 0
  );
  const [mods, setMods] = useState<ModSelection>(NO_MODS);

  const activeDiff: BeatmapDifficulty | undefined =
    sortedDiffs.find((d) => d.id === selectedDiffId) ?? sortedDiffs[0];

  const ppCalc = useMemo(
    () => (activeDiff ? estimateBeatmapPp(activeDiff, mods) : null),
    [activeDiff, mods]
  );

  const toggleMod = (key: keyof ModSelection | 'nm') => {
    if (key === 'nm') {
      setMods(NO_MODS);
      return;
    }
    setMods((prev) => {
      const next = { ...prev, [key]: !prev[key] };
      // Enforce osu! mutual exclusions: HR <-> EZ, DT <-> HT
      if (key === 'hr' && next.hr) next.ez = false;
      if (key === 'ez' && next.ez) next.hr = false;
      if (key === 'dt' && next.dt) next.ht = false;
      if (key === 'ht' && next.ht) next.dt = false;
      return next;
    });
  };

  const isNoMod = !mods.hd && !mods.hr && !mods.dt && !mods.ez && !mods.ht;

  const statusStyle = getStatusStyle(item.status);
  const bannerUrl =
    item.covers?.cover2x ||
    item.covers?.cover ||
    `https://assets.ppy.sh/beatmaps/${item.id}/covers/cover.jpg`;

  const tagsList = useMemo(
    () => item.tags.split(/\s+/).filter(Boolean).slice(0, 24),
    [item.tags]
  );

  const passRate =
    activeDiff && activeDiff.playcount > 0
      ? (activeDiff.passcount / activeDiff.playcount) * 100
      : 0;

  const totalObjects = activeDiff
    ? activeDiff.countCircles + activeDiff.countSliders + activeDiff.countSpinners
    : 0;
  const effHitLen = ppCalc ? Math.max(1, ppCalc.adjusted.hitLength || ppCalc.adjusted.totalLength) : 1;
  const notesPerSec = totalObjects > 0 ? (totalObjects / effHitLen).toFixed(1) : '—';

  const circlePct = totalObjects > 0 && activeDiff ? (activeDiff.countCircles / totalObjects) * 100 : 0;
  const sliderPct = totalObjects > 0 && activeDiff ? (activeDiff.countSliders / totalObjects) * 100 : 0;
  const spinnerPct = totalObjects > 0 && activeDiff ? (activeDiff.countSpinners / totalObjects) * 100 : 0;

  const effStarColor = ppCalc ? getStarColor(ppCalc.adjusted.sr) : getStarColor(0);

  return (
    <div
      onClick={onClose}
      className="fixed inset-0 z-40 bg-black/75 backdrop-blur-md animate-backdrop-in flex items-center justify-center p-4"
    >
      <div
        onClick={(e) => e.stopPropagation()}
        className="w-full max-w-3xl max-h-[89vh] flex flex-col rounded-2xl overflow-hidden bg-osu-surface/[0.98] border border-white/15 ring-1 ring-osu-accent/20 shadow-osu-modal animate-osu-in"
      >
        {/* Hero Banner */}
        <div className="relative h-52 shrink-0 overflow-hidden">
          <img src={bannerUrl} alt={item.title} className="w-full h-full object-cover" />
          <div className="absolute inset-0 bg-gradient-to-b from-black/45 via-black/75 to-osu-surface" />

          {/* Top Bar */}
          <div className="absolute top-3 left-4 right-4 flex items-center justify-between gap-2">
            <div className="flex items-center gap-1.5">
              <span className={`px-2 py-0.5 rounded-md text-[10px] font-extrabold border backdrop-blur-sm ${statusStyle.className}`}>
                {statusStyle.label}
              </span>
              {isOwned && (
                <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md text-[10px] font-extrabold bg-emerald-400/90 text-slate-950">
                  <Check className="w-3 h-3 stroke-[3]" />
                  {t.ownedBadge}
                </span>
              )}
              <span className="text-[11px] text-white/65 bg-black/45 px-2 py-0.5 rounded-md border border-white/10 tabular-nums">
                #{item.id}
              </span>
            </div>

            <div className="flex items-center gap-1.5">
              <button
                type="button"
                onClick={() => hostBridge.openExternalUrl(`https://osu.ppy.sh/beatmapsets/${item.id}`)}
                className="flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-xs font-semibold bg-black/60 hover:bg-black/80 backdrop-blur-sm text-white/90 border border-white/15 transition-colors"
              >
                <ExternalLink className="w-3.5 h-3.5" />
                <span>{t.openOnOsuWeb}</span>
              </button>
              <button
                type="button"
                onClick={onClose}
                className="p-1.5 rounded-lg bg-black/60 hover:bg-rose-500/40 backdrop-blur-sm text-white border border-white/15 transition-colors"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
          </div>

          {/* Bottom Metadata + Action Dock */}
          <div className="absolute bottom-3.5 left-5 right-5 flex flex-wrap items-end justify-between gap-3">
            <div className="min-w-0 flex-1 max-w-[62%]">
              <h2 className="text-xl font-black text-white truncate drop-shadow">{item.title}</h2>
              <p className="text-sm text-white/85 truncate">{item.artist}</p>
              <p className="text-xs text-white/65 mt-1 flex items-center gap-2 flex-wrap">
                <span>
                  {t.mappedBy} <span className="text-white font-semibold">{item.creator}</span>
                </span>
                <span>·</span>
                <span className="inline-flex items-center gap-1 tabular-nums">
                  <Heart className="w-3 h-3 text-pink-400" />
                  {formatCompactNumber(item.favouriteCount)}
                </span>
                <span>·</span>
                <span className="tabular-nums">{formatCompactNumber(item.playCount)} plays</span>
              </p>
            </div>

            <div className="flex items-center gap-2 shrink-0">
              <button
                type="button"
                onClick={() => onTogglePreview(item)}
                className={`p-2.5 rounded-xl border text-white transition-all ${
                  isPlayingPreview
                    ? 'bg-osu-accent text-osu-bgDeep border-osu-accent shadow-osu-glow'
                    : 'bg-black/65 hover:bg-black/85 border-white/25'
                }`}
                title={t.previewPlaying}
              >
                {isPlayingPreview ? (
                  <Pause className="w-4 h-4 fill-current" />
                ) : (
                  <Play className="w-4 h-4 fill-current ml-0.5" />
                )}
              </button>

              <button
                type="button"
                onClick={() => onDownload(item, true)}
                className="flex items-center gap-1.5 px-3.5 py-2.5 rounded-xl bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep font-extrabold text-xs shadow-osu-glow transition-all"
              >
                <VideoOff className="w-3.5 h-3.5" />
                <span>{t.downloadNoVideo}</span>
              </button>

              <button
                type="button"
                onClick={() => onDownload(item, false)}
                className="flex items-center gap-1.5 px-3 py-2.5 rounded-xl bg-osu-bg/90 hover:bg-osu-cardHover text-white font-semibold text-xs border border-white/15 transition-all"
              >
                {item.video ? <Film className="w-3.5 h-3.5" /> : <Download className="w-3.5 h-3.5" />}
                <span>{item.video ? t.downloadWithVideo : 'Full .osz'}</span>
              </button>
            </div>
          </div>
        </div>

        {/* Body */}
        <div className="flex-1 overflow-y-auto p-5 space-y-4">
          {/* Difficulty Selector (capped max-height for large packs) */}
          <div>
            <div className="flex items-center justify-between mb-2">
              <h3 className="text-[11px] font-extrabold uppercase tracking-wider text-white/55">
                {t.difficulties} ({sortedDiffs.length})
              </h3>

              {/* Mod Simulator Pills */}
              <div className="flex items-center gap-1 bg-black/35 p-0.5 rounded-lg border border-white/10">
                {(
                  [
                    { id: 'nm', label: 'NM', active: isNoMod, activeCls: 'bg-white/20 text-white' },
                    { id: 'hd', label: 'HD', active: mods.hd, activeCls: 'bg-amber-400/25 text-amber-200 border-amber-300/50' },
                    { id: 'hr', label: 'HR', active: mods.hr, activeCls: 'bg-rose-500/30 text-rose-200 border-rose-400/50' },
                    { id: 'dt', label: 'DT', active: mods.dt, activeCls: 'bg-violet-500/30 text-violet-200 border-violet-400/50' },
                    { id: 'ez', label: 'EZ', active: mods.ez, activeCls: 'bg-emerald-500/25 text-emerald-200 border-emerald-400/50' },
                    { id: 'ht', label: 'HT', active: mods.ht, activeCls: 'bg-sky-500/25 text-sky-200 border-sky-400/50' },
                  ] as const
                ).map((m) => (
                  <button
                    key={m.id}
                    type="button"
                    onClick={() => toggleMod(m.id)}
                    className={`px-2 py-0.5 rounded-md text-[10.5px] font-extrabold border transition-all ${
                      m.active
                        ? `${m.activeCls} border-current/40`
                        : 'border-transparent text-white/55 hover:text-white hover:bg-white/5'
                    }`}
                  >
                    {m.label}
                  </button>
                ))}
              </div>
            </div>

            <div className="max-h-[88px] overflow-y-auto pr-1 flex flex-wrap gap-1.5">
              {sortedDiffs.map((diff) => {
                const active = activeDiff?.id === diff.id;
                const { bg, text, isDarkStar } = getStarColor(diff.difficultyRating);
                const estSs = diff.estimatedSsPp ?? estimateBeatmapPp(diff).ss;
                return (
                  <button
                    key={diff.id}
                    type="button"
                    onClick={() => setSelectedDiffId(diff.id)}
                    className={`flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-xs font-semibold border transition-all ${
                      active
                        ? 'bg-osu-bg border-osu-accent text-white ring-2 ring-osu-accent/30'
                        : 'bg-osu-bg/50 border-white/10 text-white/75 hover:text-white hover:border-white/25'
                    }`}
                  >
                    <ModeIcon mode={diff.modeInt} className="w-3.5 h-3.5 opacity-80" />
                    <span
                      className={`px-1.5 py-0.5 rounded text-[10px] font-black tabular-nums ${
                        isDarkStar ? 'border border-[#FFD966]/55' : ''
                      }`}
                      style={{ backgroundColor: bg, color: text }}
                    >
                      ★ {diff.difficultyRating.toFixed(2)}
                    </span>
                    <span className="max-w-[155px] truncate">{diff.version}</span>
                    {estSs > 0 && (
                      <span className="text-[10px] font-bold text-amber-200/80 tabular-nums">~{Math.round(estSs)}pp</span>
                    )}
                  </button>
                );
              })}
            </div>
          </div>

          {/* Estimated Total PP Breakdown Strip (Star Rating + 95% | 98% | 99% | 100% SS) */}
          {activeDiff && ppCalc && (
            <div className="rounded-xl bg-osu-bg/80 border border-white/10 p-3.5 space-y-2.5">
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <Sparkles className="w-3.5 h-3.5 text-osu-accent" />
                  <span className="text-xs font-extrabold text-white">
                    {lang === 'vi' ? 'Star Rating & PP ước tính (Full Combo)' : 'Star Rating & Estimated PP (Full Combo)'}
                  </span>
                  <span
                    className={`px-2 py-0.5 rounded-md text-[11px] font-black tabular-nums ${
                      effStarColor.isDarkStar ? 'border border-[#FFD966]/55' : ''
                    }`}
                    style={{ backgroundColor: effStarColor.bg, color: effStarColor.text }}
                  >
                    ★ {ppCalc.adjusted.sr.toFixed(2)}
                  </span>
                </div>
                <span
                  title={
                    lang === 'vi'
                      ? 'Ước tính nhanh từ thông số beatmap (PP thực tế có thể chênh nhẹ theo cấu trúc slider/stream).'
                      : 'Fast estimate from beatmap metadata (actual PP varies slightly by map geometry).'
                  }
                  className="inline-flex items-center gap-1 text-[10.5px] text-white/45"
                >
                  <Info className="w-3 h-3" />
                  <span>~Est.</span>
                </span>
              </div>

              <div className="grid grid-cols-4 gap-2 tabular-nums">
                {[
                  { label: '95% FC', val: ppCalc.acc95, cls: 'text-emerald-300 border-emerald-400/25 bg-emerald-500/10' },
                  { label: '98% FC', val: ppCalc.acc98, cls: 'text-sky-300 border-sky-400/25 bg-sky-500/10' },
                  { label: '99% FC', val: ppCalc.acc99, cls: 'text-violet-200 border-violet-400/30 bg-violet-500/10' },
                  { label: '100% SS', val: ppCalc.ss, cls: 'text-amber-200 border-amber-300/45 bg-amber-400/15' },
                ].map((tier) => (
                  <div key={tier.label} className={`rounded-lg border px-3 py-2 text-center ${tier.cls}`}>
                    <div className="text-[10px] font-bold opacity-80">{tier.label}</div>
                    <div className="text-base font-black text-white mt-0.5">
                      ~{tier.val.toLocaleString()}
                      <span className="text-[10.5px] font-bold ml-0.5 opacity-85">pp</span>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* Mod-Reactive Stats + Visual Object Composition & Pass Rate */}
          {activeDiff && ppCalc && (
            <div className="grid grid-cols-1 md:grid-cols-2 gap-4 bg-osu-bg/65 border border-white/10 rounded-xl p-4">
              <div className="space-y-2.5">
                <DualStatBar
                  label={activeDiff.modeInt === 3 ? 'Keys (CS)' : 'Circle Size (CS)'}
                  baseValue={activeDiff.cs}
                  effectiveValue={ppCalc.adjusted.cs}
                />
                <DualStatBar
                  label="HP Drain (HP)"
                  baseValue={activeDiff.hp}
                  effectiveValue={ppCalc.adjusted.hp}
                />
                <DualStatBar
                  label="Accuracy (OD)"
                  baseValue={activeDiff.od}
                  effectiveValue={ppCalc.adjusted.od}
                  max={11}
                  tooltip={`300 window: ±${ppCalc.adjusted.odWindowMs} ms`}
                />
                <DualStatBar
                  label="Approach (AR)"
                  baseValue={activeDiff.ar}
                  effectiveValue={ppCalc.adjusted.ar}
                  max={11}
                  tooltip={`Preempt: ${ppCalc.adjusted.arPreemptMs} ms`}
                />
                <DualStatBar
                  label="Star Rating"
                  baseValue={activeDiff.difficultyRating}
                  effectiveValue={ppCalc.adjusted.sr}
                  max={12}
                  color={effStarColor.isDarkStar ? '#FFD966' : effStarColor.bg}
                />
              </div>

              <div className="grid grid-cols-2 gap-2.5 content-start">
                <div className="bg-osu-surface/80 rounded-lg p-2.5 border border-white/8">
                  <div className="text-[10.5px] text-white/55 flex items-center gap-1">
                    <Timer className="w-3 h-3" /> Length
                  </div>
                  <div className="text-sm font-bold text-white mt-0.5 tabular-nums">
                    {formatLength(ppCalc.adjusted.totalLength)}{' '}
                    <span className="text-[10.5px] font-normal text-white/50">
                      (drain {formatLength(ppCalc.adjusted.hitLength)})
                    </span>
                  </div>
                </div>

                <div className="bg-osu-surface/80 rounded-lg p-2.5 border border-white/8">
                  <div className="text-[10.5px] text-white/55 flex items-center gap-1">
                    <Gauge className="w-3 h-3" /> BPM
                  </div>
                  <div className="text-sm font-bold text-white mt-0.5 tabular-nums">
                    {ppCalc.adjusted.bpm || Math.round(item.bpm)}
                    <span className="text-[10.5px] font-normal text-white/50 ml-1.5">· {notesPerSec} obj/s</span>
                  </div>
                </div>

                <div className="bg-osu-surface/80 rounded-lg p-2.5 border border-white/8">
                  <div className="text-[10.5px] text-white/55 flex items-center gap-1">
                    <Star className="w-3 h-3" /> {t.maxCombo}
                  </div>
                  <div className="text-sm font-bold text-white mt-0.5 tabular-nums">
                    {activeDiff.maxCombo ? `${activeDiff.maxCombo.toLocaleString()}x` : '—'}
                  </div>
                </div>

                <div className="bg-osu-surface/80 rounded-lg p-2.5 border border-white/8">
                  <div className="text-[10.5px] text-white/55 flex items-center gap-1">
                    <Layers className="w-3 h-3" /> {t.objects}
                  </div>
                  <div className="text-sm font-bold text-white mt-0.5 tabular-nums">
                    {totalObjects.toLocaleString()}
                  </div>
                </div>

                {/* Visual Object Composition Segmented Bar */}
                <div className="col-span-2 bg-osu-surface/80 rounded-lg p-2.5 border border-white/8 space-y-1.5">
                  <div className="flex items-center justify-between text-[10.5px] text-white/65 tabular-nums">
                    <span className="text-sky-300 font-semibold">● {activeDiff.countCircles}</span>
                    <span className="text-pink-300 font-semibold">▬ {activeDiff.countSliders}</span>
                    <span className="text-amber-300 font-semibold">◎ {activeDiff.countSpinners}</span>
                  </div>
                  <div className="h-1.5 rounded-full overflow-hidden flex bg-black/50">
                    <div className="bg-sky-400 h-full" style={{ width: `${circlePct}%` }} />
                    <div className="bg-pink-400 h-full" style={{ width: `${sliderPct}%` }} />
                    <div className="bg-amber-300 h-full" style={{ width: `${spinnerPct}%` }} />
                  </div>
                </div>

                {/* Pass Rate Visual Bar */}
                <div className="col-span-2 bg-osu-surface/80 rounded-lg p-2.5 border border-white/8 space-y-1.5">
                  <div className="flex items-center justify-between text-[10.5px] tabular-nums">
                    <span className="text-white/55 flex items-center gap-1">
                      <Clock className="w-3 h-3" /> {t.playPass}
                    </span>
                    <span className="font-bold text-white">
                      {activeDiff.playcount.toLocaleString()} / {activeDiff.passcount.toLocaleString()} ({passRate.toFixed(1)}%)
                    </span>
                  </div>
                  <div className="h-1.5 rounded-full overflow-hidden bg-black/50">
                    <div
                      className={`h-full rounded-full ${
                        passRate < 15 ? 'bg-rose-400' : passRate < 40 ? 'bg-amber-400' : 'bg-emerald-400'
                      }`}
                      style={{ width: `${Math.min(100, passRate)}%` }}
                    />
                  </div>
                </div>
              </div>
            </div>
          )}

          {/* Country Ranking Leaderboard for selected difficulty */}
          {activeDiff && (
            <CountryRankingPanel
              lang={lang}
              beatmapId={activeDiff.id}
              beatmapsetId={item.id}
              mode={
                activeDiff.modeInt === 1
                  ? 'taiko'
                  : activeDiff.modeInt === 2
                    ? 'fruits'
                    : activeDiff.modeInt === 3
                      ? 'mania'
                      : 'osu'
              }
              defaultCountryCode={defaultCountryCode}
              defaultClassicOnly={!isLazerEdition}
              username={username}
              compact
            />
          )}

          {/* Source & Clickable Tags */}
          {(item.source || tagsList.length > 0) && (
            <div className="space-y-2">
              {item.source && (
                <div className="text-xs text-white/70">
                  <span className="font-semibold text-white/50 mr-2">{t.source}:</span>
                  <span className="text-white">{item.source}</span>
                </div>
              )}

              {tagsList.length > 0 && (
                <div>
                  <span className="block text-[11px] font-semibold text-white/50 mb-1.5">{t.tags}</span>
                  <div className="flex flex-wrap gap-1.5">
                    {tagsList.map((tag, idx) => (
                      <button
                        key={`${tag}-${idx}`}
                        type="button"
                        onClick={() => {
                          onSearchTag(tag);
                          onClose();
                        }}
                        className="px-2 py-0.5 rounded-md text-[11px] bg-osu-bg/80 hover:bg-osu-accentDim text-white/75 hover:text-osu-accent border border-white/10 transition-colors"
                      >
                        #{tag}
                      </button>
                    ))}
                  </div>
                </div>
              )}
            </div>
          )}
        </div>
      </div>
    </div>
  );
};
