import React, { useEffect, useState } from 'react';
import { Disc3, ExternalLink, Search, Trophy } from 'lucide-react';
import type { BeatmapsetItem, HostStatus } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { hostBridge } from '../services/hostBridge';
import { CountryRankingPanel } from './CountryRankingPanel';
import { ModeIcon } from './ModeIcon';

interface CountryRankingViewProps {
  lang: LangCode;
  status: HostStatus;
  username?: string;
  defaultCountryCode?: string;
  onInspectBeatmap: (item: BeatmapsetItem) => void;
}

function modeIntToString(modeInt?: number): string {
  switch (modeInt) {
    case 1:
      return 'taiko';
    case 2:
      return 'fruits';
    case 3:
      return 'mania';
    default:
      return 'osu';
  }
}

function parseBeatmapInput(raw: string): { beatmapId?: number; beatmapsetId?: number; mode?: string } {
  const text = raw.trim();
  if (!text) return {};

  // Match full URL e.g. https://osu.ppy.sh/beatmapsets/527220#mania/1118574
  const fullHash = text.match(/beatmapsets\/(\d+)#(osu|taiko|fruits|mania)\/(\d+)/i);
  if (fullHash) {
    return {
      beatmapsetId: Number(fullHash[1]),
      mode: fullHash[2].toLowerCase(),
      beatmapId: Number(fullHash[3]),
    };
  }

  // Match /beatmaps/1118574 or /b/1118574
  const bmOnly = text.match(/(?:beatmaps|b)\/(\d+)/i);
  if (bmOnly) {
    return { beatmapId: Number(bmOnly[1]) };
  }

  // Match /beatmapsets/527220 or /s/527220
  const setOnly = text.match(/(?:beatmapsets|s)\/(\d+)/i);
  if (setOnly) {
    return { beatmapsetId: Number(setOnly[1]) };
  }

  // Pure numeric beatmap ID
  if (/^\d{4,10}$/.test(text)) {
    return { beatmapId: Number(text) };
  }

  return {};
}

export const CountryRankingView: React.FC<CountryRankingViewProps> = ({
  lang,
  status,
  username,
  defaultCountryCode,
  onInspectBeatmap,
}) => {
  const t = TRANSLATIONS[lang];
  const [manualInput, setManualInput] = useState('');
  const [manualBeatmapId, setManualBeatmapId] = useState<number>(0);
  const [manualBeatmapsetId, setManualBeatmapsetId] = useState<number>(0);
  const [manualMode, setManualMode] = useState<string>('osu');
  const [manualTitle, setManualTitle] = useState<string>('');
  const [manualArtist, setManualArtist] = useState<string>('');
  const [manualVersion, setManualVersion] = useState<string>('');
  const [lookupBusy, setLookupBusy] = useState(false);

  const liveBmId = status.currentBeatmapId ?? 0;
  const liveSetId = status.currentBeatmapsetId ?? 0;
  const liveModeInt = status.currentBeatmapModeInt ?? 0;
  const liveMode = modeIntToString(liveModeInt);

  // Auto-follow live osu! beatmap whenever user switches map in osu! Song Select
  useEffect(() => {
    if (liveBmId > 0) {
      setManualBeatmapId(0);
    }
  }, [liveBmId]);

  const activeBeatmapId = manualBeatmapId > 0 ? manualBeatmapId : liveBmId;
  const activeBeatmapsetId = manualBeatmapId > 0 ? manualBeatmapsetId : liveSetId;
  const activeChecksum = manualBeatmapId > 0 ? '' : status.currentBeatmapChecksum || '';
  const activeMode = manualBeatmapId > 0 ? manualMode : liveMode;
  const activeTitle = manualBeatmapId > 0 ? manualTitle : status.currentBeatmapTitle || '';
  const activeArtist = manualBeatmapId > 0 ? manualArtist : status.currentBeatmapArtist || '';
  const activeVersion = manualBeatmapId > 0 ? manualVersion : status.currentBeatmapVersion || '';

  const effectiveCountry =
    defaultCountryCode || status.detectedCountryCode || 'VN';

  const handleManualLookup = async (e: React.FormEvent) => {
    e.preventDefault();
    const parsed = parseBeatmapInput(manualInput);
    if (!parsed.beatmapId && !parsed.beatmapsetId) return;

    setLookupBusy(true);
    try {
      const resolved = await hostBridge.lookupBeatmap(parsed.beatmapsetId, parsed.beatmapId);
      if (resolved && resolved.beatmaps.length > 0) {
        const diff =
          (parsed.beatmapId
            ? resolved.beatmaps.find((d) => d.id === parsed.beatmapId)
            : undefined) ?? resolved.beatmaps[resolved.beatmaps.length - 1];
        setManualBeatmapId(diff.id);
        setManualBeatmapsetId(resolved.id);
        setManualMode(parsed.mode || modeIntToString(diff.modeInt));
        setManualTitle(resolved.title);
        setManualArtist(resolved.artist);
        setManualVersion(diff.version);
      } else if (parsed.beatmapId) {
        setManualBeatmapId(parsed.beatmapId);
        setManualBeatmapsetId(parsed.beatmapsetId ?? 0);
        setManualMode(parsed.mode || 'osu');
        setManualTitle(`Beatmap #${parsed.beatmapId}`);
        setManualArtist('');
        setManualVersion('');
      }
    } finally {
      setLookupBusy(false);
    }
  };

  const handleOpenDetailModal = async () => {
    if (activeBeatmapsetId <= 0 && activeBeatmapId <= 0) return;
    const found = await hostBridge.lookupBeatmap(
      activeBeatmapsetId > 0 ? activeBeatmapsetId : undefined,
      activeBeatmapId > 0 ? activeBeatmapId : undefined
    );
    if (found) onInspectBeatmap(found);
  };

  return (
    <div className="max-w-5xl mx-auto space-y-4">
      {/* Quick Manual Lookup Bar + Active Map Header */}
      <div className="rounded-2xl bg-osu-surface/85 border border-white/12 p-4 space-y-3">
        <form onSubmit={handleManualLookup} className="flex flex-wrap items-center gap-2">
          <div className="relative flex-1 min-w-[240px]">
            <Search className="w-3.5 h-3.5 text-white/45 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={manualInput}
              onChange={(e) => setManualInput(e.target.value)}
              placeholder={t.crManualPlaceholder}
              className="w-full h-9 bg-black/40 text-xs text-white placeholder-white/40 pl-9 pr-3 rounded-xl border border-white/12 focus:border-osu-accent outline-none select-text"
            />
          </div>
          <button
            type="submit"
            disabled={lookupBusy || !manualInput.trim()}
            className="h-9 px-4 rounded-xl bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep font-extrabold text-xs disabled:opacity-50 transition-all"
          >
            {t.crLookupBtn}
          </button>
          {manualBeatmapId > 0 && liveBmId > 0 && (
            <button
              type="button"
              onClick={() => {
                setManualBeatmapId(0);
                setManualInput('');
              }}
              className="h-9 px-3 rounded-xl bg-white/10 hover:bg-white/15 text-white text-xs font-bold border border-white/15"
            >
              {t.crCurrentMapTitle}
            </button>
          )}
        </form>

        {activeBeatmapId > 0 ? (
          <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
            <div className="flex items-center gap-3 min-w-0">
              {activeBeatmapsetId > 0 ? (
                <img
                  src={`https://assets.ppy.sh/beatmaps/${activeBeatmapsetId}/covers/list.jpg`}
                  alt={activeTitle}
                  className="w-14 h-14 rounded-xl object-cover border border-white/15 shrink-0"
                />
              ) : (
                <div className="w-14 h-14 rounded-xl bg-osu-accentDim border border-osu-accent/40 flex items-center justify-center shrink-0">
                  <Disc3 className="w-6 h-6 text-osu-accent" />
                </div>
              )}

              <div className="min-w-0">
                <div className="flex items-center gap-1.5 text-[10.5px] font-bold text-osu-accent uppercase tracking-wider">
                  <ModeIcon
                    mode={
                      activeMode === 'taiko'
                        ? 1
                        : activeMode === 'fruits'
                          ? 2
                          : activeMode === 'mania'
                            ? 3
                            : 0
                    }
                    className="w-3.5 h-3.5"
                  />
                  <span>{manualBeatmapId > 0 ? t.crTitle : t.crCurrentMapTitle}</span>
                  <span className="text-white/40">· #{activeBeatmapId}</span>
                </div>
                <h2 className="text-base font-black text-white truncate">
                  {activeTitle || `Beatmap #${activeBeatmapId}`}
                </h2>
                <p className="text-xs text-white/65 truncate">
                  {activeArtist}
                  {activeVersion ? (
                    <span className="ml-1.5 text-amber-200 font-bold">[{activeVersion}]</span>
                  ) : null}
                </p>
              </div>
            </div>

            <div className="flex items-center gap-2 shrink-0">
              <button
                type="button"
                onClick={handleOpenDetailModal}
                className="px-3 py-1.5 rounded-lg bg-osu-bg/85 hover:bg-osu-cardHover border border-white/12 text-xs font-bold text-white"
              >
                {t.crInspectMap}
              </button>
              <button
                type="button"
                onClick={() =>
                  hostBridge.openExternalUrl(
                    activeBeatmapsetId > 0
                      ? `https://osu.ppy.sh/beatmapsets/${activeBeatmapsetId}#${activeMode}/${activeBeatmapId}`
                      : `https://osu.ppy.sh/beatmaps/${activeBeatmapId}`
                  )
                }
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-black/40 hover:bg-black/65 border border-white/12 text-xs font-semibold text-white/85"
              >
                <ExternalLink className="w-3.5 h-3.5" />
                <span>osu.ppy.sh</span>
              </button>
            </div>
          </div>
        ) : (
          <div className="py-8 text-center space-y-2">
            <Trophy className="w-9 h-9 text-amber-300/75 mx-auto" />
            <p className="text-sm font-bold text-white/85">{t.crTitle}</p>
            <p className="text-xs text-white/55 max-w-md mx-auto">{t.crWaitingOsuMap}</p>
          </div>
        )}
      </div>

      {activeBeatmapId > 0 && (
        <CountryRankingPanel
          lang={lang}
          beatmapId={activeBeatmapId}
          beatmapsetId={activeBeatmapsetId}
          beatmapChecksum={activeChecksum}
          mode={activeMode}
          defaultCountryCode={effectiveCountry}
          defaultClassicOnly={status.edition !== 'lazer'}
          username={username}
        />
      )}
    </div>
  );
};
