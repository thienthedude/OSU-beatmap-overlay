import React, { useId, useMemo, useState } from 'react';
import {
  AlertTriangle,
  Award,
  Check,
  Clock,
  Download,
  ExternalLink,
  HardDrive,
  Heart,
  History,
  LogOut,
  Pause,
  Play,
  RefreshCw,
  RotateCcw,
  Search,
  Skull,
  Sparkles,
  Target,
  TrendingUp,
  Trophy,
  User,
  UserCheck,
} from 'lucide-react';
import type {
  BeatmapsetItem,
  LocalRecentPlayItem,
  OsuScoreItem,
  ProfileBundle,
  SessionPlayItem,
  SessionRecordedPlay,
  SessionSummary,
} from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { formatCompactNumber, formatLength, getModStyle, getStarColor } from '../utils/osuColors';
import { hostBridge } from '../services/hostBridge';
import { ModeIcon } from './ModeIcon';

interface ProfileViewProps {
  lang: LangCode;
  bundle: ProfileBundle | null;
  sessionSummary: SessionSummary | null;
  loading: boolean;
  savedUsername: string;
  activeMode: string;
  activePreviewSetId: number | null;
  isPlayingPreview: boolean;
  ownedIds: Set<number>;
  defaultNoVideo: boolean;
  onLoadProfile: (username: string, mode?: string) => void;
  onSaveDefaultUsername: (username: string, mode: string) => void;
  onResetSession: () => void;
  onUpdateDailyGoal: (goal: number) => void;
  onTogglePreview: (item: BeatmapsetItem) => void;
  onInspectById: (beatmapsetId: number, beatmapId?: number) => void;
  onQuickDownload: (setId: number, title: string, artist: string, creator: string, coverUrl: string) => void;
  onSearchInBeatmaps: (queryText: string) => void;
}

function getGradeStyle(rank: string): { label: string; className: string } {
  switch (rank.toUpperCase()) {
    case 'XH':
    case 'SSH':
      return {
        label: 'SS',
        className:
          'bg-gradient-to-br from-slate-100/30 to-slate-400/20 text-slate-100 border-slate-200/70 shadow-[0_0_12px_rgba(226,232,240,0.22)]',
      };
    case 'X':
    case 'SS':
      return {
        label: 'SS',
        className:
          'bg-gradient-to-br from-amber-300/30 to-yellow-500/20 text-amber-200 border-amber-300/70 shadow-[0_0_12px_rgba(251,191,36,0.25)]',
      };
    case 'SH':
      return {
        label: 'S',
        className: 'bg-gradient-to-br from-sky-100/25 to-slate-300/15 text-sky-100 border-sky-200/60',
      };
    case 'S':
      return {
        label: 'S',
        className: 'bg-gradient-to-br from-amber-400/25 to-orange-500/20 text-amber-300 border-amber-400/55',
      };
    case 'A':
      return { label: 'A', className: 'bg-emerald-500/25 text-emerald-300 border-emerald-400/50' };
    case 'B':
      return { label: 'B', className: 'bg-sky-500/25 text-sky-300 border-sky-400/50' };
    case 'C':
      return { label: 'C', className: 'bg-purple-500/25 text-purple-300 border-purple-400/50' };
    case 'D':
      return { label: 'D', className: 'bg-red-500/25 text-red-300 border-red-400/50' };
    case 'Q':
      return { label: 'Q', className: 'bg-amber-500/20 text-amber-200 border-amber-400/55' };
    case 'R':
      return { label: 'R', className: 'bg-sky-500/20 text-sky-200 border-sky-400/55' };
    default:
      return { label: 'F', className: 'bg-rose-600/25 text-rose-300 border-rose-500/55' };
  }
}

function resolveSessionOutcome(p: SessionRecordedPlay): 'Pass' | 'Fail' | 'Quit' | 'Retry' {
  const raw = (p.outcome || '').toLowerCase();
  if (raw === 'pass') return 'Pass';
  if (raw === 'fail') return 'Fail';
  if (raw === 'quit') return 'Quit';
  if (raw === 'retry') return 'Retry';
  return p.passed ? 'Pass' : 'Quit';
}

function formatRelativeTime(iso: string, lang: LangCode): string {
  if (!iso) return '';
  const ts = Date.parse(iso);
  if (!Number.isFinite(ts)) return '';
  const diffSec = Math.max(0, Math.floor((Date.now() - ts) / 1000));
  if (diffSec < 60) return lang === 'vi' ? 'vừa xong' : 'just now';
  const min = Math.floor(diffSec / 60);
  if (min < 60) return lang === 'vi' ? `${min} phút trước` : `${min}m ago`;
  const hrs = Math.floor(min / 60);
  if (hrs < 24) return lang === 'vi' ? `${hrs} giờ trước` : `${hrs}h ago`;
  const days = Math.floor(hrs / 24);
  if (days < 30) return lang === 'vi' ? `${days} ngày trước` : `${days}d ago`;
  const months = Math.floor(days / 30);
  return lang === 'vi' ? `${months} tháng trước` : `${months}mo ago`;
}

function formatPlayTime(totalSeconds: number): string {
  const hours = Math.floor(totalSeconds / 3600);
  const mins = Math.floor((totalSeconds % 3600) / 60);
  return `${hours.toLocaleString()}h ${mins}m`;
}

function makePreviewItem(
  setId: number,
  title: string,
  artist: string,
  creator: string,
  coverUrl: string,
  previewUrl: string
): BeatmapsetItem {
  return {
    id: setId,
    title,
    titleUnicode: title,
    artist,
    artistUnicode: artist,
    creator,
    source: '',
    tags: '',
    status: 'ranked',
    ranked: 1,
    bpm: 0,
    favouriteCount: 0,
    playCount: 0,
    nsfw: false,
    video: false,
    storyboard: false,
    previewUrl: previewUrl || `https://b.ppy.sh/preview/${setId}.mp3`,
    genreId: 0,
    languageId: 0,
    covers: {
      cover: coverUrl,
      cover2x: coverUrl,
      card: coverUrl,
      card2x: coverUrl,
      list: coverUrl,
      slimcover: coverUrl,
    },
    beatmaps: [],
    owned: false,
    sourceMirror: 'profile',
  };
}

const InteractiveRankChart: React.FC<{ data: number[]; lang: LangCode }> = ({ data, lang }) => {
  const gradId = useId();
  const [hoverIdx, setHoverIdx] = useState<number | null>(null);
  const valid = useMemo(() => data.filter((n) => n > 0), [data]);
  if (valid.length < 2) return null;

  const minRank = Math.min(...valid);
  const maxRank = Math.max(...valid);
  const isFlat = minRank === maxRank;
  const span = Math.max(1, maxRank - minRank);
  const w = 360;
  const h = 70;
  const padY = 8;

  const coords = valid.map((val, idx) => {
    const x = (idx / (valid.length - 1)) * w;
    const y = isFlat ? h / 2 : padY + ((val - minRank) / span) * (h - padY * 2);
    return { x, y, val };
  });

  const polylinePts = coords.map((c) => `${c.x.toFixed(1)},${c.y.toFixed(1)}`).join(' ');
  const areaPts = `0,${h} ${polylinePts} ${w},${h}`;

  const startRank = valid[0];
  const endRank = valid[valid.length - 1];
  const netDelta = startRank - endRank; // positive = climbed ranks (improved!)
  const activePt = hoverIdx !== null ? coords[hoverIdx] : null;
  const daysAgo = hoverIdx !== null ? valid.length - 1 - hoverIdx : 0;

  const handlePointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / Math.max(1, rect.width)));
    const idx = Math.round(ratio * (valid.length - 1));
    setHoverIdx(idx);
  };

  return (
    <div className="w-full space-y-1">
      <div className="flex items-center justify-between text-[10.5px]">
        <span className="font-semibold text-white/55">
          {lang === 'vi' ? 'Biểu đồ Rank (90 ngày)' : 'Rank History (90 days)'}
        </span>
        <span
          className={`px-1.5 py-0.5 rounded font-bold tabular-nums text-[10px] ${
            netDelta > 0
              ? 'bg-emerald-500/15 text-emerald-300'
              : netDelta < 0
                ? 'bg-rose-500/15 text-rose-300'
                : 'bg-white/10 text-white/60'
          }`}
        >
          {netDelta > 0 ? `+${netDelta.toLocaleString()}` : netDelta.toLocaleString()}
        </span>
      </div>

      <div
        onPointerMove={handlePointerMove}
        onPointerLeave={() => setHoverIdx(null)}
        className="relative w-full h-[70px] cursor-crosshair select-none"
      >
        <svg viewBox={`0 0 ${w} ${h}`} preserveAspectRatio="none" className="w-full h-full overflow-visible">
          <defs>
            <linearGradient id={gradId} x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="hsl(var(--osu-hue), 88%, 65%)" stopOpacity="0.38" />
              <stop offset="100%" stopColor="hsl(var(--osu-hue), 88%, 65%)" stopOpacity="0.0" />
            </linearGradient>
          </defs>
          {/* Peak rank dashed reference line */}
          {!isFlat && (
            <line
              x1="0"
              y1={padY}
              x2={w}
              y2={padY}
              stroke="rgba(255,217,102,0.28)"
              strokeWidth="1"
              strokeDasharray="4 4"
              vectorEffect="non-scaling-stroke"
            />
          )}
          <polygon points={areaPts} fill={`url(#${gradId})`} />
          <polyline
            fill="none"
            stroke="hsl(var(--osu-hue), 92%, 68%)"
            strokeWidth="2.2"
            strokeLinecap="round"
            strokeLinejoin="round"
            vectorEffect="non-scaling-stroke"
            points={polylinePts}
          />
        </svg>

        {/* Interactive crosshair + glowing dot + glass tooltip */}
        {activePt && hoverIdx !== null && (
          <>
            <div
              className="absolute top-0 bottom-0 w-px bg-white/30 pointer-events-none"
              style={{ left: `${(hoverIdx / (valid.length - 1)) * 100}%` }}
            />
            <div
              className="absolute w-2.5 h-2.5 -ml-[5px] -mt-[5px] rounded-full bg-white border-2 border-osu-accent shadow-osu-glow pointer-events-none"
              style={{
                left: `${(hoverIdx / (valid.length - 1)) * 100}%`,
                top: `${(activePt.y / h) * 100}%`,
              }}
            />
            <div
              className="absolute -top-7 px-2 py-0.5 rounded-md bg-osu-bgDeep/95 backdrop-blur-md border border-white/15 text-[10px] font-bold text-white shadow-lg whitespace-nowrap pointer-events-none tabular-nums"
              style={{
                left: `${Math.min(82, Math.max(18, (hoverIdx / (valid.length - 1)) * 100))}%`,
                transform: 'translateX(-50%)',
              }}
            >
              <span className="text-white/55 mr-1.5">
                {daysAgo === 0 ? (lang === 'vi' ? 'Hôm nay' : 'Today') : `-${daysAgo}d`}
              </span>
              <span className="text-osu-accent">#{activePt.val.toLocaleString()}</span>
            </div>
          </>
        )}
      </div>

      <div className="flex items-center justify-between text-[10px] text-white/45 tabular-nums">
        <span>90d: #{startRank.toLocaleString()}</span>
        <span className="text-amber-300/85">Best: #{minRank.toLocaleString()}</span>
        <span className="text-white/80 font-semibold">Now: #{endRank.toLocaleString()}</span>
      </div>
    </div>
  );
};

export const ProfileView: React.FC<ProfileViewProps> = ({
  lang,
  bundle,
  sessionSummary,
  loading,
  savedUsername,
  activeMode,
  activePreviewSetId,
  isPlayingPreview,
  ownedIds,
  defaultNoVideo,
  onLoadProfile,
  onSaveDefaultUsername,
  onResetSession,
  onUpdateDailyGoal,
  onTogglePreview,
  onInspectById,
  onQuickDownload,
  onSearchInBeatmaps,
}) => {
  const t = TRANSLATIONS[lang];
  const [goalDraft, setGoalDraft] = useState<string>('');
  const [editingGoal, setEditingGoal] = useState(false);
  const [usernameInput, setUsernameInput] = useState(
    savedUsername || bundle?.profile?.username || bundle?.detectedUsername || ''
  );
  const [subTab, setSubTab] = useState<'recent' | 'best' | 'local'>('recent');
  const [includeFails, setIncludeFails] = useState(true);
  const [sessionOutcomeFilter, setSessionOutcomeFilter] = useState<'all' | 'Pass' | 'Fail' | 'Quit' | 'Retry'>('all');

  React.useEffect(() => {
    if (!usernameInput) {
      const candidate = savedUsername || bundle?.profile?.username || bundle?.detectedUsername || '';
      if (candidate) setUsernameInput(candidate);
    }
  }, [savedUsername, bundle?.profile?.username, bundle?.detectedUsername]);

  const profile = bundle?.profile ?? null;
  const effectiveMode = activeMode || profile?.mode || 'osu';

  const modes: { id: string; modeInt: number; label: string }[] = [
    { id: 'osu', modeInt: 0, label: 'osu!' },
    { id: 'taiko', modeInt: 1, label: 'taiko' },
    { id: 'fruits', modeInt: 2, label: 'catch' },
    { id: 'mania', modeInt: 3, label: 'mania' },
  ];

  const visibleRecent = useMemo(() => {
    const list = bundle?.recentScores ?? [];
    return includeFails ? list : list.filter((s) => s.passed && s.rank !== 'F');
  }, [bundle?.recentScores, includeFails]);

  const bestScores = bundle?.bestScores ?? [];
  const localScores = bundle?.localRecentPlays ?? [];
  const sessionPlays = bundle?.sessionPlays ?? [];

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = usernameInput.trim();
    if (trimmed) onLoadProfile(trimmed, effectiveMode);
  };

  const renderOnlineScoreRow = (sc: OsuScoreItem, rankIndex?: number) => {
    const grade = getGradeStyle(sc.rank);
    const starColor = getStarColor(sc.difficultyRating);
    const owned = sc.owned || (sc.beatmapsetId > 0 && ownedIds.has(sc.beatmapsetId));
    const playingThis = sc.beatmapsetId > 0 && activePreviewSetId === sc.beatmapsetId && isPlayingPreview;

    const weightFactor = rankIndex !== undefined ? Math.pow(0.95, rankIndex) : null;
    const weightedPp = weightFactor !== null && sc.pp != null ? Math.round(sc.pp * weightFactor) : null;

    const podiumCls =
      rankIndex === 0
        ? 'text-amber-300 bg-amber-400/15 border-amber-300/40'
        : rankIndex === 1
          ? 'text-slate-200 bg-slate-300/15 border-slate-300/40'
          : rankIndex === 2
            ? 'text-orange-300 bg-orange-400/15 border-orange-300/40'
            : 'text-white/45 bg-white/5 border-white/10';

    return (
      <div
        key={`${sc.id}-${sc.beatmapId}-${sc.endedAt}`}
        className="group relative overflow-hidden flex items-center gap-3 rounded-xl bg-osu-card/90 hover:bg-osu-cardHover border border-osu-border/70 hover:border-osu-accent/65 p-2.5 transition-all"
      >
        {/* Subtle right-bleed beatmap cover backdrop */}
        {sc.coverUrl && (
          <img
            src={sc.coverUrl}
            alt=""
            loading="lazy"
            className="absolute inset-y-0 right-0 w-1/2 h-full object-cover opacity-15 group-hover:opacity-25 pointer-events-none transition-opacity"
            style={{
              WebkitMaskImage: 'linear-gradient(90deg, transparent 0%, black 75%)',
              maskImage: 'linear-gradient(90deg, transparent 0%, black 75%)',
            }}
          />
        )}

        {rankIndex !== undefined && (
          <div
            className={`relative z-10 w-7 h-7 rounded-lg border flex items-center justify-center text-[11px] font-black shrink-0 tabular-nums ${podiumCls}`}
          >
            #{rankIndex + 1}
          </div>
        )}

        {/* Cover + Preview */}
        <button
          type="button"
          onClick={() => {
            if (sc.beatmapsetId > 0) {
              onTogglePreview(
                makePreviewItem(sc.beatmapsetId, sc.title, sc.artist, sc.creator, sc.coverUrl, sc.previewUrl)
              );
            }
          }}
          className="relative z-10 w-16 h-12 rounded-lg overflow-hidden bg-black/50 shrink-0 group/play"
        >
          {sc.coverUrl && <img src={sc.coverUrl} alt="" loading="lazy" className="w-full h-full object-cover" />}
          <div
            className={`absolute inset-0 flex items-center justify-center bg-black/45 transition-opacity ${
              playingThis ? 'opacity-100' : 'opacity-0 group-hover/play:opacity-100'
            }`}
          >
            {playingThis ? (
              <Pause className="w-4 h-4 fill-white text-white" />
            ) : (
              <Play className="w-4 h-4 fill-white text-white ml-0.5" />
            )}
          </div>
        </button>

        {/* Grade Pill */}
        <div
          className={`relative z-10 w-10 h-10 rounded-lg border flex items-center justify-center font-black text-base shrink-0 ${grade.className}`}
        >
          {grade.label}
        </div>

        {/* Map & Score Meta */}
        <div className="relative z-10 flex-1 min-w-0">
          <div className="flex items-center gap-1.5 min-w-0">
            <button
              type="button"
              onClick={() => sc.beatmapsetId > 0 && onInspectById(sc.beatmapsetId, sc.beatmapId)}
              className="text-xs font-extrabold text-white hover:text-osu-accent truncate text-left transition-colors"
            >
              {sc.title}
            </button>
            <span className="text-[11px] text-white/55 truncate hidden sm:inline">by {sc.artist}</span>
            {sc.perfect && (
              <span className="shrink-0 px-1.5 py-0.5 rounded text-[9px] font-black bg-amber-400/20 text-amber-200 border border-amber-300/50">
                FC
              </span>
            )}
            {(!sc.passed || sc.rank.toUpperCase() === 'F') && (
              <span
                title={
                  lang === 'vi'
                    ? 'osu.ppy.sh gộp cả Fail và Quit thành F (xem phân tách chính xác Fail vs Quit ở mục Phiên chơi hôm nay phía trên)'
                    : 'osu.ppy.sh marks both fails and quits as F (see exact Fail vs Quit in Today\'s Session above)'
                }
                className="shrink-0 px-1.5 py-0.5 rounded text-[9px] font-extrabold bg-rose-500/20 text-rose-300 border border-rose-400/45"
              >
                FAIL / QUIT
              </span>
            )}
            {owned && (
              <span className="shrink-0 inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded text-[9.5px] font-bold bg-emerald-500/20 text-emerald-300 border border-emerald-400/40">
                <Check className="w-2.5 h-2.5 stroke-[3]" />
                {t.ownedBadge}
              </span>
            )}
          </div>

          <div className="flex flex-wrap items-center gap-1.5 mt-1 text-[11px] text-white/70">
            <ModeIcon mode={sc.modeInt} className="w-3 h-3 text-white/60" />
            {sc.difficultyRating > 0 && (
              <span
                className={`px-1.5 py-0.5 rounded text-[10px] font-black leading-none tabular-nums ${
                  starColor.isDarkStar ? 'border border-[#FFD966]/50' : ''
                }`}
                style={{ backgroundColor: starColor.bg, color: starColor.text }}
              >
                ★ {sc.difficultyRating.toFixed(2)}
              </span>
            )}
            <span className="truncate max-w-[185px] font-semibold text-white/85">[{sc.version}]</span>

            {sc.mods.length > 0 && (
              <div className="flex items-center gap-1">
                {sc.mods.map((mod) => (
                  <span
                    key={mod}
                    className={`px-1.5 py-0.5 rounded text-[9.5px] font-extrabold leading-none border ${getModStyle(mod)}`}
                  >
                    {mod}
                  </span>
                ))}
              </div>
            )}

            <span className="text-white/35">·</span>
            <span className="text-white/55">{formatRelativeTime(sc.endedAt, lang)}</span>
          </div>

          <div className="flex flex-wrap items-center gap-2 mt-1 text-[10.5px] tabular-nums">
            <span className="text-white/65 font-semibold">{sc.maxCombo.toLocaleString()}x</span>
            {sc.modeInt === 3 ? (
              <span className="inline-flex items-center gap-1.5 text-white/60">
                <span className="text-cyan-300">MAX {sc.countGeki}</span>
                <span className="text-amber-300">300 {sc.count300}</span>
                <span className="text-sky-300">200 {sc.countKatu}</span>
                <span className="text-emerald-300">100 {sc.count100}</span>
                <span className="text-zinc-400">50 {sc.count50}</span>
                <span className={sc.countMiss > 0 ? 'text-rose-300 font-bold' : 'text-white/40'}>✗ {sc.countMiss}</span>
              </span>
            ) : (
              <span className="inline-flex items-center gap-1.5 text-white/60">
                <span className="text-sky-300">{sc.count300}</span>/
                <span className="text-emerald-300">{sc.count100}</span>/
                <span className="text-amber-300">{sc.count50}</span>/
                <span className={sc.countMiss > 0 ? 'text-rose-300 font-bold' : 'text-white/40'}>{sc.countMiss}✗</span>
              </span>
            )}
            {sc.totalLength > 0 && <span className="text-white/45">{formatLength(sc.totalLength)}</span>}
          </div>
        </div>

        {/* Accuracy & PP (+ Weighted PP on Best Plays) */}
        <div className="relative z-10 text-right shrink-0 min-w-[84px] tabular-nums">
          <div className="text-sm font-black text-osu-accent leading-tight">
            {sc.pp != null ? `${Math.round(sc.pp)}pp` : '—'}
          </div>
          {weightedPp !== null && weightFactor !== null && (
            <div className="text-[10px] text-white/50">
              {weightedPp}pp ({Math.round(weightFactor * 100)}%)
            </div>
          )}
          <div className="text-xs font-bold text-white/90">{sc.accuracy.toFixed(2)}%</div>
          <div className="text-[10px] text-white/45">{formatCompactNumber(sc.score)}</div>
        </div>

        {/* Quick Actions */}
        <div className="relative z-10 flex items-center gap-1 shrink-0">
          {sc.beatmapsetId > 0 && (
            <>
              <button
                type="button"
                onClick={() => onInspectById(sc.beatmapsetId, sc.beatmapId)}
                title={t.profileInspect}
                className="px-2 py-1.5 rounded-lg text-[11px] font-semibold bg-black/45 hover:bg-osu-accentDim text-white/85 hover:text-osu-accent border border-white/10 transition-colors"
              >
                {t.profileInspect}
              </button>
              <button
                type="button"
                onClick={() => onQuickDownload(sc.beatmapsetId, sc.title, sc.artist, sc.creator, sc.coverUrl)}
                title={defaultNoVideo ? t.downloadNoVideo : t.downloadWithVideo}
                className={`p-1.5 rounded-lg border transition-colors ${
                  owned
                    ? 'bg-emerald-500/15 text-emerald-300 border-emerald-400/35 hover:bg-osu-accent hover:text-osu-bgDeep'
                    : 'bg-black/45 hover:bg-osu-accent text-white/85 hover:text-osu-bgDeep border-white/10'
                }`}
              >
                {owned ? <Check className="w-3.5 h-3.5" /> : <Download className="w-3.5 h-3.5" />}
              </button>
            </>
          )}
        </div>
      </div>
    );
  };

  const renderLocalScoreRow = (sc: LocalRecentPlayItem, idx: number) => {
    const grade = getGradeStyle(sc.rank);
    const starColor = getStarColor(sc.difficultyRating);
    const playingThis = sc.beatmapsetId > 0 && activePreviewSetId === sc.beatmapsetId && isPlayingPreview;

    return (
      <div
        key={`${sc.beatmapMd5}-${sc.playedAt}-${idx}`}
        className="flex items-center gap-3 rounded-xl bg-osu-card/85 hover:bg-osu-cardHover border border-osu-border/65 p-2.5 transition-all"
      >
        <button
          type="button"
          onClick={() => {
            if (sc.beatmapsetId > 0) {
              onTogglePreview(
                makePreviewItem(sc.beatmapsetId, sc.title, sc.artist, sc.creator, sc.coverUrl, sc.previewUrl)
              );
            }
          }}
          className="relative w-14 h-11 rounded-lg overflow-hidden bg-black/50 shrink-0 group/play"
        >
          {sc.coverUrl ? (
            <img src={sc.coverUrl} alt="" loading="lazy" className="w-full h-full object-cover" />
          ) : (
            <div className="w-full h-full flex items-center justify-center text-white/30">
              <HardDrive className="w-4 h-4" />
            </div>
          )}
          {sc.beatmapsetId > 0 && (
            <div
              className={`absolute inset-0 flex items-center justify-center bg-black/45 transition-opacity ${
                playingThis ? 'opacity-100' : 'opacity-0 group-hover/play:opacity-100'
              }`}
            >
              {playingThis ? (
                <Pause className="w-3.5 h-3.5 fill-white text-white" />
              ) : (
                <Play className="w-3.5 h-3.5 fill-white text-white ml-0.5" />
              )}
            </div>
          )}
        </button>

        <div className={`w-9 h-9 rounded-lg border flex items-center justify-center font-black text-sm shrink-0 ${grade.className}`}>
          {grade.label}
        </div>

        <div className="flex-1 min-w-0">
          <div className="flex items-center gap-1.5">
            <span className="text-xs font-bold text-white truncate">{sc.title}</span>
            {sc.artist && <span className="text-[11px] text-white/55 truncate hidden sm:inline">by {sc.artist}</span>}
            {sc.perfect && (
              <span className="shrink-0 px-1 py-0.5 rounded text-[9px] font-black bg-amber-400/20 text-amber-200 border border-amber-300/45">
                FC
              </span>
            )}
          </div>
          <div className="flex flex-wrap items-center gap-1.5 mt-0.5 text-[11px] text-white/70">
            <ModeIcon mode={sc.modeInt} className="w-3 h-3 text-white/60" />
            {sc.difficultyRating > 0 && (
              <span
                className={`px-1.5 py-0.5 rounded text-[10px] font-black leading-none tabular-nums ${
                  starColor.isDarkStar ? 'border border-[#FFD966]/50' : ''
                }`}
                style={{ backgroundColor: starColor.bg, color: starColor.text }}
              >
                ★ {sc.difficultyRating.toFixed(2)}
              </span>
            )}
            {sc.version && <span className="truncate max-w-[175px] text-white/85 font-medium">[{sc.version}]</span>}
            {sc.mods.map((m) => (
              <span key={m} className={`px-1.5 py-0.5 rounded text-[9.5px] font-bold leading-none border ${getModStyle(m)}`}>
                {m}
              </span>
            ))}
            <span className="text-white/35">·</span>
            <span className="text-white/50">{formatRelativeTime(sc.playedAt, lang)}</span>
          </div>
          <div className="mt-0.5 text-[10px] text-white/55 tabular-nums flex items-center gap-1.5">
            {sc.modeInt === 3 ? (
              <>
                <span className="text-cyan-300">MAX {sc.countGeki}</span>
                <span className="text-amber-300">300 {sc.count300}</span>
                <span className="text-sky-300">200 {sc.countKatu}</span>
                <span className="text-emerald-300">100 {sc.count100}</span>
                <span className={sc.countMiss > 0 ? 'text-rose-300 font-bold' : ''}>✗ {sc.countMiss}</span>
              </>
            ) : (
              <>
                <span className="text-sky-300">{sc.count300}</span>/
                <span className="text-emerald-300">{sc.count100}</span>/
                <span className="text-amber-300">{sc.count50}</span>/
                <span className={sc.countMiss > 0 ? 'text-rose-300 font-bold' : ''}>{sc.countMiss}✗</span>
              </>
            )}
          </div>
        </div>

        <div className="text-right shrink-0 tabular-nums">
          <div className="text-xs font-bold text-white">{sc.accuracy.toFixed(2)}%</div>
          <div className="text-[10.5px] text-white/55">
            {sc.maxCombo.toLocaleString()}x · {formatCompactNumber(sc.score)}
          </div>
        </div>

        <div className="flex items-center gap-1 shrink-0">
          {sc.beatmapsetId > 0 ? (
            <button
              type="button"
              onClick={() => onInspectById(sc.beatmapsetId, sc.beatmapId)}
              className="px-2 py-1.5 rounded-lg text-[11px] font-semibold bg-black/45 hover:bg-osu-accentDim text-white/85 hover:text-osu-accent border border-white/10"
            >
              {t.profileInspect}
            </button>
          ) : (
            <button
              type="button"
              onClick={() => onSearchInBeatmaps(`${sc.artist} ${sc.title}`.trim())}
              className="px-2 py-1.5 rounded-lg text-[11px] font-semibold bg-black/45 hover:bg-osu-accentDim text-white/85 hover:text-osu-accent border border-white/10"
            >
              {t.profileSearchBeatmap}
            </button>
          )}
        </div>
      </div>
    );
  };

  const renderSessionRow = (sp: SessionPlayItem, idx: number) => (
    <div
      key={`${sp.rawTitle}-${sp.startedAt}-${idx}`}
      className="flex items-center justify-between gap-3 rounded-xl bg-osu-bg/75 border border-white/10 px-3 py-2"
    >
      <div className="min-w-0">
        <div className="text-xs font-bold text-white truncate">
          {sp.title || sp.rawTitle}
          {sp.version && <span className="ml-1.5 text-osu-accent font-semibold">[{sp.version}]</span>}
        </div>
        <div className="text-[11px] text-white/55 flex items-center gap-2 mt-0.5 tabular-nums">
          {sp.artist && <span className="truncate">{sp.artist}</span>}
          <span>· {formatRelativeTime(sp.startedAt, lang)}</span>
          {sp.durationSeconds > 0 && <span>· {formatLength(sp.durationSeconds)}</span>}
        </div>
      </div>
      <button
        type="button"
        onClick={() => onSearchInBeatmaps(`${sp.artist} ${sp.title}`.trim() || sp.rawTitle)}
        className="shrink-0 flex items-center gap-1 px-2.5 py-1.5 rounded-lg text-[11px] font-semibold bg-osu-card hover:bg-osu-accent hover:text-osu-bgDeep border border-white/10 transition-colors"
      >
        <Search className="w-3 h-3" />
        <span>{t.profileSearchBeatmap}</span>
      </button>
    </div>
  );

  const isSavedDefault =
    profile && savedUsername && savedUsername.toLowerCase() === profile.username.toLowerCase();

  return (
    <div className="flex-1 flex flex-col overflow-hidden">
      {/* Top Profile Controls Bar */}
      <section className="shrink-0 bg-osu-panel/85 backdrop-blur-md border-b border-white/8 px-4 py-2 flex flex-wrap items-center justify-between gap-2.5">
        <form onSubmit={handleSubmit} className="flex items-center gap-2 flex-1 max-w-md">
          <div className="relative flex-1">
            <User className="w-3.5 h-3.5 text-white/50 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={usernameInput}
              onChange={(e) => setUsernameInput(e.target.value)}
              placeholder={t.profileUsernamePlaceholder}
              className="w-full h-8 bg-black/35 text-xs text-white placeholder-white/40 pl-8 pr-3 rounded-lg border border-white/12 focus:border-osu-accent outline-none select-text"
            />
          </div>
          <button
            type="submit"
            disabled={loading || !usernameInput.trim()}
            className="h-8 px-3 rounded-lg text-xs font-extrabold bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep disabled:opacity-50 transition-colors shrink-0"
          >
            {t.profileLoadBtn}
          </button>
        </form>

        <div className="flex flex-wrap items-center gap-2">
          <div className="flex items-center gap-0.5 bg-black/35 p-0.5 rounded-xl border border-white/10">
            {modes.map((m) => {
              const active = effectiveMode === m.id;
              return (
                <button
                  key={m.id}
                  type="button"
                  onClick={() => onLoadProfile(usernameInput.trim() || profile?.username || '', m.id)}
                  className={`flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-xs font-bold transition-all ${
                    active ? 'bg-osu-accent text-osu-bgDeep' : 'text-white/65 hover:text-white hover:bg-white/5'
                  }`}
                >
                  <ModeIcon mode={m.modeInt} className="w-3.5 h-3.5" />
                  <span>{m.label}</span>
                </button>
              );
            })}
          </div>

          <button
            type="button"
            disabled={loading}
            onClick={() => onLoadProfile(usernameInput.trim() || profile?.username || '', effectiveMode)}
            title={t.profileRefresh}
            className="h-8 w-8 flex items-center justify-center rounded-lg bg-black/35 hover:bg-osu-cardHover text-white/80 border border-white/10 transition-colors"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </section>

      {/* Scrollable Profile & Played Maps Body */}
      <main className="flex-1 overflow-y-auto px-4 py-4 space-y-4" style={{ scrollbarGutter: 'stable' }}>
        {/* Today's Session Grind Dashboard */}
        {sessionSummary && (
          <section className="rounded-2xl bg-osu-surface/85 border border-white/12 p-4 space-y-3 shadow-lg">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <TrendingUp className="w-4 h-4 text-osu-accent" />
                <h3 className="text-xs font-extrabold text-white tracking-wide uppercase">
                  {t.sessionTitle}
                </h3>
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-white/8 text-white/60">
                  {sessionSummary.dateKey}
                </span>
              </div>
              <div className="flex items-center gap-2">
                {editingGoal ? (
                  <form
                    onSubmit={(e) => {
                      e.preventDefault();
                      const val = Number(goalDraft);
                      if (Number.isFinite(val) && val >= 0) onUpdateDailyGoal(val);
                      setEditingGoal(false);
                    }}
                    className="inline-flex items-center gap-1 bg-black/40 border border-osu-accent/50 rounded-lg px-2 py-0.5 text-[11px]"
                  >
                    <Target className="w-3 h-3 text-osu-accent" />
                    <input
                      type="number"
                      min={0}
                      max={5000}
                      value={goalDraft}
                      onChange={(e) => setGoalDraft(e.target.value)}
                      autoFocus
                      className="w-14 bg-transparent text-white font-bold outline-none select-text tabular-nums"
                    />
                    <span className="text-white/50">pp</span>
                    <button
                      type="submit"
                      className="px-1.5 py-0.5 rounded bg-osu-accent text-osu-bgDeep font-extrabold text-[10px]"
                    >
                      OK
                    </button>
                  </form>
                ) : (
                  <button
                    type="button"
                    onClick={() => {
                      setGoalDraft(String(Math.round(sessionSummary.dailyPpGoal || 25)));
                      setEditingGoal(true);
                    }}
                    className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-osu-accentDim/80 hover:bg-osu-accent/30 text-osu-accent border border-osu-accent/40 text-[10.5px] font-bold"
                  >
                    <Target className="w-3 h-3" />
                    <span>
                      {t.sessionGoalLabel}: +{Math.round(sessionSummary.dailyPpGoal || 25)}pp
                    </span>
                  </button>
                )}

                <button
                  type="button"
                  onClick={onResetSession}
                  className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-white/5 hover:bg-white/10 text-white/70 hover:text-white border border-white/10 text-[10.5px] font-semibold"
                >
                  <RotateCcw className="w-3 h-3" />
                  <span>{t.sessionReset}</span>
                </button>
              </div>
            </div>

            {/* 4 Key KPI Tiles */}
            <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5">
              <div className="rounded-xl bg-osu-bg/75 border border-white/8 p-2.5">
                <div className="text-[10px] font-semibold text-white/55">{t.sessionPpDelta}</div>
                <div
                  className={`text-base font-extrabold tabular-nums mt-0.5 ${
                    sessionSummary.ppDelta > 0
                      ? 'text-emerald-300'
                      : sessionSummary.ppDelta < 0
                        ? 'text-rose-300'
                        : 'text-white'
                  }`}
                >
                  {sessionSummary.ppDelta > 0 ? `+${sessionSummary.ppDelta.toFixed(1)}` : sessionSummary.ppDelta.toFixed(1)} pp
                </div>
                {sessionSummary.dailyPpGoal > 0 && (
                  <div className="mt-1.5 h-1.5 w-full rounded-full bg-white/10 overflow-hidden">
                    <div
                      className="h-full rounded-full bg-osu-accent transition-all"
                      style={{
                        width: `${Math.max(0, Math.min(100, (sessionSummary.ppDelta / sessionSummary.dailyPpGoal) * 100))}%`,
                      }}
                    />
                  </div>
                )}
              </div>

              <div className="rounded-xl bg-osu-bg/75 border border-white/8 p-2.5">
                <div className="text-[10px] font-semibold text-white/55">{t.sessionRankDelta}</div>
                <div
                  className={`text-base font-extrabold tabular-nums mt-0.5 ${
                    sessionSummary.rankDelta > 0
                      ? 'text-emerald-300'
                      : sessionSummary.rankDelta < 0
                        ? 'text-rose-300'
                        : 'text-white'
                  }`}
                >
                  {sessionSummary.rankDelta > 0
                    ? `▲ +${sessionSummary.rankDelta.toLocaleString()}`
                    : sessionSummary.rankDelta < 0
                      ? `▼ ${sessionSummary.rankDelta.toLocaleString()}`
                      : '—'}
                </div>
                <div className="text-[10px] text-white/45 tabular-nums mt-0.5">
                  {sessionSummary.currentGlobalRank > 0 ? `#${sessionSummary.currentGlobalRank.toLocaleString()}` : '—'}
                </div>
              </div>

              <div className="rounded-xl bg-osu-bg/75 border border-white/8 p-2.5">
                <div className="text-[10px] font-semibold text-white/55">{t.sessionPlays}</div>
                <div className="text-base font-extrabold text-white tabular-nums mt-0.5">
                  {sessionSummary.totalPlays}
                </div>
                <div className="text-[10px] tabular-nums mt-0.5 flex flex-wrap items-center gap-x-1.5 gap-y-0.5">
                  <span className="text-emerald-300 font-bold">{sessionSummary.passCount} Pass</span>
                  <span className="text-white/25">·</span>
                  <span className="text-rose-300 font-bold">{sessionSummary.failCount ?? 0} Fail</span>
                  <span className="text-white/25">·</span>
                  <span className="text-amber-300 font-bold">
                    {sessionSummary.quitCount ?? Math.max(0, sessionSummary.failOrRetryCount - (sessionSummary.failCount ?? 0) - (sessionSummary.retryCount ?? 0))} Quit
                  </span>
                  {(sessionSummary.retryCount ?? 0) > 0 && (
                    <>
                      <span className="text-white/25">·</span>
                      <span className="text-sky-300 font-bold">{sessionSummary.retryCount} Retry</span>
                    </>
                  )}
                </div>
              </div>

              <div className="rounded-xl bg-osu-bg/75 border border-white/8 p-2.5">
                <div className="text-[10px] font-semibold text-white/55">{t.sessionPlaytime}</div>
                <div className="text-base font-extrabold text-white tabular-nums mt-0.5">
                  {Math.floor(sessionSummary.totalPlaySeconds / 3600) > 0
                    ? `${Math.floor(sessionSummary.totalPlaySeconds / 3600)}h ${Math.floor((sessionSummary.totalPlaySeconds % 3600) / 60)}m`
                    : `${Math.floor(sessionSummary.totalPlaySeconds / 60)}m ${sessionSummary.totalPlaySeconds % 60}s`}
                </div>
                <div className="text-[10px] text-white/45 mt-0.5">
                  {sessionSummary.currentPp > 0 ? `${sessionSummary.currentPp.toLocaleString()} pp` : 'Live tosu'}
                </div>
              </div>
            </div>

            {/* Best Play of Today Highlight */}
            {sessionSummary.bestPlay ? (
              <div className="rounded-xl bg-gradient-to-r from-osu-accentDim/60 via-osu-bg/85 to-osu-bg/85 border border-osu-accent/35 px-3 py-2 flex items-center justify-between gap-3">
                <div className="flex items-center gap-2.5 min-w-0">
                  <Trophy className="w-4 h-4 text-amber-300 shrink-0" />
                  <div className="min-w-0">
                    <div className="text-[10px] font-extrabold text-amber-200/90 uppercase tracking-wider">
                      {t.sessionBestPlay}
                    </div>
                    <div className="text-xs font-extrabold text-white truncate">
                      {sessionSummary.bestPlay.title}{' '}
                      {sessionSummary.bestPlay.version && (
                        <span className="text-osu-accent">[{sessionSummary.bestPlay.version}]</span>
                      )}
                    </div>
                    <div className="text-[10.5px] text-white/65 tabular-nums flex items-center gap-1.5">
                      <span>★ {sessionSummary.bestPlay.stars.toFixed(2)}</span>
                      {sessionSummary.bestPlay.mods && (
                        <span className="text-osu-accent font-bold">+{sessionSummary.bestPlay.mods}</span>
                      )}
                      <span>· {sessionSummary.bestPlay.accuracy.toFixed(2)}%</span>
                      <span>· {sessionSummary.bestPlay.countMiss} miss</span>
                    </div>
                  </div>
                </div>
                <div className="text-right shrink-0 flex items-center gap-2.5">
                  <div>
                    <div className="text-sm font-black text-osu-accent tabular-nums">
                      {Math.round(sessionSummary.bestPlay.pp)} pp
                    </div>
                    <div className="text-[10px] font-bold text-amber-200">{sessionSummary.bestPlay.grade}</div>
                  </div>
                  {sessionSummary.bestPlay.beatmapsetId > 0 && (
                    <button
                      type="button"
                      onClick={() =>
                        onInspectById(sessionSummary.bestPlay!.beatmapsetId, sessionSummary.bestPlay!.beatmapId)
                      }
                      className="px-2 py-1 rounded-lg text-[10.5px] font-bold bg-black/45 hover:bg-osu-accent hover:text-osu-bgDeep border border-white/12 transition-colors"
                    >
                      {t.profileInspect}
                    </button>
                  )}
                </div>
              </div>
            ) : (
              <div className="text-[11px] text-white/50 flex items-center gap-1.5 px-1">
                <Trophy className="w-3.5 h-3.5 text-white/35" />
                <span>{t.sessionNoBest}</span>
              </div>
            )}

            {/* Compact Live Session Plays Strip (distinct PASS / FAIL / QUIT / RETRY badges + filter) */}
            {sessionSummary.plays.length > 0 && (
              <div className="pt-1 border-t border-white/8 space-y-2">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="text-[10.5px] font-bold text-white/60">{t.sessionRecordedSection}</div>
                  <div className="flex items-center gap-1 bg-black/35 p-0.5 rounded-lg border border-white/10">
                    {(
                      [
                        { id: 'all', label: t.sessionFilterAll, activeCls: 'bg-white/20 text-white' },
                        { id: 'Pass', label: t.sessionOutcomePass, activeCls: 'bg-emerald-500/30 text-emerald-200' },
                        { id: 'Fail', label: t.sessionOutcomeFail, activeCls: 'bg-rose-500/30 text-rose-200' },
                        { id: 'Quit', label: t.sessionOutcomeQuit, activeCls: 'bg-amber-500/30 text-amber-200' },
                        { id: 'Retry', label: t.sessionOutcomeRetry, activeCls: 'bg-sky-500/30 text-sky-200' },
                      ] as const
                    ).map((f) => (
                      <button
                        key={f.id}
                        type="button"
                        onClick={() => setSessionOutcomeFilter(f.id)}
                        className={`px-2 py-0.5 rounded text-[9.5px] font-extrabold transition-colors ${
                          sessionOutcomeFilter === f.id
                            ? f.activeCls
                            : 'text-white/50 hover:text-white/85'
                        }`}
                      >
                        {f.label}
                      </button>
                    ))}
                  </div>
                </div>
                <div className="space-y-1 max-h-48 overflow-y-auto pr-1">
                  {sessionSummary.plays
                    .filter((p) => sessionOutcomeFilter === 'all' || resolveSessionOutcome(p) === sessionOutcomeFilter)
                    .slice(0, 15)
                    .map((p: SessionRecordedPlay, idx: number) => {
                      const outcome = resolveSessionOutcome(p);
                      const gr = getGradeStyle(
                        outcome === 'Fail' ? 'F' : outcome === 'Quit' ? 'Q' : outcome === 'Retry' ? 'R' : p.grade
                      );
                      const progPct = p.progressPercent ?? 0;

                      const rowBorderCls =
                        outcome === 'Fail'
                          ? 'border-rose-500/25 hover:border-rose-400/45'
                          : outcome === 'Quit'
                            ? 'border-amber-400/25 hover:border-amber-400/45'
                            : outcome === 'Retry'
                              ? 'border-sky-400/25 hover:border-sky-400/45'
                              : 'border-emerald-400/25 hover:border-osu-accent/50';

                      return (
                        <div
                          key={`${p.beatmapId}-${p.playedAt}-${idx}`}
                          onClick={() => {
                            if (p.beatmapsetId > 0) onInspectById(p.beatmapsetId, p.beatmapId);
                          }}
                          className={`flex items-center justify-between gap-2 rounded-lg bg-black/30 border px-2.5 py-1.5 text-[11px] transition-colors ${rowBorderCls} ${
                            p.beatmapsetId > 0 ? 'cursor-pointer hover:bg-white/[0.04]' : ''
                          }`}
                        >
                          <div className="flex items-center gap-2 min-w-0">
                            <span
                              className={`w-6 h-6 rounded border flex items-center justify-center font-black text-[10px] shrink-0 ${gr.className}`}
                              title={outcome}
                            >
                              {outcome === 'Fail' ? (
                                <Skull className="w-3.5 h-3.5" />
                              ) : outcome === 'Quit' ? (
                                <LogOut className="w-3.5 h-3.5" />
                              ) : outcome === 'Retry' ? (
                                <RotateCcw className="w-3.5 h-3.5" />
                              ) : (
                                gr.label
                              )}
                            </span>
                            <div className="min-w-0">
                              <div className="font-bold text-white truncate">
                                {p.artist ? `${p.artist} - ${p.title}` : p.title}
                                {p.version && <span className="text-white/55 font-medium ml-1">[{p.version}]</span>}
                              </div>
                              <div className="text-[10px] text-white/50 tabular-nums">
                                ★ {p.stars.toFixed(2)} {p.mods ? `+${p.mods}` : ''} · {p.accuracy.toFixed(2)}% ·{' '}
                                {p.countMiss} miss
                                {!p.passed && progPct > 0 ? ` · ${progPct}%` : ''} · {formatRelativeTime(p.playedAt, lang)}
                              </div>
                            </div>
                          </div>
                          <div className="shrink-0 flex items-center gap-1.5 tabular-nums">
                            {outcome === 'Pass' ? (
                              <span className="px-2 py-0.5 rounded-md bg-emerald-500/20 text-emerald-200 border border-emerald-400/45 font-extrabold text-[10.5px]">
                                {p.pp > 0 ? `${Math.round(p.pp)}pp` : t.sessionOutcomePass}
                              </span>
                            ) : outcome === 'Fail' ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-rose-500/20 text-rose-300 border border-rose-500/50 font-extrabold text-[10px]">
                                {t.sessionOutcomeFail}
                                {progPct > 0 ? ` ${progPct}%` : ''}
                              </span>
                            ) : outcome === 'Quit' ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-amber-500/20 text-amber-200 border border-amber-400/50 font-extrabold text-[10px]">
                                {t.sessionOutcomeQuit}
                                {progPct > 0 ? ` ${progPct}%` : ''}
                              </span>
                            ) : (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-sky-500/20 text-sky-200 border border-sky-400/50 font-extrabold text-[10px]">
                                {t.sessionOutcomeRetry}
                                {progPct > 0 ? ` ${progPct}%` : ''}
                              </span>
                            )}
                          </div>
                        </div>
                      );
                    })}
                </div>
              </div>
            )}
          </section>
        )}

        {bundle?.error && (
          <div className="rounded-xl bg-rose-500/15 border border-rose-500/40 px-4 py-2.5 flex items-center gap-2 text-xs text-rose-200">
            <AlertTriangle className="w-4 h-4 text-rose-400 shrink-0" />
            <span>{bundle.error}</span>
          </div>
        )}

        {loading && !profile ? (
          <div className="space-y-3">
            <div className="h-56 rounded-2xl osu-shimmer border border-white/10" />
            <div className="h-16 rounded-xl osu-shimmer border border-white/10" />
            <div className="h-16 rounded-xl osu-shimmer border border-white/10" />
          </div>
        ) : profile ? (
          /* Hero Esports Profile Card */
          <section className="rounded-2xl overflow-hidden bg-osu-surface/95 border border-white/12 shadow-osu-modal">
            <div className="relative min-h-[156px] overflow-hidden flex flex-col justify-between p-4">
              {profile.coverUrl && (
                <img src={profile.coverUrl} alt="" className="absolute inset-0 w-full h-full object-cover opacity-55" />
              )}
              <div className="absolute inset-0 bg-gradient-to-b from-black/30 via-black/75 to-osu-surface" />

              {/* Top-Right Quick Actions */}
              <div className="relative z-10 flex items-center justify-end gap-2">
                <button
                  type="button"
                  onClick={() => onSaveDefaultUsername(profile.username, profile.mode)}
                  className={`flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-semibold backdrop-blur-md border transition-colors ${
                    isSavedDefault
                      ? 'bg-emerald-500/25 text-emerald-300 border-emerald-400/50'
                      : 'bg-black/55 hover:bg-black/80 text-white/90 border-white/15'
                  }`}
                >
                  <UserCheck className="w-3.5 h-3.5" />
                  <span>{isSavedDefault ? t.profileSavedMine : t.profileSaveMine}</span>
                </button>
                <button
                  type="button"
                  onClick={() => hostBridge.openExternalUrl(`https://osu.ppy.sh/users/${profile.id}/${profile.mode}`)}
                  className="flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-semibold bg-black/55 hover:bg-black/80 backdrop-blur-md text-white/90 border border-white/15"
                >
                  <ExternalLink className="w-3.5 h-3.5" />
                  <span>osu.ppy.sh</span>
                </button>
              </div>

              {/* Bottom Avatar + Name + Always-Visible Responsive Rank & PP */}
              <div className="relative z-10 mt-3 flex flex-wrap items-end justify-between gap-4">
                <div className="flex items-end gap-3.5 min-w-0">
                  <div
                    className={`relative shrink-0 p-[2.5px] rounded-2xl shadow-osu-glow ${
                      profile.isSupporter
                        ? 'bg-gradient-to-br from-pink-400 via-osu-accent to-amber-300'
                        : 'bg-gradient-to-br from-osu-accent to-white/30'
                    }`}
                  >
                    <img
                      src={profile.avatarUrl}
                      alt={profile.username}
                      className="w-20 h-20 rounded-[13px] object-cover bg-osu-bgDeep block"
                    />
                    {profile.isOnline && (
                      <span className="absolute -bottom-1 -right-1 w-4 h-4 rounded-full bg-emerald-400 ring-2 ring-osu-surface animate-pulse-glow" />
                    )}
                  </div>

                  <div className="min-w-0 pb-0.5">
                    <div className="flex items-center gap-2">
                      <h2 className="text-xl font-black text-white truncate drop-shadow">{profile.username}</h2>
                      {profile.isSupporter && (
                        <span className="px-1.5 py-0.5 rounded-md bg-pink-500/30 text-pink-200 border border-pink-400/50 inline-flex items-center gap-0.5 text-[10px] font-bold">
                          <Heart className="w-2.5 h-2.5 fill-current" /> supporter
                        </span>
                      )}
                    </div>
                    <div className="flex items-center gap-2 text-xs text-white/75 mt-0.5">
                      <span className="px-1.5 py-0.5 rounded bg-white/10 font-extrabold text-[10px] leading-none">
                        {profile.countryCode}
                      </span>
                      <span>{profile.countryName}</span>
                      {profile.title && (
                        <>
                          <span>·</span>
                          <span className="text-osu-accent font-semibold truncate">{profile.title}</span>
                        </>
                      )}
                    </div>
                  </div>
                </div>

                {/* Primary Esports Rank & PP Strip (always visible at all widths!) */}
                <div className="flex items-center gap-5 shrink-0 pb-0.5 tabular-nums">
                  <div className="text-right">
                    <div className="text-[10px] uppercase tracking-wider text-white/55">{t.profileGlobalRank}</div>
                    <div className="text-2xl font-black text-white leading-none">
                      {profile.globalRank ? `#${profile.globalRank.toLocaleString()}` : '—'}
                    </div>
                    <div className="text-[11px] text-white/65 mt-1">
                      {profile.countryCode} {profile.countryRank ? `#${profile.countryRank.toLocaleString()}` : '—'}
                      {profile.highestRank ? ` · ${t.profilePeakRank} #${profile.highestRank.toLocaleString()}` : ''}
                    </div>
                  </div>
                  <div className="text-right">
                    <div className="text-[10px] uppercase tracking-wider text-white/55">PP</div>
                    <div className="text-2xl font-black text-osu-accent leading-none drop-shadow">
                      {Math.round(profile.pp).toLocaleString()}
                    </div>
                    <div className="text-[11px] text-white/70 mt-1">{profile.hitAccuracy.toFixed(2)}% acc</div>
                  </div>
                </div>
              </div>
            </div>

            {/* Stats Bento + Interactive 90d Rank Chart + Balanced 5-Col Grade Strip */}
            <div className="p-4 space-y-3">
              <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5 items-stretch">
                <div className="lg:col-span-5 grid grid-cols-2 gap-2 tabular-nums">
                  <div className="bg-osu-bg/75 rounded-xl p-2.5 border border-white/8">
                    <div className="text-[10.5px] text-white/55">{t.profilePlayCount}</div>
                    <div className="text-sm font-extrabold text-white mt-0.5">{profile.playCount.toLocaleString()}</div>
                    <div className="text-[10px] text-white/45 mt-0.5">
                      Max {profile.maxCombo.toLocaleString()}x
                    </div>
                  </div>
                  <div className="bg-osu-bg/75 rounded-xl p-2.5 border border-white/8">
                    <div className="text-[10.5px] text-white/55">{t.profilePlayTime}</div>
                    <div className="text-sm font-extrabold text-white mt-0.5">{formatPlayTime(profile.playTimeSeconds)}</div>
                    <div className="text-[10px] text-white/45 mt-0.5">
                      Score {formatCompactNumber(profile.rankedScore)}
                    </div>
                  </div>
                  <div className="col-span-2 bg-osu-bg/75 rounded-xl p-2.5 border border-white/8">
                    <div className="text-[10.5px] text-white/55 flex items-center justify-between">
                      <span>
                        {t.profileLevel} <span className="text-white font-extrabold ml-1">{profile.levelCurrent}</span>
                      </span>
                      <span className="text-osu-accent font-bold">{profile.levelProgress}%</span>
                    </div>
                    <div className="h-1.5 bg-black/60 rounded-full overflow-hidden mt-2">
                      <div
                        className="h-full bg-gradient-to-r from-osu-accent to-osu-accentHover rounded-full"
                        style={{ width: `${Math.min(100, profile.levelProgress)}%` }}
                      />
                    </div>
                  </div>
                </div>

                {/* Interactive 90-Day Rank History Chart */}
                <div className="lg:col-span-7 bg-osu-bg/70 rounded-xl p-3 border border-white/8 flex items-center">
                  {profile.rankHistory.length >= 2 ? (
                    <InteractiveRankChart data={profile.rankHistory} lang={lang} />
                  ) : (
                    <div className="w-full h-[70px] flex items-center justify-center text-xs text-white/40">—</div>
                  )}
                </div>
              </div>

              {/* Balanced 5-Column Metallic/Gold Grade Strip */}
              <div className="grid grid-cols-5 gap-2 tabular-nums">
                {[
                  { label: 'SSH', val: profile.gradeCounts.ssh, cls: 'from-slate-100/20 to-slate-400/10 text-slate-100 border-slate-200/40' },
                  { label: 'SS', val: profile.gradeCounts.ss, cls: 'from-amber-300/20 to-yellow-500/10 text-amber-200 border-amber-300/45' },
                  { label: 'SH', val: profile.gradeCounts.sh, cls: 'from-sky-100/20 to-slate-300/10 text-sky-100 border-sky-200/40' },
                  { label: 'S', val: profile.gradeCounts.s, cls: 'from-amber-400/20 to-orange-500/10 text-amber-300 border-amber-400/45' },
                  { label: 'A', val: profile.gradeCounts.a, cls: 'from-emerald-400/20 to-emerald-600/10 text-emerald-300 border-emerald-400/40' },
                ].map((g) => (
                  <div
                    key={g.label}
                    className={`rounded-xl border bg-gradient-to-br px-2.5 py-2 flex items-center justify-between ${g.cls}`}
                  >
                    <span className="text-xs font-black">{g.label}</span>
                    <span className="text-xs font-extrabold text-white">{g.val.toLocaleString()}</span>
                  </div>
                ))}
              </div>
            </div>
          </section>
        ) : (
          <div className="rounded-2xl bg-osu-surface/80 border border-white/10 p-6 text-center">
            <User className="w-9 h-9 text-osu-accent mx-auto mb-2 opacity-85" />
            <h3 className="text-sm font-bold text-white">{t.profilePromptTitle}</h3>
            <p className="text-xs text-white/55 mt-1 max-w-md mx-auto">{t.profilePromptHint}</p>
          </div>
        )}

        {/* Sub-tabs: Online Recent 24h | Top Plays | Local & Session */}
        <section className="space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-white/10 pb-2">
            <div className="flex items-center gap-1.5">
              <button
                type="button"
                onClick={() => setSubTab('recent')}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold border transition-all ${
                  subTab === 'recent'
                    ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                    : 'bg-black/25 text-white/70 border-transparent hover:text-white'
                }`}
              >
                <Clock className="w-3.5 h-3.5" />
                <span>{t.profileTabRecentOnline}</span>
                <span className="px-1.5 py-0.5 rounded-full text-[10px] leading-none bg-white/10 tabular-nums">
                  {visibleRecent.length}
                </span>
              </button>

              <button
                type="button"
                onClick={() => setSubTab('best')}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold border transition-all ${
                  subTab === 'best'
                    ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                    : 'bg-black/25 text-white/70 border-transparent hover:text-white'
                }`}
              >
                <Trophy className="w-3.5 h-3.5" />
                <span>{t.profileTabBest}</span>
                <span className="px-1.5 py-0.5 rounded-full text-[10px] leading-none bg-white/10 tabular-nums">
                  {bestScores.length}
                </span>
              </button>

              <button
                type="button"
                onClick={() => setSubTab('local')}
                className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold border transition-all ${
                  subTab === 'local'
                    ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                    : 'bg-black/25 text-white/70 border-transparent hover:text-white'
                }`}
              >
                <History className="w-3.5 h-3.5" />
                <span>{t.profileTabLocal}</span>
                <span className="px-1.5 py-0.5 rounded-full text-[10px] leading-none bg-white/10 tabular-nums">
                  {sessionPlays.length + localScores.length}
                </span>
              </button>
            </div>

            {subTab === 'recent' && (
              <label className="flex items-center gap-1.5 text-xs text-white/75 cursor-pointer">
                <input
                  type="checkbox"
                  checked={includeFails}
                  onChange={(e) => setIncludeFails(e.target.checked)}
                  className="accent-[hsl(var(--osu-hue),85%,64%)]"
                />
                <span>{t.profileIncludeFails}</span>
              </label>
            )}
          </div>

          {subTab === 'recent' && (
            <div className="space-y-2">
              {visibleRecent.length === 0 ? (
                <div className="rounded-xl bg-osu-surface/60 border border-white/8 p-6 text-center">
                  <Sparkles className="w-6 h-6 text-white/35 mx-auto mb-1.5" />
                  <p className="text-xs font-semibold text-white/75">{t.profileNoRecentOnline}</p>
                  <p className="text-[11px] text-white/45 mt-1 max-w-lg mx-auto">{t.profileNoRecentHint}</p>
                </div>
              ) : (
                visibleRecent.map((sc) => renderOnlineScoreRow(sc))
              )}
            </div>
          )}

          {subTab === 'best' && (
            <div className="space-y-2">
              {bestScores.length === 0 ? (
                <div className="rounded-xl bg-osu-surface/60 border border-white/8 p-6 text-center">
                  <Award className="w-6 h-6 text-white/35 mx-auto mb-1.5" />
                  <p className="text-xs font-semibold text-white/75">{t.profileNoBest}</p>
                </div>
              ) : (
                bestScores.map((sc, i) => renderOnlineScoreRow(sc, i))
              )}
            </div>
          )}

          {subTab === 'local' && (
            <div className="space-y-4">
              <div className="space-y-2">
                <h3 className="text-xs font-bold text-osu-accent flex items-center gap-1.5">
                  <Clock className="w-3.5 h-3.5" />
                  <span>{t.profileSessionSection}</span>
                </h3>
                {sessionPlays.length === 0 ? (
                  <p className="text-xs text-white/45 bg-osu-bg/50 border border-white/8 rounded-xl p-3">
                    {t.profileSessionEmpty}
                  </p>
                ) : (
                  <div className="space-y-1.5">{sessionPlays.slice(0, 12).map(renderSessionRow)}</div>
                )}
              </div>

              <div className="space-y-2">
                <h3 className="text-xs font-bold text-white/80 flex items-center gap-1.5">
                  <HardDrive className="w-3.5 h-3.5 text-osu-accent" />
                  <span>{t.profileLocalScoresSection}</span>
                </h3>
                {localScores.length === 0 ? (
                  <p className="text-xs text-white/45 bg-osu-bg/50 border border-white/8 rounded-xl p-3">
                    {t.profileLocalScoresEmpty}
                  </p>
                ) : (
                  <div className="space-y-2">{localScores.map(renderLocalScoreRow)}</div>
                )}
              </div>
            </div>
          )}
        </section>
      </main>
    </div>
  );
};
