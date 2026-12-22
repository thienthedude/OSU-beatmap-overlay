import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AlertTriangle, Loader2, RefreshCw, Sparkles } from 'lucide-react';
import type {
  AppSettings,
  BeatmapSearchQuery,
  BeatmapsetItem,
  DownloadTaskItem,
  HostStatus,
  ProfileBundle,
  RecommendationResult,
  SessionPlayItem,
  SessionSummary,
} from './types/api';
import { TRANSLATIONS } from './i18n/translations';
import { hostBridge } from './services/hostBridge';
import { useAudioPreview } from './hooks/useAudioPreview';
import { HeaderBar } from './components/HeaderBar';
import { FilterBar } from './components/FilterBar';
import { BeatmapCard } from './components/BeatmapCard';
import { BeatmapDetailModal } from './components/BeatmapDetailModal';
import { DownloadQueueDrawer } from './components/DownloadQueueDrawer';
import { SettingsModal } from './components/SettingsModal';
import { AudioPreviewBar } from './components/AudioPreviewBar';
import { ProfileView } from './components/ProfileView';
import { RecommenderView } from './components/RecommenderView';
import { CountryRankingView } from './components/CountryRankingView';

const DEFAULT_SETTINGS: AppSettings = {
  language: 'vi',
  accentHue: 333,
  hotkey: 'Alt+D',
  showFloatingHandle: true,
  floatingHandleSide: 'right',
  importMode: 'InstantSmart',
  defaultNoVideo: true,
  preferredMirror: 'auto',
  maxConcurrentDownloads: 3,
  clipboardMode: 'Toast',
  osuDirectory: '',
  lazerExecutablePath: '',
  startWithWindows: false,
  audioVolume: 0.45,
  showNsfwByDefault: false,
  osuUsername: '',
  profileMode: 'auto',
  liveHudEnabled: true,
  liveHudToggleHotkey: 'Alt+H',
  liveHudShowPp: true,
  liveHudShowHits: true,
  liveHudShowTitle: true,
  liveHudShowStrainGraph: true,
  liveHudShowHitError: true,
  liveHudShowInMenu: false,
  liveHudPosition: 'BottomRight',
  liveHudCustomXRatio: 0.78,
  liveHudCustomYRatio: 0.82,
  liveHudMonitor: 'OsuMonitor',
  liveHudOpacity: 0.9,
  telemetryEndpoint: 'http://127.0.0.1:24050',
  autoManageTosu: true,
  tosuExecutablePath: '',
  tosuIngameOverlayEnabled: false,
  multiplayerMode: 'Toast',
  dailyPpGoal: 25,
};

const DEFAULT_STATUS: HostStatus = {
  osuRunning: false,
  osuPlayingMap: false,
  standaloneMode: true,
  resolvedOsuDirectory: '',
  ownedBeatmapsetCount: 0,
  pendingImportCount: 0,
  hotkeyError: '',
  telemetryConnected: false,
  telemetrySource: '',
  tosuManagedByApp: false,
  tosuRunning: false,
  resolvedTosuPath: '',
  tosuError: '',
  osuExclusiveFullscreen: false,
  monitorCount: 1,
  tosuIngameOverlayActive: false,
  tosuIngameOverlayUrl: '',
};

const createInitialQuery = (includeNsfw = false): BeatmapSearchQuery => ({
  query: '',
  mode: null,
  status: 'leaderboard',
  sort: 'ranked_desc',
  offset: 0,
  limit: 24,
  includeNsfw,
  hideOwned: false,
});

export const App: React.FC = () => {
  const [settings, setSettings] = useState<AppSettings>(DEFAULT_SETTINGS);
  const [status, setStatus] = useState<HostStatus>(DEFAULT_STATUS);
  const [ownedIds, setOwnedIds] = useState<Set<number>>(() => new Set());
  const [downloads, setDownloads] = useState<DownloadTaskItem[]>([]);

  const [searchInput, setSearchInput] = useState('');
  const [query, setQuery] = useState<BeatmapSearchQuery>(() => createInitialQuery(false));
  const [items, setItems] = useState<BeatmapsetItem[]>([]);
  const [hasMore, setHasMore] = useState(false);
  const [nextOffset, setNextOffset] = useState(0);
  const [mirrorUsed, setMirrorUsed] = useState('');
  const [directMatch, setDirectMatch] = useState(false);
  const [loading, setLoading] = useState(false);
  const [loadingMore, setLoadingMore] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);

  const [inspectItem, setInspectItem] = useState<BeatmapsetItem | null>(null);
  const [queueOpen, setQueueOpen] = useState(false);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [ready, setReady] = useState(false);

  const [activeTab, setActiveTab] = useState<'beatmaps' | 'recommend' | 'countryRank' | 'profile'>('beatmaps');
  const [profileBundle, setProfileBundle] = useState<ProfileBundle | null>(null);
  const [profileLoading, setProfileLoading] = useState(false);
  const [profileMode, setProfileMode] = useState<string>('');
  const [detectedUsername, setDetectedUsername] = useState<string>('');
  const [sessionSummary, setSessionSummary] = useState<SessionSummary | null>(null);

  const [recResult, setRecResult] = useState<RecommendationResult | null>(null);
  const [recLoading, setRecLoading] = useState(false);
  const [recPreset, setRecPreset] = useState<'farm' | 'push' | 'warmup'>('farm');
  const [recMode, setRecMode] = useState<string>('auto');
  const [recKeyFilter, setRecKeyFilter] = useState<number | null>(null);
  const [recManualStars, setRecManualStars] = useState<number | null>(null);

  const searchInputRef = useRef<HTMLInputElement>(null);
  const volumeSaveTimerRef = useRef<number | null>(null);
  const settingsRef = useRef(settings);
  settingsRef.current = settings;

  const commitVolumeToSettings = useCallback((vol: number) => {
    if (volumeSaveTimerRef.current) window.clearTimeout(volumeSaveTimerRef.current);
    volumeSaveTimerRef.current = window.setTimeout(() => {
      const next = { ...settingsRef.current, audioVolume: vol };
      setSettings(next);
      hostBridge.updateSettings(next).catch(() => {});
    }, 500);
  }, []);

  const audio = useAudioPreview(settings.audioVolume, commitVolumeToSettings);
  const t = TRANSLATIONS[settings.language];

  // Sync dynamic CSS Hue variable
  useEffect(() => {
    document.documentElement.style.setProperty('--osu-hue', String(settings.accentHue));
  }, [settings.accentHue]);

  // Bootstrap from C# host & subscribe to real-time events
  useEffect(() => {
    let mounted = true;
    hostBridge
      .getInitState()
      .then((init) => {
        if (!mounted || !init) return;
        setSettings(init.settings);
        setStatus(init.status);
        setDownloads(init.downloads ?? []);
        setOwnedIds(new Set(init.ownedIds ?? []));
        setQuery(createInitialQuery(init.settings.showNsfwByDefault));
        if (init.detectedUsername) setDetectedUsername(init.detectedUsername);
        if (init.sessionSummary) setSessionSummary(init.sessionSummary);
        if (init.sessionPlays) {
          setProfileBundle((prev) =>
            prev
              ? { ...prev, sessionPlays: init.sessionPlays ?? [] }
              : {
                  profile: null,
                  recentScores: [],
                  bestScores: [],
                  localRecentPlays: [],
                  sessionPlays: init.sessionPlays ?? [],
                  detectedUsername: init.detectedUsername ?? '',
                }
          );
        }
        setReady(true);
      })
      .catch(() => {
        if (mounted) setReady(true);
      });

    const offDownloads = hostBridge.on<DownloadTaskItem[]>('downloads:updated', (list) => {
      setDownloads(list ?? []);
    });

    const offStatus = hostBridge.on<HostStatus>('status:updated', (next) => {
      if (next) setStatus(next);
    });

    const offLibrary = hostBridge.on<{ ownedIds: number[] }>('library:updated', (payload) => {
      if (payload?.ownedIds) setOwnedIds(new Set(payload.ownedIds));
    });

    const offSettings = hostBridge.on<AppSettings>('settings:updated', (next) => {
      if (next) setSettings(next);
    });

    const offOpened = hostBridge.on<{ inspectBeatmap?: BeatmapsetItem | null }>('overlay:opened', (payload) => {
      if (payload?.inspectBeatmap) {
        setInspectItem(payload.inspectBeatmap);
      } else {
        window.setTimeout(() => searchInputRef.current?.focus(), 60);
      }
    });

    const offClosed = hostBridge.on('overlay:closed', () => {
      audio.stop();
    });

    const offSessionPlays = hostBridge.on<SessionPlayItem[]>('session:playsUpdated', (plays) => {
      setProfileBundle((prev) =>
        prev
          ? { ...prev, sessionPlays: plays ?? [] }
          : {
              profile: null,
              recentScores: [],
              bestScores: [],
              localRecentPlays: [],
              sessionPlays: plays ?? [],
              detectedUsername: '',
            }
      );
    });

    const offSessionSummary = hostBridge.on<SessionSummary>('session:summaryUpdated', (summary) => {
      if (summary) setSessionSummary(summary);
    });

    return () => {
      mounted = false;
      offDownloads();
      offStatus();
      offLibrary();
      offSettings();
      offOpened();
      offClosed();
      offSessionPlays();
      offSessionSummary();
    };
  }, [audio.stop]);

  // Global keyboard shortcuts inside overlay (Esc to close, '/' or Ctrl+F to focus search)
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.key === '/' || (e.ctrlKey && e.key.toLowerCase() === 'f')) && activeTab === 'beatmaps' && !settingsOpen && !inspectItem) {
        const tag = (e.target as HTMLElement | null)?.tagName;
        if (e.key === '/' && (tag === 'INPUT' || tag === 'TEXTAREA')) return;
        e.preventDefault();
        searchInputRef.current?.focus();
        searchInputRef.current?.select();
        return;
      }

      if (e.key !== 'Escape') return;
      if (settingsOpen) {
        setSettingsOpen(false);
        return;
      }
      if (inspectItem) {
        setInspectItem(null);
        return;
      }
      if (queueOpen) {
        setQueueOpen(false);
        return;
      }
      audio.stop();
      hostBridge.closeOverlay();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [activeTab, settingsOpen, inspectItem, queueOpen, audio.stop]);

  // Debounce search text -> query.query
  useEffect(() => {
    if (!ready) return;
    const timer = window.setTimeout(() => {
      setQuery((prev) => (prev.query === searchInput ? prev : { ...prev, query: searchInput, offset: 0 }));
    }, 320);
    return () => window.clearTimeout(timer);
  }, [searchInput, ready]);

  // Execute search whenever query changes
  const runSearch = useCallback(async (q: BeatmapSearchQuery, append: boolean) => {
    if (append) {
      setLoadingMore(true);
    } else {
      setLoading(true);
      setSearchError(null);
    }

    try {
      const res = await hostBridge.searchBeatmaps(q);
      if (res.error) {
        setSearchError(res.error);
        if (!append) setItems([]);
        setHasMore(false);
      } else {
        setSearchError(null);
        setItems((prev) => {
          if (!append) return res.items;
          const seen = new Set(prev.map((x) => x.id));
          return [...prev, ...res.items.filter((x) => !seen.has(x.id))];
        });
        setHasMore(res.hasMore);
        setNextOffset(res.nextOffset);
        setMirrorUsed(res.mirrorUsed);
        setDirectMatch(res.directMatch);
      }
    } catch (err) {
      if (err instanceof Error && err.message === 'cancelled') return;
      setSearchError(err instanceof Error ? err.message : 'Search failed');
    } finally {
      setLoading(false);
      setLoadingMore(false);
    }
  }, []);

  useEffect(() => {
    if (!ready) return;
    runSearch(query, false);
  }, [query, ready, runSearch]);

  const handleFilterChange = (patch: Partial<BeatmapSearchQuery>) => {
    setQuery((prev) => ({ ...prev, ...patch, offset: 0 }));
  };

  const handleResetAdvanced = () => {
    setQuery((prev) => ({
      ...prev,
      offset: 0,
      minStars: null,
      maxStars: null,
      minBpm: null,
      maxBpm: null,
      minAr: null,
      maxAr: null,
      minCs: null,
      maxCs: null,
      minOd: null,
      maxOd: null,
      minHp: null,
      maxHp: null,
      minLength: null,
      maxLength: null,
      genreId: null,
      languageId: null,
    }));
  };

  const handleLoadMore = () => {
    if (loading || loadingMore || !hasMore) return;
    runSearch({ ...query, offset: nextOffset }, true);
  };

  const handleDownload = useCallback((item: BeatmapsetItem, noVideo: boolean) => {
    hostBridge.enqueueDownload({
      beatmapsetId: item.id,
      title: item.title,
      artist: item.artist,
      creator: item.creator,
      coverUrl: item.covers?.list || `https://assets.ppy.sh/beatmaps/${item.id}/covers/list.jpg`,
      noVideo,
    });
  }, []);

  const handleSaveSettings = async (next: AppSettings) => {
    const res = await hostBridge.updateSettings(next);
    if (res?.settings) setSettings(res.settings);
    if (res?.status) setStatus(res.status);
  };

  const handleCloseOverlay = () => {
    audio.stop();
    hostBridge.closeOverlay();
  };

  const loadProfile = useCallback(async (username?: string, mode?: string) => {
    setProfileLoading(true);
    try {
      const targetUser = (username ?? settingsRef.current.osuUsername ?? '').trim();
      const targetMode = mode ?? (settingsRef.current.profileMode === 'auto' ? '' : settingsRef.current.profileMode);
      const res = await hostBridge.getProfile(targetUser, targetMode);
      if (res) {
        setProfileBundle(res);
        if (res.detectedUsername) setDetectedUsername(res.detectedUsername);
        if (res.profile?.mode) setProfileMode(res.profile.mode);
        else if (targetMode) setProfileMode(targetMode);
      }
    } finally {
      setProfileLoading(false);
    }
  }, []);

  const loadRecommendations = useCallback(
    async (
      presetVal: 'farm' | 'push' | 'warmup',
      modeVal: string,
      keyFilterVal: number | null,
      manualStarsVal: number | null
    ) => {
      setRecLoading(true);
      try {
        const res = await hostBridge.getRecommendations({
          username: profileBundle?.profile?.username || settingsRef.current.osuUsername || detectedUsername || '',
          mode: modeVal,
          preset: presetVal,
          keyCountFilter: keyFilterVal,
          manualStars: manualStarsVal,
          limit: 20,
        });
        if (res) {
          setRecResult(res);
          if (modeVal === 'auto' && res.dna?.mode) {
            setRecMode(res.dna.mode);
          }
        }
      } finally {
        setRecLoading(false);
      }
    },
    [detectedUsername, profileBundle?.profile?.username]
  );

  const handleTabChange = (tab: 'beatmaps' | 'recommend' | 'countryRank' | 'profile') => {
    setActiveTab(tab);
    if (tab === 'profile') {
      loadProfile(profileBundle?.profile?.username || settings.osuUsername || detectedUsername, profileMode);
      hostBridge.getSessionSummary().then((s) => {
        if (s) setSessionSummary(s);
      });
    } else if (tab === 'recommend') {
      if (!recResult) {
        loadRecommendations(recPreset, recMode, recKeyFilter, recManualStars);
      }
    }
  };

  const handleBatchDownload = (batchItems: BeatmapsetItem[]) => {
    if (batchItems.length === 0) return;
    hostBridge.enqueueBatchDownload(
      batchItems.map((b) => ({
        beatmapsetId: b.id,
        title: b.title,
        artist: b.artist,
        creator: b.creator,
        coverUrl: b.covers.list || b.covers.card,
        noVideo: settingsRef.current.defaultNoVideo,
      }))
    );
    setQueueOpen(true);
  };

  const handleResetSession = async () => {
    const next = await hostBridge.resetSession();
    if (next) setSessionSummary(next);
  };

  const handleUpdateDailyGoal = async (goal: number) => {
    const res = await hostBridge.setDailyPpGoal(goal);
    if (res?.settings) setSettings(res.settings);
    if (res?.sessionSummary) setSessionSummary(res.sessionSummary);
  };

  const handleSaveDefaultUsername = async (username: string, mode: string) => {
    const validMode = (['osu', 'taiko', 'fruits', 'mania'].includes(mode) ? mode : 'auto') as AppSettings['profileMode'];
    await handleSaveSettings({ ...settings, osuUsername: username, profileMode: validMode });
  };

  const handleInspectById = useCallback(async (beatmapsetId: number, beatmapId?: number) => {
    const found = await hostBridge.lookupBeatmap(beatmapsetId, beatmapId);
    if (found) setInspectItem(found);
  }, []);

  const handleQuickDownloadFromProfile = useCallback(
    (setId: number, title: string, artist: string, creator: string, coverUrl: string) => {
      hostBridge.enqueueDownload({
        beatmapsetId: setId,
        title,
        artist,
        creator,
        coverUrl,
        noVideo: settingsRef.current.defaultNoVideo,
      });
    },
    []
  );

  const handleSearchFromProfile = (queryText: string) => {
    setActiveTab('beatmaps');
    setSearchInput(queryText);
    setQuery((prev) => ({ ...prev, query: queryText, offset: 0 }));
  };

  // Map latest download task per beatmapsetId for card status badges
  const downloadBySetId = useMemo(() => {
    const map = new Map<number, DownloadTaskItem>();
    for (const task of downloads) {
      if (!map.has(task.beatmapsetId)) {
        map.set(task.beatmapsetId, task);
      }
    }
    return map;
  }, [downloads]);

  const activeDownloadCount = downloads.filter(
    (d) => d.status === 'Queued' || d.status === 'Downloading' || d.status === 'Importing'
  ).length;
  const waitingImportCount = downloads.filter((d) => d.status === 'WaitingForGameplayEnd').length;

  const isAttachedModal = !status.standaloneMode;

  return (
    <div
      onClick={() => {
        if (isAttachedModal) handleCloseOverlay();
      }}
      className={`w-full h-full flex items-center justify-center ${
        isAttachedModal ? 'bg-black/60 backdrop-blur-[2px] p-[4vh_4vw]' : 'bg-transparent p-0'
      }`}
    >
      {/* Main Modal / Window Container with osu!lazer Atmosphere */}
      <div
        onClick={(e) => e.stopPropagation()}
        className={`relative w-full h-full flex flex-col overflow-hidden bg-osu-bg/[0.96] text-white shadow-osu-shell border border-white/12 animate-osu-in ${
          isAttachedModal ? 'rounded-2xl max-w-[1460px] max-h-[930px]' : 'rounded-xl'
        }`}
      >
        {/* Dynamic --osu-hue ambient radial bloom + subtle osu!lazer drifting triangle texture */}
        <div
          aria-hidden="true"
          className="absolute inset-0 pointer-events-none z-0"
          style={{
            background:
              'radial-gradient(ellipse 75% 42% at 50% -10%, hsla(var(--osu-hue), 86%, 62%, 0.16), transparent 72%)',
          }}
        />
        <div aria-hidden="true" className="absolute inset-0 pointer-events-none z-0 osu-triangles-bg" />
        <HeaderBar
          lang={settings.language}
          activeTab={activeTab}
          onTabChange={handleTabChange}
          profileLabel={profileBundle?.profile?.username || settings.osuUsername || detectedUsername || undefined}
          status={status}
          hotkey={settings.hotkey}
          searchInput={searchInput}
          onSearchChange={setSearchInput}
          onSearchSubmit={() => setQuery((prev) => ({ ...prev, query: searchInput, offset: 0 }))}
          searchInputRef={searchInputRef}
          activeDownloadCount={activeDownloadCount}
          waitingImportCount={waitingImportCount}
          onToggleQueue={() => setQueueOpen((v) => !v)}
          onOpenSettings={() => setSettingsOpen(true)}
          onClose={handleCloseOverlay}
        />

        {activeTab === 'profile' ? (
          <ProfileView
            lang={settings.language}
            bundle={profileBundle}
            sessionSummary={sessionSummary}
            loading={profileLoading}
            savedUsername={settings.osuUsername}
            activeMode={profileMode}
            activePreviewSetId={audio.activeTrack?.id ?? null}
            isPlayingPreview={audio.isPlaying}
            ownedIds={ownedIds}
            defaultNoVideo={settings.defaultNoVideo}
            onLoadProfile={(u, m) => loadProfile(u, m)}
            onSaveDefaultUsername={handleSaveDefaultUsername}
            onResetSession={handleResetSession}
            onUpdateDailyGoal={handleUpdateDailyGoal}
            onTogglePreview={audio.toggleTrack}
            onInspectById={handleInspectById}
            onQuickDownload={handleQuickDownloadFromProfile}
            onSearchInBeatmaps={handleSearchFromProfile}
          />
        ) : activeTab === 'countryRank' ? (
          <main className="relative z-10 flex-1 overflow-y-auto px-4 py-4" style={{ scrollbarGutter: 'stable' }}>
            <CountryRankingView
              lang={settings.language}
              status={status}
              username={profileBundle?.profile?.username || settings.osuUsername || detectedUsername}
              defaultCountryCode={profileBundle?.profile?.countryCode || status.detectedCountryCode || 'VN'}
              onInspectBeatmap={setInspectItem}
            />
          </main>
        ) : activeTab === 'recommend' ? (
          <main className="relative z-10 flex-1 overflow-y-auto px-4 py-4" style={{ scrollbarGutter: 'stable' }}>
            <RecommenderView
              lang={settings.language}
              username={profileBundle?.profile?.username || settings.osuUsername || detectedUsername}
              defaultMode={settings.profileMode}
              ownedIds={ownedIds}
              downloads={downloads}
              defaultNoVideo={settings.defaultNoVideo}
              activePreviewSetId={audio.activeTrack?.id ?? null}
              isPlayingPreview={audio.isPlaying}
              result={recResult}
              loading={recLoading}
              preset={recPreset}
              mode={recMode}
              keyCountFilter={recKeyFilter}
              manualStars={recManualStars}
              onPresetChange={(p) => {
                setRecPreset(p);
                loadRecommendations(p, recMode, recKeyFilter, recManualStars);
              }}
              onModeChange={(m) => {
                setRecMode(m);
                const nextKey = m === 'mania' ? recKeyFilter : null;
                setRecKeyFilter(nextKey);
                loadRecommendations(recPreset, m, nextKey, recManualStars);
              }}
              onKeyCountChange={(k) => {
                setRecKeyFilter(k);
                loadRecommendations(recPreset, recMode, k, recManualStars);
              }}
              onManualStarsChange={(s) => {
                setRecManualStars(s);
                loadRecommendations(recPreset, recMode, recKeyFilter, s);
              }}
              onRefresh={() => loadRecommendations(recPreset, recMode, recKeyFilter, recManualStars)}
              onInspect={setInspectItem}
              onDownloadOne={handleDownload}
              onBatchDownload={handleBatchDownload}
              onTogglePreview={audio.toggleTrack}
            />
          </main>
        ) : (
          <>
            <FilterBar
              lang={settings.language}
              query={query}
              onChange={handleFilterChange}
              onResetAdvanced={handleResetAdvanced}
              mirrorUsed={mirrorUsed}
            />

            {/* Beatmapset Results Grid */}
            <main className="relative z-10 flex-1 overflow-y-auto px-4 py-4" style={{ scrollbarGutter: 'stable' }}>
              {directMatch && items.length > 0 && (
                <div className="mb-3 inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-semibold bg-osu-accentDim text-osu-accent border border-osu-accent/40">
                  <Sparkles className="w-3.5 h-3.5" />
                  <span>{t.directLookupBadge}</span>
                </div>
              )}

              {searchError && (
                <div className="mb-4 rounded-xl bg-rose-500/15 border border-rose-500/40 px-4 py-3 flex items-center justify-between gap-3">
                  <div className="flex items-center gap-2.5 text-xs text-rose-200 min-w-0">
                    <AlertTriangle className="w-4 h-4 text-rose-400 shrink-0" />
                    <span className="truncate">
                      {t.errorBanner}: {searchError}
                    </span>
                  </div>
                  <button
                    type="button"
                    onClick={() => runSearch(query, false)}
                    className="shrink-0 flex items-center gap-1 px-3 py-1.5 rounded-lg text-xs font-semibold bg-rose-500/25 hover:bg-rose-500/40 text-white"
                  >
                    <RefreshCw className="w-3.5 h-3.5" />
                    <span>{t.retrySearch}</span>
                  </button>
                </div>
              )}

              {loading ? (
                <div className="grid grid-cols-1 lg:grid-cols-2 gap-3">
                  {Array.from({ length: 10 }).map((_, idx) => (
                    <div
                      key={idx}
                      className="h-[120px] rounded-xl osu-shimmer border border-white/8"
                    />
                  ))}
                </div>
              ) : items.length === 0 ? (
                <div className="h-full min-h-[260px] flex flex-col items-center justify-center text-center px-6">
                  <p className="text-base font-bold text-white/80">{t.noResultsTitle}</p>
                  <p className="text-xs text-white/50 mt-1.5 max-w-md">{t.noResultsHint}</p>
                </div>
              ) : (
                <>
                  <div className="grid grid-cols-1 lg:grid-cols-2 gap-3">
                    {items.map((item) => (
                      <BeatmapCard
                        key={item.id}
                        lang={settings.language}
                        item={item}
                        activeModeFilter={query.mode}
                        isOwned={item.owned || ownedIds.has(item.id)}
                        defaultNoVideo={settings.defaultNoVideo}
                        isPlayingPreview={audio.activeTrack?.id === item.id && audio.isPlaying}
                        previewProgress={audio.activeTrack?.id === item.id ? audio.progress : 0}
                        downloadTask={downloadBySetId.get(item.id)}
                        onTogglePreview={audio.toggleTrack}
                        onInspect={setInspectItem}
                        onDownload={handleDownload}
                      />
                    ))}
                  </div>

                  {hasMore && (
                    <div className="mt-5 flex justify-center">
                      <button
                        type="button"
                        disabled={loadingMore}
                        onClick={handleLoadMore}
                        className="flex items-center gap-2 px-6 py-2.5 rounded-full text-xs font-bold bg-osu-card hover:bg-osu-accent hover:text-osu-bg border border-osu-border hover:border-osu-accent transition-all disabled:opacity-60"
                      >
                        {loadingMore && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
                        <span>{loadingMore ? t.loadingMore : t.loadMore}</span>
                      </button>
                    </div>
                  )}
                </>
              )}
            </main>
          </>
        )}

        {/* Floating Glass Audio Preview Dock */}
        <AudioPreviewBar lang={settings.language} audio={audio} onInspectTrack={setInspectItem} />
      </div>

      {/* Beatmapset Detail Inspector Modal */}
      {inspectItem && (
        <BeatmapDetailModal
          lang={settings.language}
          item={inspectItem}
          isOwned={inspectItem.owned || ownedIds.has(inspectItem.id)}
          isPlayingPreview={audio.activeTrack?.id === inspectItem.id && audio.isPlaying}
          username={profileBundle?.profile?.username || settings.osuUsername || detectedUsername}
          defaultCountryCode={profileBundle?.profile?.countryCode || status.detectedCountryCode || 'VN'}
          isLazerEdition={status.edition === 'lazer'}
          onTogglePreview={audio.toggleTrack}
          onDownload={handleDownload}
          onSearchTag={(tag) => setSearchInput(tag)}
          onClose={() => setInspectItem(null)}
        />
      )}

      {/* Download Queue Drawer */}
      <DownloadQueueDrawer
        lang={settings.language}
        open={queueOpen}
        downloads={downloads}
        onClose={() => setQueueOpen(false)}
      />

      {/* Settings Modal */}
      <SettingsModal
        open={settingsOpen}
        settings={settings}
        status={status}
        onSave={handleSaveSettings}
        onLibraryRefreshed={(ids, nextStatus, nextSettings) => {
          if (ids) setOwnedIds(new Set(ids));
          setStatus(nextStatus);
          if (nextSettings) setSettings(nextSettings);
        }}
        onClose={() => setSettingsOpen(false)}
      />
    </div>
  );
};

export default App;
