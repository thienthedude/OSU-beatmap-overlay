import React, { useCallback, useEffect, useState } from 'react';
import {
  AlertTriangle,
  Crown,
  Globe,
  Info,
  Loader2,
  RefreshCw,
  Trophy,
  UserCheck,
} from 'lucide-react';
import type { BeatmapCountryRankingResult, BeatmapRankScoreEntry } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { hostBridge } from '../services/hostBridge';

const POPULAR_COUNTRIES: { code: string; label: string }[] = [
  { code: 'VN', label: 'VN · Vietnam' },
  { code: 'US', label: 'US · United States' },
  { code: 'JP', label: 'JP · Japan' },
  { code: 'KR', label: 'KR · South Korea' },
  { code: 'PH', label: 'PH · Philippines' },
  { code: 'ID', label: 'ID · Indonesia' },
  { code: 'MY', label: 'MY · Malaysia' },
  { code: 'TH', label: 'TH · Thailand' },
  { code: 'SG', label: 'SG · Singapore' },
  { code: 'TW', label: 'TW · Taiwan' },
  { code: 'CN', label: 'CN · China' },
  { code: 'RU', label: 'RU · Russia' },
  { code: 'DE', label: 'DE · Germany' },
  { code: 'FR', label: 'FR · France' },
  { code: 'GB', label: 'GB · United Kingdom' },
  { code: 'CA', label: 'CA · Canada' },
  { code: 'AU', label: 'AU · Australia' },
  { code: 'BR', label: 'BR · Brazil' },
  { code: 'PL', label: 'PL · Poland' },
  { code: 'UA', label: 'UA · Ukraine' },
  { code: 'CL', label: 'CL · Chile' },
];

function getGradeClass(grade: string): string {
  switch (grade.toUpperCase()) {
    case 'SSH':
    case 'XH':
      return 'bg-sky-200/20 text-sky-100 border-sky-200/50';
    case 'SS':
    case 'X':
      return 'bg-amber-400/25 text-amber-200 border-amber-300/60';
    case 'SH':
      return 'bg-slate-200/20 text-slate-100 border-slate-300/45';
    case 'S':
      return 'bg-yellow-400/20 text-yellow-200 border-yellow-400/50';
    case 'A':
      return 'bg-emerald-500/20 text-emerald-300 border-emerald-400/45';
    case 'B':
      return 'bg-sky-500/20 text-sky-300 border-sky-400/40';
    case 'C':
      return 'bg-violet-500/20 text-violet-300 border-violet-400/40';
    default:
      return 'bg-rose-500/20 text-rose-300 border-rose-400/40';
  }
}

interface CountryRankingPanelProps {
  lang: LangCode;
  beatmapId: number;
  beatmapsetId?: number;
  beatmapChecksum?: string;
  mode: string;
  defaultCountryCode?: string;
  defaultClassicOnly?: boolean;
  username?: string;
  compact?: boolean;
}

export const CountryRankingPanel: React.FC<CountryRankingPanelProps> = ({
  lang,
  beatmapId,
  beatmapsetId = 0,
  beatmapChecksum = '',
  mode,
  defaultCountryCode,
  defaultClassicOnly = true,
  username,
  compact = false,
}) => {
  const t = TRANSLATIONS[lang];
  const initialCountry = (defaultCountryCode || 'VN').toUpperCase();

  const [countryCode, setCountryCode] = useState<string>(initialCountry);
  const [scope, setScope] = useState<'country' | 'global'>('country');
  const [classicOnly, setClassicOnly] = useState<boolean>(defaultClassicOnly);
  const [result, setResult] = useState<BeatmapCountryRankingResult | null>(null);
  const [loading, setLoading] = useState<boolean>(false);

  useEffect(() => {
    setClassicOnly(defaultClassicOnly);
  }, [defaultClassicOnly]);

  useEffect(() => {
    if (defaultCountryCode && defaultCountryCode.length === 2) {
      setCountryCode(defaultCountryCode.toUpperCase());
    }
  }, [defaultCountryCode]);

  const fetchRanking = useCallback(
    async (forceRefresh = false) => {
      if (!beatmapId || beatmapId <= 0) {
        setResult(null);
        return;
      }
      setLoading(true);
      try {
        const res = await hostBridge.getBeatmapCountryRanking({
          beatmapId,
          beatmapsetId,
          beatmapChecksum,
          mode,
          countryCode,
          username: username || '',
          classicOnly,
          forceRefresh,
        });
        setResult(res);
      } catch (err) {
        if (err instanceof Error && err.message === 'cancelled') return;
        setResult(null);
      } finally {
        setLoading(false);
      }
    },
    [beatmapId, beatmapsetId, beatmapChecksum, mode, countryCode, username, classicOnly]
  );

  useEffect(() => {
    fetchRanking(false);
  }, [fetchRanking]);

  const displayedRows: BeatmapRankScoreEntry[] =
    scope === 'country' ? result?.countryScores ?? [] : result?.globalScores ?? [];

  const countryList = POPULAR_COUNTRIES.some((c) => c.code === countryCode)
    ? POPULAR_COUNTRIES
    : [{ code: countryCode, label: `${countryCode}` }, ...POPULAR_COUNTRIES];

  return (
    <div className="rounded-xl bg-osu-bg/80 border border-white/10 overflow-hidden">
      {/* Header Controls */}
      <div className="px-3.5 py-2.5 border-b border-white/10 bg-black/25 flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <Trophy className="w-4 h-4 text-amber-300 shrink-0" />
          <span className="text-xs font-extrabold text-white">{t.crTitle}</span>
          {result?.hasTosuCountryData && (
            <span className="px-1.5 py-0.5 rounded bg-emerald-500/20 border border-emerald-400/45 text-emerald-200 text-[10px] font-extrabold">
              {t.crTosuExactBadge}
            </span>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          {/* Country Picker */}
          <select
            aria-label="Country"
            value={countryCode}
            onChange={(e) => setCountryCode(e.target.value)}
            className="h-7 px-2 rounded-lg bg-osu-surface border border-white/15 text-[11px] font-bold text-white outline-none focus:border-osu-accent"
          >
            {countryList.map((c) => (
              <option key={c.code} value={c.code} className="bg-[#1b1520] text-white">
                {c.label}
              </option>
            ))}
          </select>

          {/* Scope Toggle: Country vs Top 50 Global */}
          <div className="flex items-center bg-black/45 p-0.5 rounded-lg border border-white/10">
            <button
              type="button"
              onClick={() => setScope('country')}
              className={`px-2 py-0.5 rounded-md text-[10.5px] font-extrabold transition-all ${
                scope === 'country'
                  ? 'bg-osu-accent text-osu-bgDeep'
                  : 'text-white/65 hover:text-white'
              }`}
            >
              {countryCode} ({result?.countryScores.length ?? 0})
            </button>
            <button
              type="button"
              onClick={() => setScope('global')}
              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-md text-[10.5px] font-extrabold transition-all ${
                scope === 'global'
                  ? 'bg-osu-accent text-osu-bgDeep'
                  : 'text-white/65 hover:text-white'
              }`}
            >
              <Globe className="w-3 h-3" />
              <span>Top {result?.totalGlobalFetched ?? 50}</span>
            </button>
          </div>

          {/* Classic / Lazer Toggle */}
          <button
            type="button"
            onClick={() => setClassicOnly((v) => !v)}
            className="h-7 px-2 rounded-lg bg-osu-surface/80 hover:bg-osu-cardHover border border-white/12 text-[10.5px] font-bold text-white/80 hover:text-white"
            title={classicOnly ? 'osu!stable Classic Scoring' : 'osu!lazer Scoring'}
          >
            {classicOnly ? t.crClassic : t.crLazer}
          </button>

          {/* Refresh */}
          <button
            type="button"
            disabled={loading}
            onClick={() => fetchRanking(true)}
            className="h-7 w-7 flex items-center justify-center rounded-lg bg-osu-surface/80 hover:bg-osu-cardHover border border-white/12 text-white/75 hover:text-white disabled:opacity-50"
            title={t.profileRefresh}
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {/* Body */}
      <div className="p-3.5 space-y-3">
        {result?.error && (
          <div className="rounded-lg bg-amber-500/15 border border-amber-400/35 px-3 py-2 text-[11px] text-amber-200 flex items-center gap-2">
            <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
            <span>{result.error}</span>
          </div>
        )}

        {/* Your Standing Hero Card */}
        {!loading && result && (
          <div
            className={`rounded-xl border p-3 flex flex-wrap items-center justify-between gap-3 ${
              result.myCountryRank
                ? 'bg-gradient-to-r from-amber-500/15 via-osu-accentDim/60 to-osu-surface/90 border-amber-300/45'
                : result.myBestScore
                  ? 'bg-osu-surface/85 border-osu-accent/35'
                  : 'bg-black/25 border-white/10'
            }`}
          >
            <div className="flex items-center gap-3 min-w-0">
              <div
                className={`w-11 h-11 rounded-xl flex flex-col items-center justify-center shrink-0 border ${
                  result.myCountryRank === 1
                    ? 'bg-amber-400/25 border-amber-300 text-amber-200'
                    : result.myCountryRank
                      ? 'bg-osu-accentDim border-osu-accent/60 text-osu-accent'
                      : 'bg-white/5 border-white/15 text-white/55'
                }`}
              >
                {result.myCountryRank === 1 ? (
                  <Crown className="w-4 h-4 mb-0.5 text-amber-300" />
                ) : (
                  <UserCheck className="w-4 h-4 mb-0.5" />
                )}
                <span className="text-[10px] font-black tabular-nums leading-none">
                  {result.myCountryRank ? `#${result.myCountryRank}` : '—'}
                </span>
              </div>

              <div className="min-w-0">
                <div className="flex items-center gap-1.5 flex-wrap">
                  <span className="text-[11px] font-bold text-white/60">{t.crYourPosition}</span>
                  {result.myCountryRank ? (
                    <span className="px-2 py-0.5 rounded-full bg-amber-400/20 border border-amber-300/50 text-amber-200 text-[11px] font-black tabular-nums">
                      #{result.myCountryRank} {result.countryCode}
                    </span>
                  ) : null}
                  {result.myGlobalRank ? (
                    <span className="px-2 py-0.5 rounded-full bg-sky-500/20 border border-sky-400/45 text-sky-200 text-[10.5px] font-extrabold tabular-nums">
                      #{result.myGlobalRank} Global
                    </span>
                  ) : null}
                  {result.myRankSource === 'local_pb' && (
                    <span className="px-2 py-0.5 rounded-full bg-white/10 border border-white/15 text-white/75 text-[10px] font-bold">
                      {t.crLocalPbLabel}
                    </span>
                  )}
                </div>

                {result.myBestScore ? (
                  <div className="mt-1 flex items-center gap-2 flex-wrap text-xs tabular-nums">
                    <span
                      className={`px-1.5 py-0.5 rounded border text-[10px] font-black ${getGradeClass(
                        result.myBestScore.rank
                      )}`}
                    >
                      {result.myBestScore.rank}
                    </span>
                    <span className="font-extrabold text-white">
                      {result.myBestScore.score.toLocaleString()}
                    </span>
                    <span className="text-white/75 font-semibold">
                      {result.myBestScore.accuracy.toFixed(2)}%
                    </span>
                    {result.myBestScore.maxCombo > 0 && (
                      <span className="text-white/55">{result.myBestScore.maxCombo.toLocaleString()}x</span>
                    )}
                    {result.myBestScore.pp ? (
                      <span className="text-osu-accent font-extrabold">{Math.round(result.myBestScore.pp)}pp</span>
                    ) : null}
                    {result.myBestScore.mods.length > 0 && (
                      <span className="px-1.5 py-0.5 rounded bg-osu-accentDim text-osu-accent text-[10px] font-bold">
                        +{result.myBestScore.mods.join('')}
                      </span>
                    )}
                  </div>
                ) : (
                  <div className="mt-0.5 text-[11.5px] text-white/55">{t.crNotPlayed}</div>
                )}
              </div>
            </div>

            {/* Score Gap Indicator */}
            {result.myBestScore && (result.pointsToNextCountryRank || result.pointsToTop50Global) && (
              <div className="text-right space-y-0.5 text-[11px] tabular-nums shrink-0">
                {result.pointsToNextCountryRank && result.nextCountryTargetRank ? (
                  <div className="text-amber-200 font-bold">
                    {t.crNeedPointsCountry}{' '}
                    <span className="text-white font-black">
                      +{result.pointsToNextCountryRank.toLocaleString()}
                    </span>{' '}
                    {t.crToPass} #{result.nextCountryTargetRank} {result.countryCode}
                    {result.nextCountryTargetName ? ` (${result.nextCountryTargetName})` : ''}
                  </div>
                ) : null}
                {result.pointsToTop50Global && !result.myGlobalRank ? (
                  <div className="text-white/60">
                    {t.crNeedPointsCountry}{' '}
                    <span className="text-sky-200 font-bold">
                      +{result.pointsToTop50Global.toLocaleString()}
                    </span>{' '}
                    {t.crToTop50}
                  </div>
                ) : null}
              </div>
            )}
          </div>
        )}

        {/* Score Table */}
        {loading ? (
          <div className="py-8 flex items-center justify-center gap-2 text-xs text-white/65">
            <Loader2 className="w-4 h-4 animate-spin text-osu-accent" />
            <span>{t.loadingMore}</span>
          </div>
        ) : displayedRows.length === 0 ? (
          <div className="py-6 text-center space-y-1.5">
            <p className="text-xs font-semibold text-white/70">
              {scope === 'country' && (result?.totalGlobalFetched ?? 0) > 0
                ? t.crEmptyCountry
                : t.crEmptyGlobal}
            </p>
            {scope === 'country' && (result?.totalGlobalFetched ?? 0) > 0 && (
              <button
                type="button"
                onClick={() => setScope('global')}
                className="inline-flex items-center gap-1.5 px-3 py-1 rounded-lg bg-osu-accentDim hover:bg-osu-accent/30 text-osu-accent border border-osu-accent/40 text-[11px] font-bold"
              >
                <Globe className="w-3.5 h-3.5" />
                <span>{t.crGlobalTab} ({result?.totalGlobalFetched})</span>
              </button>
            )}
          </div>
        ) : (
          <div className={`${compact ? 'max-h-[260px]' : 'max-h-[460px]'} overflow-y-auto pr-1 space-y-1`}>
            {displayedRows.map((row) => {
              const displayRank = scope === 'country' ? row.countryRank : row.globalRank;
              const rankBadgeCls =
                displayRank === 1
                  ? 'bg-amber-400/25 text-amber-200 border-amber-300/60'
                  : displayRank === 2
                    ? 'bg-slate-200/20 text-slate-100 border-slate-300/50'
                    : displayRank === 3
                      ? 'bg-orange-400/20 text-orange-200 border-orange-300/50'
                      : 'bg-white/5 text-white/70 border-white/10';

              return (
                <div
                  key={`${scope}-${displayRank}-${row.username}-${row.score}`}
                  className={`flex items-center justify-between gap-2 px-2.5 py-1.5 rounded-lg border text-xs tabular-nums transition-colors ${
                    row.isCurrentUser
                      ? 'bg-osu-accentDim/80 border-osu-accent/70 ring-1 ring-osu-accent/40'
                      : 'bg-osu-surface/65 hover:bg-osu-cardHover/75 border-white/8'
                  }`}
                >
                  <div className="flex items-center gap-2 min-w-0">
                    <span
                      className={`w-8 text-center py-0.5 rounded-md border text-[10.5px] font-black shrink-0 ${rankBadgeCls}`}
                    >
                      #{displayRank}
                    </span>

                    {row.avatarUrl ? (
                      <img
                        src={row.avatarUrl}
                        alt={row.username}
                        className="w-6 h-6 rounded-full object-cover border border-white/15 shrink-0"
                        loading="lazy"
                      />
                    ) : (
                      <div className="w-6 h-6 rounded-full bg-white/10 shrink-0" />
                    )}

                    <div className="min-w-0">
                      <div className="flex items-center gap-1.5">
                        <span className="font-bold text-white truncate max-w-[140px]">
                          {row.username}
                        </span>
                        {scope === 'global' && row.countryCode && (
                          <span className="px-1 py-0.2 rounded bg-white/10 text-[9.5px] font-bold text-white/75">
                            {row.countryCode}
                          </span>
                        )}
                        {scope === 'country' && row.globalRank > 0 && (
                          <span className="text-[10px] text-white/45 font-semibold">
                            (#{row.globalRank} Global)
                          </span>
                        )}
                        {row.isCurrentUser && (
                          <span className="px-1.5 py-0.2 rounded bg-osu-accent text-osu-bgDeep text-[9.5px] font-black">
                            {t.crYouBadge}
                          </span>
                        )}
                      </div>
                    </div>
                  </div>

                  <div className="flex items-center gap-2.5 shrink-0">
                    {row.mods.length > 0 && (
                      <span className="px-1.5 py-0.5 rounded bg-osu-accentDim text-osu-accent text-[10px] font-extrabold">
                        +{row.mods.join('')}
                      </span>
                    )}
                    <span
                      className={`w-7 text-center py-0.5 rounded border text-[10px] font-black ${getGradeClass(
                        row.rank
                      )}`}
                    >
                      {row.rank}
                    </span>
                    <span className="w-20 text-right font-extrabold text-white">
                      {row.score.toLocaleString()}
                    </span>
                    <span className="w-14 text-right text-white/80 font-semibold">
                      {row.accuracy.toFixed(2)}%
                    </span>
                    <span className="hidden sm:inline-block w-14 text-right text-white/55">
                      {row.maxCombo > 0 ? `${row.maxCombo.toLocaleString()}x` : '—'}
                    </span>
                    <span className="w-14 text-right font-extrabold text-osu-accent">
                      {row.pp ? `${Math.round(row.pp)}pp` : '—'}
                    </span>
                  </div>
                </div>
              );
            })}
          </div>
        )}

        {/* Transparent Public API vs Supporter Explanation */}
        <div className="flex items-start gap-2 rounded-lg bg-black/25 border border-white/8 px-3 py-2 text-[10.5px] text-white/55 leading-relaxed">
          <Info className="w-3.5 h-3.5 shrink-0 mt-0.5 text-osu-accent/80" />
          <span>{t.crPublicLimitNote}</span>
        </div>
      </div>
    </div>
  );
};
