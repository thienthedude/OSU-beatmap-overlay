import React, { useEffect, useMemo, useState } from 'react';
import {
  Check,
  CheckSquare,
  Coffee,
  Download,
  Flame,
  Loader2,
  Pause,
  Play,
  RefreshCw,
  Sparkles,
  Square,
  Zap,
} from 'lucide-react';
import type {
  BeatmapsetItem,
  DownloadTaskItem,
  RecommendationResult,
  RecommendedBeatmapItem,
} from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { getStarColor } from '../utils/osuColors';
import { ModeIcon } from './ModeIcon';

interface RecommenderViewProps {
  lang: LangCode;
  username: string;
  defaultMode: string;
  ownedIds: Set<number>;
  downloads: DownloadTaskItem[];
  defaultNoVideo: boolean;
  activePreviewSetId: number | null;
  isPlayingPreview: boolean;
  result: RecommendationResult | null;
  loading: boolean;
  preset: 'farm' | 'push' | 'warmup';
  mode: string;
  keyCountFilter: number | null;
  manualStars: number | null;
  onPresetChange: (preset: 'farm' | 'push' | 'warmup') => void;
  onModeChange: (mode: string) => void;
  onKeyCountChange: (keys: number | null) => void;
  onManualStarsChange: (stars: number | null) => void;
  onRefresh: () => void;
  onInspect: (item: BeatmapsetItem) => void;
  onDownloadOne: (item: BeatmapsetItem, noVideo: boolean) => void;
  onBatchDownload: (items: BeatmapsetItem[]) => void;
  onTogglePreview: (item: BeatmapsetItem) => void;
}

export const RecommenderView: React.FC<RecommenderViewProps> = ({
  lang,
  username,
  ownedIds,
  downloads,
  defaultNoVideo,
  activePreviewSetId,
  isPlayingPreview,
  result,
  loading,
  preset,
  mode,
  keyCountFilter,
  manualStars,
  onPresetChange,
  onModeChange,
  onKeyCountChange,
  onManualStarsChange,
  onRefresh,
  onInspect,
  onDownloadOne,
  onBatchDownload,
  onTogglePreview,
}) => {
  const t = TRANSLATIONS[lang];
  const [selectedIds, setSelectedIds] = useState<Set<number>>(() => new Set());

  const unownedItems = useMemo(() => {
    if (!result) return [];
    return result.items.filter((x) => !ownedIds.has(x.beatmapset.id));
  }, [result, ownedIds]);

  useEffect(() => {
    setSelectedIds(new Set());
  }, [result]);

  const activeDownloadMap = useMemo(() => {
    const m = new Map<number, DownloadTaskItem>();
    for (const d of downloads) {
      if (d.status !== 'Cancelled' && d.status !== 'Failed') {
        m.set(d.beatmapsetId, d);
      }
    }
    return m;
  }, [downloads]);

  const toggleSelect = (id: number) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const selectAll = () => {
    setSelectedIds(new Set(unownedItems.map((x) => x.beatmapset.id)));
  };

  const clearSelection = () => {
    setSelectedIds(new Set());
  };

  const handleDownloadSelected = () => {
    const targets = unownedItems
      .filter((x) => selectedIds.has(x.beatmapset.id))
      .map((x) => x.beatmapset);
    if (targets.length > 0) {
      onBatchDownload(targets);
      setSelectedIds(new Set());
    }
  };

  const handleDownloadTop5 = () => {
    const targets = unownedItems
      .filter((x) => !activeDownloadMap.has(x.beatmapset.id))
      .slice(0, 5)
      .map((x) => x.beatmapset);
    if (targets.length > 0) {
      onBatchDownload(targets);
    }
  };

  const presets: { id: 'farm' | 'push' | 'warmup'; label: string; icon: React.ReactNode; activeCls: string }[] = [
    {
      id: 'farm',
      label: t.recPresetFarm,
      icon: <Flame className="w-3.5 h-3.5" />,
      activeCls: 'bg-osu-accent text-osu-bgDeep shadow-osu-glow border-osu-accent',
    },
    {
      id: 'push',
      label: t.recPresetPush,
      icon: <Zap className="w-3.5 h-3.5" />,
      activeCls: 'bg-violet-500 text-white shadow-[0_0_16px_rgba(139,92,246,0.4)] border-violet-400',
    },
    {
      id: 'warmup',
      label: t.recPresetWarmup,
      icon: <Coffee className="w-3.5 h-3.5" />,
      activeCls: 'bg-emerald-400 text-osu-bgDeep shadow-[0_0_14px_rgba(52,211,153,0.35)] border-emerald-300',
    },
  ];

  const modes: { id: string; modeInt: number; label: string }[] = [
    { id: 'osu', modeInt: 0, label: 'osu!' },
    { id: 'taiko', modeInt: 1, label: 'taiko' },
    { id: 'fruits', modeInt: 2, label: 'catch' },
    { id: 'mania', modeInt: 3, label: 'mania' },
  ];

  const activeModeId = mode === 'auto' ? (result?.dna.mode || 'osu') : mode;
  const dna = result?.dna;

  return (
    <div className="space-y-4 pb-10">
      {/* Top Skill DNA & Control Banner */}
      <div className="rounded-2xl bg-osu-surface/85 border border-white/12 p-4 space-y-3.5 shadow-lg">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="space-y-0.5">
            <div className="flex items-center gap-2">
              <Sparkles className="w-4 h-4 text-osu-accent" />
              <h2 className="text-sm font-extrabold text-white">{t.recTitle}</h2>
              {(dna?.username || username) && (
                <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-osu-accentDim text-osu-accent border border-osu-accent/40">
                  {dna?.username || username}
                </span>
              )}
            </div>
            {dna && (
              <div className="flex flex-wrap items-center gap-2 text-[11px] text-white/70 pt-0.5">
                <span>
                  {t.recComfortLabel}: <strong className="text-white">★ {dna.comfortStars.toFixed(2)}</strong>
                </span>
                <span className="text-white/25">·</span>
                <span>
                  {t.recTargetStarLabel}:{' '}
                  <strong className="text-osu-accent">
                    ★ {dna.minTargetStars.toFixed(2)}–{dna.maxTargetStars.toFixed(2)}
                  </strong>
                </span>
                <span className="text-white/25">·</span>
                <span>
                  BPM: <strong className="text-white">{dna.minBpm}–{dna.maxBpm}</strong>
                </span>
                {dna.targetPp > 0 && (
                  <>
                    <span className="text-white/25">·</span>
                    <span>
                      {t.recTargetPpLabel}: <strong className="text-emerald-300">~{dna.targetPp}pp</strong>
                    </span>
                  </>
                )}
              </div>
            )}
          </div>

          <button
            type="button"
            onClick={onRefresh}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-osu-card hover:bg-osu-cardHover text-xs font-bold text-white border border-white/12 disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            <span>{t.recRefresh}</span>
          </button>
        </div>

        {/* Presets + Mode + Key Count + Manual Star Override */}
        <div className="flex flex-wrap items-center justify-between gap-2.5 pt-1 border-t border-white/8">
          <div className="flex flex-wrap items-center gap-1.5">
            {presets.map((p) => {
              const active = preset === p.id;
              return (
                <button
                  key={p.id}
                  type="button"
                  onClick={() => onPresetChange(p.id)}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-xs font-extrabold border transition-all ${
                    active
                      ? p.activeCls
                      : 'bg-osu-bg/70 text-white/70 border-white/10 hover:text-white hover:border-white/25'
                  }`}
                >
                  {p.icon}
                  <span>{p.label}</span>
                </button>
              );
            })}
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {/* Mode Switcher */}
            <div className="inline-flex items-center gap-0.5 bg-black/35 p-0.5 rounded-xl border border-white/10">
              {modes.map((m) => (
                <button
                  key={m.id}
                  type="button"
                  onClick={() => onModeChange(m.id)}
                  className={`inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-bold transition-all ${
                    activeModeId === m.id
                      ? 'bg-osu-accentDim text-osu-accent border border-osu-accent/45'
                      : 'text-white/60 hover:text-white border border-transparent'
                  }`}
                >
                  <ModeIcon mode={m.modeInt} className="w-3 h-3" />
                  <span>{m.label}</span>
                </button>
              ))}
            </div>

            {/* Mania Key Filter (All / 4K / 7K) */}
            {activeModeId === 'mania' && (
              <div className="inline-flex items-center gap-0.5 bg-black/35 p-0.5 rounded-xl border border-white/10">
                {[
                  { val: null, lbl: t.recKeyFilterAll },
                  { val: 4, lbl: '4K' },
                  { val: 7, lbl: '7K' },
                ].map((k) => (
                  <button
                    key={String(k.val)}
                    type="button"
                    onClick={() => onKeyCountChange(k.val)}
                    className={`px-2 py-1 rounded-lg text-[11px] font-extrabold transition-all ${
                      keyCountFilter === k.val
                        ? 'bg-sky-400/25 text-sky-200 border border-sky-400/50'
                        : 'text-white/60 hover:text-white border border-transparent'
                    }`}
                  >
                    {k.lbl}
                  </button>
                ))}
              </div>
            )}

            {/* Optional quick star override slider */}
            <label className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-xl bg-black/30 border border-white/10 text-[11px] text-white/70">
              <span>{t.recManualStarLabel}:</span>
              <select
                value={manualStars ?? ''}
                onChange={(e) => onManualStarsChange(e.target.value ? Number(e.target.value) : null)}
                className="bg-transparent text-white font-bold outline-none cursor-pointer"
              >
                <option value="" className="bg-[#1a131a]">
                  Auto
                </option>
                {[2.5, 3.5, 4.5, 5.0, 5.5, 6.0, 6.5, 7.0, 7.5, 8.0].map((v) => (
                  <option key={v} value={v} className="bg-[#1a131a]">
                    ★ {v.toFixed(1)}
                  </option>
                ))}
              </select>
            </label>
          </div>
        </div>

        {/* Batch Download Action Bar */}
        {unownedItems.length > 0 && (
          <div className="flex flex-wrap items-center justify-between gap-2 pt-2 border-t border-white/8 text-xs">
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={selectedIds.size === unownedItems.length ? clearSelection : selectAll}
                className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-white/5 hover:bg-white/10 text-white/80 font-semibold border border-white/10"
              >
                {selectedIds.size === unownedItems.length ? (
                  <>
                    <CheckSquare className="w-3.5 h-3.5 text-osu-accent" />
                    <span>{t.recClearSel}</span>
                  </>
                ) : (
                  <>
                    <Square className="w-3.5 h-3.5 text-white/50" />
                    <span>
                      {t.recSelectAll} ({unownedItems.length})
                    </span>
                  </>
                )}
              </button>
              {result?.mirrorUsed && (
                <span className="text-[11px] text-white/45">
                  {t.mirrorSource}: {result.mirrorUsed}
                </span>
              )}
            </div>

            <div className="flex items-center gap-2">
              {selectedIds.size > 0 ? (
                <button
                  type="button"
                  onClick={handleDownloadSelected}
                  className="inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-xl bg-osu-accent hover:brightness-110 text-osu-bgDeep font-extrabold shadow-osu-glow transition-all"
                >
                  <Download className="w-3.5 h-3.5" />
                  <span>
                    {t.recDownloadSelected} ({selectedIds.size})
                  </span>
                </button>
              ) : (
                <button
                  type="button"
                  onClick={handleDownloadTop5}
                  className="inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-xl bg-osu-accentDim hover:bg-osu-accent/30 text-osu-accent font-extrabold border border-osu-accent/50 transition-all"
                >
                  <Download className="w-3.5 h-3.5" />
                  <span>{t.recDownloadTop5}</span>
                </button>
              )}
            </div>
          </div>
        )}
      </div>

      {/* Loading / Empty / Cards Grid */}
      {loading && !result ? (
        <div className="flex flex-col items-center justify-center py-16 gap-3 text-white/60">
          <Loader2 className="w-7 h-7 text-osu-accent animate-spin" />
          <span className="text-xs font-semibold">{t.loadingMore}</span>
        </div>
      ) : unownedItems.length === 0 ? (
        <div className="rounded-2xl bg-osu-surface/65 border border-white/10 py-14 text-center space-y-2">
          <Sparkles className="w-7 h-7 text-white/30 mx-auto" />
          <div className="text-sm font-bold text-white/80">{t.recEmpty}</div>
          {result?.error && <div className="text-xs text-amber-300">{result.error}</div>}
        </div>
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-2.5">
          {unownedItems.map((rec: RecommendedBeatmapItem) => {
            const set = rec.beatmapset;
            const checked = selectedIds.has(set.id);
            const activeDl = activeDownloadMap.get(set.id);
            const isPreview = activePreviewSetId === set.id && isPlayingPreview;
            const starColor = getStarColor(rec.matchedStars);

            return (
              <div
                key={set.id}
                className={`group relative rounded-xl overflow-hidden border transition-all bg-osu-card/90 hover:bg-osu-cardHover/95 ${
                  checked ? 'border-osu-accent ring-1 ring-osu-accent/40' : 'border-white/10 hover:border-white/25'
                }`}
              >
                <div className="flex items-stretch min-h-[104px]">
                  {/* Cover + Select checkbox + Play preview */}
                  <div className="relative w-24 shrink-0 bg-osu-bgDeep overflow-hidden">
                    <img
                      src={set.covers.list || set.covers.card}
                      alt={set.title}
                      loading="lazy"
                      className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-300"
                    />
                    <div className="absolute inset-0 bg-gradient-to-r from-black/35 via-transparent to-black/55" />

                    <button
                      type="button"
                      onClick={(e) => {
                        e.stopPropagation();
                        toggleSelect(set.id);
                      }}
                      className={`absolute top-1.5 left-1.5 w-5 h-5 rounded-md flex items-center justify-center border transition-all ${
                        checked
                          ? 'bg-osu-accent border-osu-accent text-osu-bgDeep'
                          : 'bg-black/60 border-white/35 text-transparent hover:border-white'
                      }`}
                    >
                      <Check className="w-3.5 h-3.5 stroke-[3]" />
                    </button>

                    <button
                      type="button"
                      onClick={(e) => {
                        e.stopPropagation();
                        onTogglePreview(set);
                      }}
                      className="absolute inset-0 m-auto w-8 h-8 rounded-full bg-black/65 hover:bg-osu-accent text-white hover:text-osu-bgDeep flex items-center justify-center border border-white/25 opacity-0 group-hover:opacity-100 transition-all"
                    >
                      {isPreview ? <Pause className="w-3.5 h-3.5" /> : <Play className="w-3.5 h-3.5 ml-0.5" />}
                    </button>

                    <span className="absolute bottom-1.5 left-1.5 px-1.5 py-0.5 rounded bg-black/75 text-[10px] font-extrabold text-emerald-300 border border-emerald-400/35 tabular-nums">
                      {Math.round(rec.matchScore)}% match
                    </span>
                  </div>

                  {/* Details */}
                  <div
                    onClick={() => onInspect(set)}
                    className="flex-1 min-w-0 p-2.5 flex flex-col justify-between cursor-pointer"
                  >
                    <div>
                      <div className="flex items-start justify-between gap-2">
                        <div className="min-w-0">
                          <div className="text-[13px] font-extrabold text-white truncate group-hover:text-osu-accent transition-colors">
                            {set.title}
                          </div>
                          <div className="text-[11px] text-white/65 truncate">
                            {set.artist} · <span className="text-white/45">{t.mappedBy}</span> {set.creator}
                          </div>
                        </div>
                        <span
                          style={{
                            backgroundColor: starColor.bg,
                            color: starColor.text,
                          }}
                          className="shrink-0 px-1.5 py-0.5 rounded text-[10.5px] font-extrabold tabular-nums border border-white/20"
                        >
                          ★ {rec.matchedStars.toFixed(2)}
                        </span>
                      </div>

                      <div className="mt-1.5 inline-flex items-center gap-1.5 px-2 py-0.5 rounded-md bg-osu-accentDim/80 border border-osu-accent/35 text-[10.5px] font-bold text-osu-accent max-w-full truncate">
                        <span className="truncate">{rec.matchReason}</span>
                      </div>
                    </div>

                    <div className="flex items-center justify-between gap-2 mt-2">
                      <span className="text-[10.5px] text-white/50 truncate">[{rec.matchedDiffName}]</span>
                      <button
                        type="button"
                        disabled={Boolean(activeDl)}
                        onClick={(e) => {
                          e.stopPropagation();
                          onDownloadOne(set, defaultNoVideo);
                        }}
                        className={`shrink-0 inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-extrabold transition-all ${
                          activeDl
                            ? 'bg-emerald-500/20 text-emerald-300 border border-emerald-400/40'
                            : 'bg-osu-accent hover:brightness-110 text-osu-bgDeep'
                        }`}
                      >
                        {activeDl ? (
                          <>
                            <Loader2 className="w-3 h-3 animate-spin" />
                            <span>{Math.round(activeDl.progress * 100)}%</span>
                          </>
                        ) : (
                          <>
                            <Download className="w-3 h-3" />
                            <span>{defaultNoVideo ? 'NO VID' : 'DL'}</span>
                          </>
                        )}
                      </button>
                    </div>
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
};
