import React from 'react';
import {
  Activity,
  Clock,
  Disc3,
  Download,
  FolderCheck,
  Gamepad2,
  Loader2,
  Search,
  Settings,
  Sparkles,
  Trophy,
  User,
  X,
} from 'lucide-react';
import type { HostStatus } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { hostBridge } from '../services/hostBridge';

interface HeaderBarProps {
  lang: LangCode;
  activeTab: 'beatmaps' | 'recommend' | 'countryRank' | 'profile';
  onTabChange: (tab: 'beatmaps' | 'recommend' | 'countryRank' | 'profile') => void;
  profileLabel?: string;
  status: HostStatus;
  hotkey: string;
  searchInput: string;
  onSearchChange: (value: string) => void;
  onSearchSubmit: () => void;
  searchInputRef: React.RefObject<HTMLInputElement>;
  activeDownloadCount: number;
  waitingImportCount: number;
  onToggleQueue: () => void;
  onOpenSettings: () => void;
  onClose: () => void;
}

export const HeaderBar: React.FC<HeaderBarProps> = ({
  lang,
  activeTab,
  onTabChange,
  profileLabel,
  status,
  hotkey,
  searchInput,
  onSearchChange,
  onSearchSubmit,
  searchInputRef,
  activeDownloadCount,
  waitingImportCount,
  onToggleQueue,
  onOpenSettings,
  onClose,
}) => {
  const t = TRANSLATIONS[lang];

  const handleHeaderMouseDown = (e: React.MouseEvent<HTMLDivElement>) => {
    if (!status.standaloneMode) return;
    if ((e.target as HTMLElement).closest('button, input, a, [role="tablist"]')) return;
    if (e.button === 0) {
      hostBridge.dragWindow();
    }
  };

  const renderStatusPill = () => {
    if (status.osuRunning && status.osuPlayingMap) {
      return (
        <span
          title={status.currentPlayingTitle || t.playingMapStatus}
          className="hidden md:inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-semibold bg-amber-500/15 text-amber-300 border border-amber-400/35 max-w-[190px]"
        >
          <Clock className="w-3 h-3 shrink-0" />
          <span className="truncate">{status.currentPlayingTitle || t.playingMapStatus}</span>
        </span>
      );
    }

    if (status.osuRunning && status.telemetryConnected) {
      return (
        <span
          title={`${t.attachedToOsu} · ${status.telemetrySource || 'tosu'}`}
          className="hidden sm:inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-semibold bg-emerald-500/15 text-emerald-300 border border-emerald-400/35"
        >
          <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse-glow" />
          <span>osu! Live</span>
          <span className="inline-flex items-center gap-0.5 px-1 rounded bg-emerald-400/20 text-[9.5px] font-extrabold text-emerald-200">
            <Activity className="w-2.5 h-2.5" />
            PP
          </span>
        </span>
      );
    }

    if (status.osuRunning) {
      return (
        <span className="hidden sm:inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-semibold bg-emerald-500/12 text-emerald-300 border border-emerald-400/30">
          <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse-glow" />
          <span>{t.attachedToOsu}</span>
        </span>
      );
    }

    return (
      <span
        title={t.standaloneHint}
        className="hidden sm:inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-medium bg-white/5 text-white/60 border border-white/10"
      >
        <Gamepad2 className="w-3 h-3 text-white/50" />
        <span>{t.standaloneStatus}</span>
      </span>
    );
  };

  return (
    <header
      onMouseDown={handleHeaderMouseDown}
      className={`relative z-20 shrink-0 border-b border-white/10 bg-osu-surface/85 backdrop-blur-xl px-3.5 py-2.5 shadow-[inset_0_1px_0_rgba(255,255,255,0.06)] ${
        status.standaloneMode ? 'cursor-move' : ''
      }`}
    >
      <div className="flex items-center justify-between gap-2.5">
        {/* Left: Compact Brand + Capsule Nav Tabs */}
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="flex items-center gap-2 shrink-0">
            <div className="w-8 h-8 rounded-full bg-osu-accent flex items-center justify-center shadow-osu-glow ring-2 ring-white/80">
              <Download className="w-4 h-4 text-osu-bgDeep stroke-[2.8]" />
            </div>
            <span className="hidden xl:inline font-extrabold text-sm tracking-tight text-white">
              {t.appName}
            </span>
            {status.edition === 'lazer' && (
              <span className="px-1.5 py-0.5 rounded-md bg-osu-accentDim border border-osu-accent/60 text-osu-accent text-[9.5px] font-black tracking-wider uppercase">
                LAZER
              </span>
            )}
          </div>

          <nav
            role="tablist"
            className="flex items-center gap-0.5 bg-black/35 p-0.5 rounded-full border border-white/10 shadow-inner shrink-0"
          >
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === 'beatmaps'}
              onClick={() => onTabChange('beatmaps')}
              className={`flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-bold transition-all duration-150 ${
                activeTab === 'beatmaps'
                  ? 'bg-osu-accent text-osu-bgDeep shadow-[0_0_14px_hsla(var(--osu-hue),86%,65%,0.38)]'
                  : 'text-white/70 hover:text-white hover:bg-white/5'
              }`}
            >
              <Disc3 className="w-3.5 h-3.5" />
              <span>{t.navBeatmaps}</span>
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === 'recommend'}
              onClick={() => onTabChange('recommend')}
              className={`flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-bold transition-all duration-150 ${
                activeTab === 'recommend'
                  ? 'bg-osu-accent text-osu-bgDeep shadow-[0_0_14px_hsla(var(--osu-hue),86%,65%,0.38)]'
                  : 'text-white/70 hover:text-white hover:bg-white/5'
              }`}
            >
              <Sparkles className="w-3.5 h-3.5" />
              <span>{t.navRecommend}</span>
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === 'countryRank'}
              onClick={() => onTabChange('countryRank')}
              className={`flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-bold transition-all duration-150 ${
                activeTab === 'countryRank'
                  ? 'bg-osu-accent text-osu-bgDeep shadow-[0_0_14px_hsla(var(--osu-hue),86%,65%,0.38)]'
                  : 'text-white/70 hover:text-white hover:bg-white/5'
              }`}
            >
              <Trophy className="w-3.5 h-3.5" />
              <span>{t.navCountryRank}</span>
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === 'profile'}
              onClick={() => onTabChange('profile')}
              className={`flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-bold transition-all duration-150 ${
                activeTab === 'profile'
                  ? 'bg-osu-accent text-osu-bgDeep shadow-[0_0_14px_hsla(var(--osu-hue),86%,65%,0.38)]'
                  : 'text-white/70 hover:text-white hover:bg-white/5'
              }`}
            >
              <User className="w-3.5 h-3.5" />
              <span className="max-w-[115px] truncate">{profileLabel || t.navProfile}</span>
            </button>
          </nav>

          {renderStatusPill()}
        </div>

        {/* Center: Search Pill with / Keycap Hint */}
        {activeTab === 'beatmaps' ? (
          <form
            onSubmit={(e) => {
              e.preventDefault();
              onSearchSubmit();
            }}
            className="flex-1 max-w-lg"
          >
            <div className="relative group">
              <Search className="w-3.5 h-3.5 text-white/45 group-focus-within:text-osu-accent absolute left-3 top-1/2 -translate-y-1/2 transition-colors pointer-events-none" />
              <input
                ref={searchInputRef}
                type="text"
                aria-label={t.searchPlaceholder}
                value={searchInput}
                onChange={(e) => onSearchChange(e.target.value)}
                placeholder={t.searchPlaceholder}
                className="w-full h-8 bg-black/35 text-[13px] text-white placeholder-white/40 pl-9 pr-9 rounded-full border border-white/12 focus:border-osu-accent focus:shadow-[0_0_0_3px_hsla(var(--osu-hue),85%,64%,0.18)] outline-none transition-all select-text"
              />
              {searchInput ? (
                <button
                  type="button"
                  onClick={() => onSearchChange('')}
                  className="absolute right-2 top-1/2 -translate-y-1/2 p-1 rounded-full text-white/50 hover:text-white hover:bg-white/10 transition-colors"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              ) : (
                <kbd className="hidden sm:inline-flex items-center px-1.5 py-0.5 text-[10px] font-mono text-white/45 bg-white/5 border border-white/10 rounded absolute right-2.5 top-1/2 -translate-y-1/2 pointer-events-none">
                  /
                </kbd>
              )}
            </div>
          </form>
        ) : (
          <div className="flex-1 flex items-center justify-center">
            {status.currentPlayingTitle && (
              <span className="hidden lg:inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-[11px] bg-white/5 border border-white/10 text-white/75 max-w-md truncate">
                <Disc3 className="w-3.5 h-3.5 text-osu-accent animate-spin shrink-0" />
                <span className="truncate">{status.currentPlayingTitle}</span>
              </span>
            )}
          </div>
        )}

        {/* Right: Uniform 32px Action Controls */}
        <div className="flex items-center gap-1.5 shrink-0">
          {status.ownedBeatmapsetCount > 0 && (
            <div
              title={`${status.ownedBeatmapsetCount.toLocaleString()} ${t.mapsOwnedCount}${
                status.resolvedOsuDirectory ? ` · ${status.resolvedOsuDirectory}` : ''
              }`}
              className="hidden md:flex items-center gap-1.5 h-8 text-xs text-white/80 bg-black/30 border border-white/10 px-2.5 rounded-lg tabular-nums"
            >
              <FolderCheck className="w-3.5 h-3.5 text-emerald-400 shrink-0" />
              <span className="font-bold text-white">{status.ownedBeatmapsetCount.toLocaleString()}</span>
            </div>
          )}

          <button
            type="button"
            onClick={onToggleQueue}
            className={`h-8 flex items-center gap-1.5 px-2.5 rounded-lg text-xs font-semibold border transition-all ${
              activeDownloadCount > 0 || waitingImportCount > 0
                ? 'bg-osu-accentDim text-osu-accent border-osu-accent/50 hover:bg-osu-accent/25'
                : 'bg-black/30 text-white/85 border-white/10 hover:border-osu-accent/50 hover:text-white'
            }`}
          >
            {activeDownloadCount > 0 ? (
              <Loader2 className="w-3.5 h-3.5 animate-spin" />
            ) : (
              <Download className="w-3.5 h-3.5" />
            )}
            <span className="hidden sm:inline">{t.downloadsBtn}</span>
            {(activeDownloadCount > 0 || waitingImportCount > 0) && (
              <span className="h-4 min-w-[16px] px-1 leading-none flex items-center justify-center rounded-full text-[10px] font-bold tabular-nums bg-osu-accent text-osu-bgDeep">
                {activeDownloadCount + waitingImportCount}
              </span>
            )}
          </button>

          <button
            type="button"
            onClick={onOpenSettings}
            title={`${t.settingsBtn} (${hotkey})`}
            aria-label={t.settingsBtn}
            className="h-8 w-8 flex items-center justify-center rounded-lg bg-black/30 text-white/80 hover:text-white border border-white/10 hover:border-osu-accent/50 transition-all"
          >
            <Settings className="w-4 h-4" />
          </button>

          <button
            type="button"
            onClick={onClose}
            title={`${t.closeHint} · ${hotkey}`}
            aria-label={t.closeHint}
            className="h-8 w-8 flex items-center justify-center rounded-lg bg-black/30 text-white/75 hover:text-white hover:bg-rose-500/25 border border-white/10 hover:border-rose-400/50 transition-all"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
      </div>

      {status.hotkeyError && (
        <div className="mt-2 text-[11px] text-amber-300 bg-amber-500/15 border border-amber-400/30 rounded-lg px-3 py-1">
          ⚠ {status.hotkeyError}
        </div>
      )}
    </header>
  );
};
