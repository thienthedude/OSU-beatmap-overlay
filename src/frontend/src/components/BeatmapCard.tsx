import React, { useMemo, useState } from 'react';
import {
  AlertCircle,
  Check,
  Clock,
  Download,
  Film,
  Heart,
  Loader2,
  Pause,
  Play,
  Sparkles,
  Timer,
  VideoOff,
} from 'lucide-react';
import type { BeatmapDifficulty, BeatmapsetItem, DownloadTaskItem } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { formatCompactNumber, formatLength, getStarColor, getStatusStyle } from '../utils/osuColors';
import { getBeatmapsetStarAndPp } from '../utils/ppEstimator';
import { ModeIcon } from './ModeIcon';

interface BeatmapCardProps {
  lang: LangCode;
  item: BeatmapsetItem;
  activeModeFilter: number | null;
  isOwned: boolean;
  defaultNoVideo: boolean;
  isPlayingPreview: boolean;
  previewProgress: number;
  downloadTask?: DownloadTaskItem;
  onTogglePreview: (item: BeatmapsetItem) => void;
  onInspect: (item: BeatmapsetItem) => void;
  onDownload: (item: BeatmapsetItem, noVideo: boolean) => void;
}

export const BeatmapCard: React.FC<BeatmapCardProps> = ({
  lang,
  item,
  activeModeFilter,
  isOwned,
  defaultNoVideo,
  isPlayingPreview,
  previewProgress,
  downloadTask,
  onTogglePreview,
  onInspect,
  onDownload,
}) => {
  const t = TRANSLATIONS[lang];
  const statusStyle = getStatusStyle(item.status);
  const coverUrl =
    item.covers?.card2x ||
    item.covers?.card ||
    item.covers?.cover ||
    `https://assets.ppy.sh/beatmaps/${item.id}/covers/card.jpg`;
  const [thumbSrc, setThumbSrc] = useState(
    item.covers?.list || item.covers?.card || `https://assets.ppy.sh/beatmaps/${item.id}/covers/list.jpg`
  );
  const [coverFailed, setCoverFailed] = useState(false);

  const isBusy =
    downloadTask &&
    (downloadTask.status === 'Queued' ||
      downloadTask.status === 'Downloading' ||
      downloadTask.status === 'Importing');
  const isWaitingGameplay = downloadTask?.status === 'WaitingForGameplayEnd';
  const isDone = downloadTask?.status === 'Completed';
  const isFailed = downloadTask?.status === 'Failed';

  const { minStars, maxStars, maxSsPp, maxLength } = useMemo(
    () => getBeatmapsetStarAndPp(item, activeModeFilter),
    [item, activeModeFilter]
  );

  // Group difficulties by mode (0,1,2,3) and sort ascending by star rating
  const { groupedDiffs, overflowCount } = useMemo(() => {
    const byMode = new Map<number, BeatmapDifficulty[]>();
    for (const d of item.beatmaps) {
      if (activeModeFilter !== null && d.modeInt !== activeModeFilter) continue;
      const list = byMode.get(d.modeInt) ?? [];
      list.push(d);
      byMode.set(d.modeInt, list);
    }
    if (byMode.size === 0) {
      for (const d of item.beatmaps) {
        const list = byMode.get(d.modeInt) ?? [];
        list.push(d);
        byMode.set(d.modeInt, list);
      }
    }

    const sortedModes = Array.from(byMode.keys()).sort((a, b) => a - b);
    const groups: { modeInt: number; diffs: BeatmapDifficulty[] }[] = [];
    let budget = 13;
    let totalCount = 0;

    for (const m of sortedModes) {
      const sorted = [...(byMode.get(m) ?? [])].sort((a, b) => a.difficultyRating - b.difficultyRating);
      totalCount += sorted.length;
      if (budget > 0) {
        const slice = sorted.slice(0, budget);
        groups.push({ modeInt: m, diffs: slice });
        budget -= slice.length;
      }
    }

    const shown = groups.reduce((acc, g) => acc + g.diffs.length, 0);
    return { groupedDiffs: groups, overflowCount: Math.max(0, totalCount - shown) };
  }, [item.beatmaps, activeModeFilter]);

  const maxStarColor = getStarColor(maxStars);
  const starRangeLabel =
    maxStars > 0
      ? Math.abs(maxStars - minStars) >= 0.05
        ? `★ ${minStars.toFixed(1)}–${maxStars.toFixed(1)}`
        : `★ ${maxStars.toFixed(2)}`
      : null;

  const showPpPill = maxSsPp > 0;
  const isLeaderboardStatus =
    item.status === 'ranked' || item.status === 'approved' || item.status === 'qualified';

  return (
    <article
      onClick={() => onInspect(item)}
      className={`group relative flex h-[120px] rounded-xl overflow-hidden bg-osu-card border transition-all duration-150 cursor-pointer ${
        isPlayingPreview
          ? 'border-osu-accent ring-1 ring-osu-accent/60 shadow-osu-glow'
          : isOwned
            ? 'border-osu-border/80 border-l-[3px] border-l-emerald-400 hover:border-osu-accent/80 hover:shadow-lg hover:shadow-black/45'
            : 'border-osu-border/75 hover:border-osu-accent/80 hover:shadow-lg hover:shadow-black/45'
      }`}
    >
      {/* Vibrant 2-Layer Right Cover Bleed */}
      {!coverFailed && (
        <img
          src={coverUrl}
          alt=""
          loading="lazy"
          onError={() => setCoverFailed(true)}
          className="absolute inset-y-0 right-0 w-[76%] h-full object-cover object-center opacity-45 group-hover:opacity-60 group-hover:scale-105 transition-all duration-300 pointer-events-none"
          style={{
            WebkitMaskImage: 'linear-gradient(95deg, transparent 4%, black 52%)',
            maskImage: 'linear-gradient(95deg, transparent 4%, black 52%)',
          }}
        />
      )}
      <div
        className="absolute inset-0 pointer-events-none"
        style={{
          background:
            'linear-gradient(100deg, hsl(var(--osu-hue) 17% 13% / 0.96) 0%, hsl(var(--osu-hue) 17% 14% / 0.88) 46%, hsl(var(--osu-hue) 19% 11% / 0.58) 100%)',
        }}
      />

      {/* Left Cover + Audio Preview Trigger + Owned Corner Badge */}
      <div
        onClick={(e) => {
          e.stopPropagation();
          onTogglePreview(item);
        }}
        className="relative z-10 w-[108px] shrink-0 h-full overflow-hidden bg-osu-bgDeep group/play"
      >
        <img
          src={thumbSrc}
          alt={item.title}
          loading="lazy"
          onError={() => {
            if (thumbSrc !== coverUrl) setThumbSrc(coverUrl);
          }}
          className="w-full h-full object-cover transition-transform duration-300 group-hover/play:scale-105"
        />

        {/* Owned corner badge on cover (keeps title row spacious!) */}
        {isOwned && (
          <span className="absolute top-1.5 left-1.5 z-20 inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded-md text-[9.5px] font-extrabold bg-emerald-400/95 text-slate-950 shadow-md">
            <Check className="w-2.5 h-2.5 stroke-[3.2]" />
            {t.ownedBadge}
          </span>
        )}

        {/* NSFW tag */}
        {item.nsfw && (
          <span className="absolute top-1.5 right-1.5 z-20 px-1 py-0.5 rounded text-[9px] font-black bg-rose-500/90 text-white">
            18+
          </span>
        )}

        {/* Discoverable Play micro-pill when idle; animated EQ + Pause when playing */}
        {isPlayingPreview ? (
          <div className="absolute inset-0 bg-black/50 flex flex-col items-center justify-center gap-1.5">
            <div className="w-9 h-9 rounded-full bg-osu-accent text-osu-bgDeep flex items-center justify-center shadow-lg">
              <Pause className="w-4 h-4 fill-current" />
            </div>
            <div className="flex items-end gap-[3px] h-3">
              <span className="w-[3px] h-full rounded-full bg-osu-accent eq-bar" style={{ animationDelay: '0ms' }} />
              <span className="w-[3px] h-full rounded-full bg-osu-accent eq-bar" style={{ animationDelay: '160ms' }} />
              <span className="w-[3px] h-full rounded-full bg-osu-accent eq-bar" style={{ animationDelay: '320ms' }} />
            </div>
          </div>
        ) : (
          <>
            <div className="absolute inset-0 bg-black/35 opacity-0 group-hover/play:opacity-100 transition-opacity flex items-center justify-center">
              <div className="w-9 h-9 rounded-full bg-black/75 border-2 border-white/90 flex items-center justify-center text-white shadow-lg group-hover/play:scale-110 transition-transform">
                <Play className="w-4 h-4 fill-current ml-0.5" />
              </div>
            </div>
            <div className="absolute bottom-1.5 right-1.5 w-6 h-6 rounded-full bg-black/70 border border-white/25 flex items-center justify-center text-white/90 group-hover/play:opacity-0 transition-opacity">
              <Play className="w-3 h-3 fill-current ml-0.5" />
            </div>
          </>
        )}
      </div>

      {/* Middle 3-Row Metadata Zone */}
      <div className="relative z-10 flex-1 min-w-0 px-3 py-2 flex flex-col justify-between">
        {/* Row 1: Title + Top-Right Star Rating & Total SS PP Pills */}
        <div className="flex items-start justify-between gap-2">
          <div className="min-w-0 flex-1">
            <h3 className="text-[14px] font-extrabold text-white truncate leading-tight group-hover:text-osu-accent transition-colors drop-shadow-sm">
              {item.title}
            </h3>
            <p className="text-xs text-white/85 truncate leading-tight mt-0.5">{item.artist}</p>
          </div>

          <div className="flex items-center gap-1 shrink-0 pt-0.5 tabular-nums">
            {starRangeLabel && (
              <span
                className={`px-1.5 py-0.5 rounded-md text-[10.5px] font-black leading-none shadow-sm ${
                  maxStarColor.isDarkStar ? 'border border-[#FFD966]/55' : 'border border-black/20'
                }`}
                style={{ backgroundColor: maxStarColor.bg, color: maxStarColor.text }}
              >
                {starRangeLabel}
              </span>
            )}
            {showPpPill && (
              <span
                title={
                  lang === 'vi'
                    ? `Ước tính PP tối đa (100% SS độ khó cao nhất${isLeaderboardStatus ? '' : ' — Unranked'})`
                    : `Estimated max SS PP (highest difficulty${isLeaderboardStatus ? '' : ' — Unranked'})`
                }
                className={`px-1.5 py-0.5 rounded-md text-[10.5px] font-extrabold leading-none border ${
                  isLeaderboardStatus
                    ? 'bg-amber-400/15 text-amber-200 border-amber-300/40'
                    : 'bg-white/10 text-white/75 border-white/15'
                }`}
              >
                ~{maxSsPp}pp
              </span>
            )}
          </div>
        </div>

        {/* Row 2: Mapper + BPM + Length + Status */}
        <div className="flex items-center justify-between gap-2 text-[11px] text-white/65">
          <div className="flex items-center gap-1.5 min-w-0 truncate">
            <span className="truncate">
              {t.mappedBy} <span className="text-white/90 font-semibold">{item.creator}</span>
            </span>
            {item.bpm > 0 && <span className="shrink-0 text-white/55 tabular-nums">· {Math.round(item.bpm)} BPM</span>}
            {maxLength > 0 && (
              <span className="shrink-0 inline-flex items-center gap-0.5 text-white/55 tabular-nums">
                · <Timer className="w-3 h-3" /> {formatLength(maxLength)}
              </span>
            )}
          </div>

          <span
            className={`shrink-0 px-1.5 py-0.5 rounded text-[9px] font-extrabold tracking-wider border ${statusStyle.className}`}
          >
            {statusStyle.label}
          </span>
        </div>

        {/* Row 3: Mode-Grouped Sorted Difficulty Spectrum + Engagement Counters */}
        <div className="flex items-center justify-between gap-2">
          <div className="flex items-center gap-2 min-w-0 overflow-hidden">
            {groupedDiffs.map((grp) => (
              <div key={grp.modeInt} className="flex items-center gap-1 shrink-0">
                <ModeIcon mode={grp.modeInt} className="w-3 h-3 text-white/70 shrink-0" />
                <div className="flex items-center gap-[3px]">
                  {grp.diffs.map((d) => {
                    const { bg, isDarkStar } = getStarColor(d.difficultyRating);
                    const estPp = d.estimatedSsPp ? ` · ~${Math.round(d.estimatedSsPp)}pp` : '';
                    return (
                      <span
                        key={d.id}
                        title={`${d.version} · ★ ${d.difficultyRating.toFixed(2)}${estPp} (AR ${d.ar} CS ${d.cs} OD ${d.od})`}
                        className={`w-[6.5px] h-[14px] rounded-full shrink-0 transition-transform hover:scale-y-125 ${
                          isDarkStar ? 'ring-1 ring-[#FFD966]/70' : 'border border-black/35'
                        }`}
                        style={{ backgroundColor: bg }}
                      />
                    );
                  })}
                </div>
              </div>
            ))}
            {overflowCount > 0 && (
              <span className="text-[10px] font-bold text-white/65 shrink-0">+{overflowCount}</span>
            )}
          </div>

          <div className="hidden sm:flex items-center gap-2 text-[10.5px] text-white/60 shrink-0 tabular-nums">
            {item.video && <Film className="w-3 h-3 text-white/55" />}
            {item.storyboard && <Sparkles className="w-3 h-3 text-white/55" />}
            {item.playCount > 0 && (
              <span className="inline-flex items-center gap-0.5">
                <Play className="w-2.5 h-2.5 fill-current opacity-65" />
                {formatCompactNumber(item.playCount)}
              </span>
            )}
            <span className="inline-flex items-center gap-0.5">
              <Heart className="w-3 h-3 text-pink-400/85" />
              {formatCompactNumber(item.favouriteCount)}
            </span>
          </div>
        </div>
      </div>

      {/* Right Quick-Download Rail with Liquid Progress Fill & Error Handling */}
      <div
        onClick={(e) => e.stopPropagation()}
        className="relative z-10 w-[54px] shrink-0 flex flex-col border-l border-white/10 bg-black/40 backdrop-blur-sm"
      >
        <button
          type="button"
          onClick={() => onDownload(item, item.video ? defaultNoVideo : false)}
          title={
            isWaitingGameplay
              ? t.waitingGameplay
              : isFailed
                ? downloadTask?.errorMessage || t.failed
                : item.video
                  ? defaultNoVideo
                    ? t.downloadNoVideo
                    : t.downloadWithVideo
                  : t.downloadNoVideo
          }
          className={`relative flex-1 flex flex-col items-center justify-center gap-0.5 overflow-hidden transition-all ${
            isWaitingGameplay
              ? 'bg-amber-500/20 text-amber-300'
              : isFailed
                ? 'bg-rose-500/20 text-rose-300 hover:bg-rose-500/35'
                : isDone
                  ? 'bg-emerald-500/20 text-emerald-300'
                  : isBusy
                    ? 'text-osu-accent'
                    : isOwned
                      ? 'text-white/60 hover:bg-osu-accent hover:text-osu-bgDeep'
                      : 'text-white/90 hover:bg-osu-accent hover:text-osu-bgDeep'
          }`}
        >
          {/* Bottom-up liquid progress fill during active download */}
          {isBusy && downloadTask && (
            <div
              className="absolute bottom-0 inset-x-0 bg-osu-accent/25 transition-all duration-150 pointer-events-none"
              style={{ height: `${Math.max(8, Math.min(100, downloadTask.progress))}%` }}
            />
          )}

          <div className="relative z-10 flex flex-col items-center gap-0.5">
            {isWaitingGameplay ? (
              <>
                <Clock className="w-4 h-4" />
                <span className="text-[8.5px] font-extrabold">WAIT</span>
              </>
            ) : isFailed ? (
              <>
                <AlertCircle className="w-4 h-4" />
                <span className="text-[8.5px] font-extrabold">RETRY</span>
              </>
            ) : isBusy ? (
              <>
                <Loader2 className="w-4 h-4 animate-spin" />
                <span className="text-[9px] font-extrabold tabular-nums">
                  {downloadTask?.status === 'Downloading' && downloadTask.progress > 0
                    ? `${Math.round(downloadTask.progress)}%`
                    : '...'}
                </span>
              </>
            ) : isDone ? (
              <>
                <Check className="w-4 h-4 stroke-[2.8]" />
                <span className="text-[8.5px] font-extrabold">OK</span>
              </>
            ) : (
              <>
                <Download className="w-4 h-4" />
                <span className="text-[8.5px] font-extrabold opacity-85">
                  {!item.video ? (isOwned ? 'RE-DL' : 'GET') : defaultNoVideo ? 'NO VID' : 'VIDEO'}
                </span>
              </>
            )}
          </div>
        </button>

        {item.video && !isBusy && (
          <button
            type="button"
            onClick={() => onDownload(item, !defaultNoVideo)}
            title={!defaultNoVideo ? t.downloadNoVideo : t.downloadWithVideo}
            className="h-[30px] border-t border-white/10 flex items-center justify-center text-white/60 hover:text-white hover:bg-white/10 transition-colors"
          >
            {defaultNoVideo ? <Film className="w-3.5 h-3.5" /> : <VideoOff className="w-3.5 h-3.5" />}
          </button>
        )}
      </div>

      {/* Full-card bottom live audio preview progress hairline */}
      {isPlayingPreview && (
        <div className="absolute bottom-0 inset-x-0 z-20 h-[2.5px] bg-black/50 pointer-events-none">
          <div
            className="h-full bg-gradient-to-r from-osu-accent to-osu-accentHover shadow-[0_0_8px_hsl(var(--osu-hue)_86%_65%)] transition-all duration-75"
            style={{ width: `${Math.round(previewProgress * 100)}%` }}
          />
        </div>
      )}
    </article>
  );
};
