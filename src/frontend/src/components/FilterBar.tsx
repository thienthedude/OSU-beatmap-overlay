import React, { useEffect, useState } from 'react';
import { ChevronDown, ChevronUp, EyeOff, RotateCcw, ShieldAlert, SlidersHorizontal, X } from 'lucide-react';
import type { BeatmapSearchQuery } from '../types/api';
import { OSU_GENRES, OSU_LANGUAGES, TRANSLATIONS, type LangCode } from '../i18n/translations';
import { formatLength } from '../utils/osuColors';
import { ModeIcon } from './ModeIcon';

interface FilterBarProps {
  lang: LangCode;
  query: BeatmapSearchQuery;
  onChange: (patch: Partial<BeatmapSearchQuery>) => void;
  onResetAdvanced: () => void;
  mirrorUsed?: string;
}

const DebouncedRangeInput: React.FC<{
  label: string;
  minVal?: number | null;
  maxVal?: number | null;
  minBound?: number;
  maxBound?: number;
  step?: string;
  placeholderMin?: string;
  placeholderMax?: string;
  spectrumBar?: boolean;
  onChangeRange: (minV: number | null, maxV: number | null) => void;
}> = ({
  label,
  minVal,
  maxVal,
  minBound = 0,
  maxBound = 999,
  step = '0.5',
  placeholderMin = 'Min',
  placeholderMax = 'Max',
  spectrumBar = false,
  onChangeRange,
}) => {
  const [localMin, setLocalMin] = useState(minVal != null ? String(minVal) : '');
  const [localMax, setLocalMax] = useState(maxVal != null ? String(maxVal) : '');

  useEffect(() => {
    setLocalMin(minVal != null ? String(minVal) : '');
  }, [minVal]);

  useEffect(() => {
    setLocalMax(maxVal != null ? String(maxVal) : '');
  }, [maxVal]);

  useEffect(() => {
    const parse = (raw: string): number | null => {
      if (raw.trim() === '') return null;
      const n = Number(raw);
      if (!Number.isFinite(n)) return null;
      return Math.max(minBound, Math.min(maxBound, n));
    };

    const nextMin = parse(localMin);
    const nextMax = parse(localMax);
    if (nextMin === (minVal ?? null) && nextMax === (maxVal ?? null)) return;

    const timer = window.setTimeout(() => {
      if (nextMin != null && nextMax != null && nextMin > nextMax) {
        onChangeRange(nextMax, nextMin);
      } else {
        onChangeRange(nextMin, nextMax);
      }
    }, 300);

    return () => window.clearTimeout(timer);
  }, [localMin, localMax, minVal, maxVal, minBound, maxBound, onChangeRange]);

  return (
    <div className="flex flex-col gap-1">
      <span className="text-[11px] font-semibold text-white/65">{label}</span>
      <div className="flex items-center gap-1.5">
        <input
          type="number"
          step={step}
          value={localMin}
          onChange={(e) => setLocalMin(e.target.value)}
          placeholder={placeholderMin}
          className="w-full bg-osu-bg/90 text-xs text-white px-2.5 py-1.5 rounded-lg border border-osu-border/80 focus:border-osu-accent outline-none select-text tabular-nums"
        />
        <span className="text-white/30 text-xs">–</span>
        <input
          type="number"
          step={step}
          value={localMax}
          onChange={(e) => setLocalMax(e.target.value)}
          placeholder={placeholderMax}
          className="w-full bg-osu-bg/90 text-xs text-white px-2.5 py-1.5 rounded-lg border border-osu-border/80 focus:border-osu-accent outline-none select-text tabular-nums"
        />
      </div>
      {spectrumBar && (
        <div
          className="h-1 rounded-full opacity-80 mt-0.5"
          style={{
            background:
              'linear-gradient(90deg, #4fc0ff 0%, #7cff4f 25%, #f6f05c 45%, #ff8068 62%, #ff3c71 78%, #6563de 100%)',
          }}
        />
      )}
    </div>
  );
};

export const FilterBar: React.FC<FilterBarProps> = ({
  lang,
  query,
  onChange,
  onResetAdvanced,
  mirrorUsed,
}) => {
  const t = TRANSLATIONS[lang];
  const [advancedOpen, setAdvancedOpen] = useState(false);

  const modes: { id: number | null; label: string }[] = [
    { id: null, label: t.modeAll },
    { id: 0, label: 'osu!' },
    { id: 1, label: 'taiko' },
    { id: 2, label: 'catch' },
    { id: 3, label: 'mania' },
  ];

  const statuses: { id: string; label: string; dot: string }[] = [
    { id: 'leaderboard', label: t.statusLeaderboard, dot: '#b3ff66' },
    { id: 'ranked', label: t.statusRanked, dot: '#a3e635' },
    { id: 'qualified', label: t.statusQualified, dot: '#38bdf8' },
    { id: 'loved', label: t.statusLoved, dot: '#ff66aa' },
    { id: 'pending', label: t.statusPending, dot: '#ffd966' },
    { id: 'wip', label: t.statusWip, dot: '#fb923c' },
    { id: 'graveyard', label: t.statusGraveyard, dot: '#94a3b8' },
    { id: 'any', label: t.statusAny, dot: '#e2e8f0' },
  ];

  const sorts: { id: string; label: string }[] = [
    { id: 'ranked_desc', label: t.sortRankedDesc },
    { id: 'ranked_asc', label: t.sortRankedAsc },
    { id: 'plays_desc', label: t.sortPlaysDesc },
    { id: 'favourites_desc', label: t.sortFavsDesc },
    { id: 'difficulty_desc', label: t.sortDiffDesc },
    { id: 'difficulty_asc', label: t.sortDiffAsc },
    { id: 'updated_desc', label: t.sortUpdatedDesc },
    { id: 'bpm_desc', label: t.sortBpmDesc },
    { id: 'title_asc', label: t.sortTitleAsc },
    { id: 'artist_asc', label: t.sortArtistAsc },
  ];

  // Active filter summary chips (Spotify / osu! discovery rail)
  const activeChips: { key: string; label: string; clear: () => void }[] = [];
  if (query.minStars != null || query.maxStars != null) {
    activeChips.push({
      key: 'stars',
      label: `★ ${query.minStars ?? 0}–${query.maxStars ?? '∞'}`,
      clear: () => onChange({ minStars: null, maxStars: null }),
    });
  }
  if (query.minBpm != null || query.maxBpm != null) {
    activeChips.push({
      key: 'bpm',
      label: `BPM ${query.minBpm ?? 0}–${query.maxBpm ?? '∞'}`,
      clear: () => onChange({ minBpm: null, maxBpm: null }),
    });
  }
  if (query.minAr != null || query.maxAr != null) {
    activeChips.push({
      key: 'ar',
      label: `AR ${query.minAr ?? 0}–${query.maxAr ?? 10}`,
      clear: () => onChange({ minAr: null, maxAr: null }),
    });
  }
  if (query.minCs != null || query.maxCs != null) {
    activeChips.push({
      key: 'cs',
      label: `${query.mode === 3 ? 'Keys' : 'CS'} ${query.minCs ?? 0}–${query.maxCs ?? 10}`,
      clear: () => onChange({ minCs: null, maxCs: null }),
    });
  }
  if (query.minOd != null || query.maxOd != null) {
    activeChips.push({
      key: 'od',
      label: `OD ${query.minOd ?? 0}–${query.maxOd ?? 10}`,
      clear: () => onChange({ minOd: null, maxOd: null }),
    });
  }
  if (query.minHp != null || query.maxHp != null) {
    activeChips.push({
      key: 'hp',
      label: `HP ${query.minHp ?? 0}–${query.maxHp ?? 10}`,
      clear: () => onChange({ minHp: null, maxHp: null }),
    });
  }
  if (query.minLength != null || query.maxLength != null) {
    activeChips.push({
      key: 'len',
      label: `⏱ ${query.minLength != null ? formatLength(query.minLength) : '0:00'}–${
        query.maxLength != null ? formatLength(query.maxLength) : '∞'
      }`,
      clear: () => onChange({ minLength: null, maxLength: null }),
    });
  }
  if (query.genreId != null && query.genreId > 0) {
    const gLabel = OSU_GENRES.find((g) => g.id === query.genreId)?.label ?? String(query.genreId);
    activeChips.push({
      key: 'genre',
      label: gLabel,
      clear: () => onChange({ genreId: null }),
    });
  }
  if (query.languageId != null && query.languageId > 0) {
    const lLabel = OSU_LANGUAGES.find((l) => l.id === query.languageId)?.label ?? String(query.languageId);
    activeChips.push({
      key: 'lang',
      label: lLabel,
      clear: () => onChange({ languageId: null }),
    });
  }

  const lengthPresets: { label: string; min: number | null; max: number | null }[] = [
    { label: '<1m', min: null, max: 60 },
    { label: '1–2m', min: 60, max: 120 },
    { label: '2–4m', min: 120, max: 240 },
    { label: '4m+', min: 240, max: null },
  ];

  return (
    <section className="relative z-10 shrink-0 bg-osu-panel/85 backdrop-blur-md border-b border-white/8 px-4 py-2 space-y-2">
      {/* Row 1: Mode Segmented Tabs & Semantic Status Rail */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div
          role="tablist"
          className="flex items-center gap-0.5 bg-black/35 p-0.5 rounded-xl border border-white/10"
        >
          {modes.map((m) => {
            const active = query.mode === m.id;
            return (
              <button
                key={String(m.id)}
                type="button"
                role="tab"
                aria-selected={active}
                onClick={() => onChange({ mode: m.id })}
                className={`flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-xs font-bold transition-all duration-150 ${
                  active
                    ? 'bg-osu-accent text-osu-bgDeep shadow-sm'
                    : 'text-white/65 hover:text-white hover:bg-white/5'
                }`}
              >
                <ModeIcon mode={m.id} className="w-3.5 h-3.5" />
                <span>{m.label}</span>
              </button>
            );
          })}
        </div>

        {/* Scrollable Status Pills with semantic dots */}
        <div className="flex items-center gap-1 overflow-x-auto scrollbar-none">
          {statuses.map((s) => {
            const active = query.status === s.id;
            return (
              <button
                key={s.id}
                type="button"
                onClick={() => onChange({ status: s.id })}
                className={`shrink-0 inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11.5px] font-medium transition-all border ${
                  active
                    ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60 font-bold'
                    : 'bg-white/[0.03] text-white/65 border-white/5 hover:text-white hover:bg-white/8'
                }`}
              >
                <span className="w-1.5 h-1.5 rounded-full shrink-0" style={{ backgroundColor: s.dot }} />
                <span>{s.label}</span>
              </button>
            );
          })}
        </div>
      </div>

      {/* Row 2: Sort + Quick Switches + Advanced Toggle */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-1.5">
          <label className="flex items-center gap-1.5 text-xs text-white/60">
            <span>{t.sortLabel}:</span>
            <select
              value={query.sort}
              onChange={(e) => onChange({ sort: e.target.value })}
              className="bg-black/35 text-white text-xs font-semibold px-2.5 py-1.5 rounded-lg border border-white/12 focus:border-osu-accent outline-none cursor-pointer"
            >
              {sorts.map((s) => (
                <option key={s.id} value={s.id} className="bg-[#1b141a] text-white">
                  {s.label}
                </option>
              ))}
            </select>
          </label>

          <button
            type="button"
            onClick={() => onChange({ hideOwned: !query.hideOwned })}
            className={`flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-xs font-semibold border transition-all ${
              query.hideOwned
                ? 'bg-emerald-500/20 text-emerald-300 border-emerald-400/50'
                : 'bg-black/30 text-white/70 border-white/10 hover:text-white'
            }`}
          >
            <EyeOff className="w-3.5 h-3.5" />
            <span>{t.hideOwned}</span>
          </button>

          <button
            type="button"
            onClick={() => onChange({ includeNsfw: !query.includeNsfw })}
            className={`flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-xs font-semibold border transition-all ${
              query.includeNsfw
                ? 'bg-rose-500/20 text-rose-300 border-rose-400/50'
                : 'bg-black/30 text-white/65 border-white/10 hover:text-white'
            }`}
          >
            <ShieldAlert className="w-3.5 h-3.5" />
            <span>{t.nsfw}</span>
          </button>

          <button
            type="button"
            onClick={() => setAdvancedOpen((v) => !v)}
            className={`flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold border transition-all ${
              advancedOpen || activeChips.length > 0
                ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                : 'bg-black/30 text-white/80 border-white/10 hover:text-white'
            }`}
          >
            <SlidersHorizontal className="w-3.5 h-3.5" />
            <span>{t.advancedFilters}</span>
            {activeChips.length > 0 && (
              <span className="h-4 min-w-[16px] px-1 flex items-center justify-center rounded-full bg-osu-accent text-osu-bgDeep text-[10px] font-extrabold tabular-nums">
                {activeChips.length}
              </span>
            )}
            {advancedOpen ? <ChevronUp className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
          </button>
        </div>

        {mirrorUsed && (
          <span className="inline-flex items-center gap-1.5 text-[11px] text-white/45">
            <span className="w-1.5 h-1.5 rounded-full bg-emerald-400/80" />
            <span>
              {t.mirrorSource}: <span className="text-white/75 font-semibold">{mirrorUsed}</span>
            </span>
          </span>
        )}
      </div>

      {/* Active Filter Summary Chip Strip (always visible when filters active) */}
      {activeChips.length > 0 && (
        <div className="flex flex-wrap items-center gap-1.5 pt-0.5">
          {activeChips.map((chip) => (
            <span
              key={chip.key}
              className="inline-flex items-center gap-1 pl-2.5 pr-1 py-0.5 rounded-full text-[11px] font-semibold bg-osu-accentDim text-osu-accent border border-osu-accent/40 tabular-nums"
            >
              <button type="button" onClick={() => setAdvancedOpen(true)} className="hover:underline">
                {chip.label}
              </button>
              <button
                type="button"
                onClick={chip.clear}
                className="p-0.5 rounded-full hover:bg-osu-accent/30 transition-colors"
              >
                <X className="w-3 h-3" />
              </button>
            </span>
          ))}
          <button
            type="button"
            onClick={onResetAdvanced}
            className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[11px] text-white/55 hover:text-white hover:bg-white/10 transition-colors"
          >
            <RotateCcw className="w-3 h-3" />
            <span>{t.resetFilters}</span>
          </button>
        </div>
      )}

      {/* Smooth Animated Collapsible Advanced Filters Drawer */}
      <div
        className={`grid transition-all duration-200 ease-osu-out ${
          advancedOpen ? 'grid-rows-[1fr] opacity-100 mt-1' : 'grid-rows-[0fr] opacity-0'
        }`}
      >
        <div className="overflow-hidden">
          <div className="pt-3 pb-1 border-t border-white/10 grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-3">
            <DebouncedRangeInput
              label={t.starRating}
              minVal={query.minStars}
              maxVal={query.maxStars}
              minBound={0}
              maxBound={15}
              step="0.5"
              placeholderMin="0 ★"
              placeholderMax="10 ★"
              spectrumBar
              onChangeRange={(minStars, maxStars) => onChange({ minStars, maxStars })}
            />
            <DebouncedRangeInput
              label="BPM"
              minVal={query.minBpm}
              maxVal={query.maxBpm}
              minBound={0}
              maxBound={500}
              step="10"
              placeholderMin="60"
              placeholderMax="300"
              onChangeRange={(minBpm, maxBpm) => onChange({ minBpm, maxBpm })}
            />
            <DebouncedRangeInput
              label="AR (Approach Rate)"
              minVal={query.minAr}
              maxVal={query.maxAr}
              minBound={0}
              maxBound={10}
              step="0.5"
              placeholderMin="0"
              placeholderMax="10"
              onChangeRange={(minAr, maxAr) => onChange({ minAr, maxAr })}
            />
            <DebouncedRangeInput
              label={query.mode === 3 ? 'Keys / CS (4K–9K)' : 'CS (Circle Size)'}
              minVal={query.minCs}
              maxVal={query.maxCs}
              minBound={0}
              maxBound={10}
              step="0.5"
              placeholderMin={query.mode === 3 ? '4' : '0'}
              placeholderMax={query.mode === 3 ? '7' : '10'}
              onChangeRange={(minCs, maxCs) => onChange({ minCs, maxCs })}
            />
            <DebouncedRangeInput
              label="OD (Accuracy)"
              minVal={query.minOd}
              maxVal={query.maxOd}
              minBound={0}
              maxBound={10}
              step="0.5"
              placeholderMin="0"
              placeholderMax="10"
              onChangeRange={(minOd, maxOd) => onChange({ minOd, maxOd })}
            />
            <DebouncedRangeInput
              label="HP (Drain)"
              minVal={query.minHp}
              maxVal={query.maxHp}
              minBound={0}
              maxBound={10}
              step="0.5"
              placeholderMin="0"
              placeholderMax="10"
              onChangeRange={(minHp, maxHp) => onChange({ minHp, maxHp })}
            />

            <div className="flex flex-col gap-1">
              <DebouncedRangeInput
                label={t.lengthSec}
                minVal={query.minLength}
                maxVal={query.maxLength}
                minBound={0}
                maxBound={3600}
                step="15"
                placeholderMin="30s"
                placeholderMax="300s"
                onChangeRange={(minLength, maxLength) => onChange({ minLength, maxLength })}
              />
              <div className="flex items-center gap-1 mt-0.5">
                {lengthPresets.map((p) => {
                  const active = (query.minLength ?? null) === p.min && (query.maxLength ?? null) === p.max;
                  return (
                    <button
                      key={p.label}
                      type="button"
                      onClick={() =>
                        onChange(active ? { minLength: null, maxLength: null } : { minLength: p.min, maxLength: p.max })
                      }
                      className={`flex-1 py-0.5 rounded text-[10px] font-semibold border transition-colors ${
                        active
                          ? 'bg-osu-accentDim text-osu-accent border-osu-accent/50'
                          : 'bg-black/25 text-white/55 border-white/10 hover:text-white'
                      }`}
                    >
                      {p.label}
                    </button>
                  );
                })}
              </div>
            </div>

            <div className="flex flex-col gap-1">
              <span className="text-[11px] font-semibold text-white/65">{t.genre}</span>
              <select
                value={query.genreId ?? 0}
                onChange={(e) => {
                  const n = Number(e.target.value);
                  onChange({ genreId: n > 0 ? n : null });
                }}
                className="bg-osu-bg/90 text-xs text-white px-2.5 py-1.5 rounded-lg border border-osu-border/80 focus:border-osu-accent outline-none cursor-pointer"
              >
                {OSU_GENRES.map((g) => (
                  <option key={g.id} value={g.id} className="bg-[#1b141a] text-white">
                    {g.id === 0 ? t.any : g.label}
                  </option>
                ))}
              </select>
            </div>

            <div className="flex flex-col gap-1">
              <span className="text-[11px] font-semibold text-white/65">{t.language}</span>
              <select
                value={query.languageId ?? 0}
                onChange={(e) => {
                  const n = Number(e.target.value);
                  onChange({ languageId: n > 0 ? n : null });
                }}
                className="bg-osu-bg/90 text-xs text-white px-2.5 py-1.5 rounded-lg border border-osu-border/80 focus:border-osu-accent outline-none cursor-pointer"
              >
                {OSU_LANGUAGES.map((l) => (
                  <option key={l.id} value={l.id} className="bg-[#1b141a] text-white">
                    {l.id === 0 ? t.any : l.label}
                  </option>
                ))}
              </select>
            </div>
          </div>
        </div>
      </div>
    </section>
  );
};
