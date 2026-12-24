import type {
  AppSettings,
  BeatmapCountryRankingRequest,
  BeatmapCountryRankingResult,
  BeatmapSearchQuery,
  BeatmapSearchResult,
  BeatmapsetItem,
  DownloadTaskItem,
  HostStatus,
  InitState,
  LocalRecentPlayItem,
  ProfileBundle,
  RecommendationRequest,
  RecommendationResult,
  SessionPlayItem,
  SessionSummary,
  TosuReleaseInfo,
  TosuUpdateInstallResult,
} from '../types/api';

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void;
        addEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
        removeEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

type PendingCall = {
  resolve: (value: unknown) => void;
  reject: (err: Error) => void;
};

type EventHandler = (payload: unknown) => void;

class HostBridgeClient {
  private seq = 0;
  private pending = new Map<string, PendingCall>();
  private listeners = new Map<string, Set<EventHandler>>();
  private initialized = false;

  public get isNativeHost(): boolean {
    return Boolean(window.chrome?.webview);
  }

  private ensureBound() {
    if (this.initialized || !window.chrome?.webview) return;
    this.initialized = true;

    window.chrome.webview.addEventListener('message', (event) => {
      const msg = typeof event.data === 'string' ? JSON.parse(event.data) : event.data;
      if (!msg || typeof msg !== 'object') return;

      if (msg.type === 'rpc_response' && msg.id) {
        const entry = this.pending.get(msg.id);
        if (!entry) return;
        this.pending.delete(msg.id);
        if (msg.ok) {
          entry.resolve(msg.result);
        } else {
          entry.reject(new Error(msg.error || 'Unknown host error'));
        }
      } else if (msg.type === 'host_event' && msg.event) {
        const handlers = this.listeners.get(msg.event);
        if (handlers) {
          handlers.forEach((h) => h(msg.payload));
        }
      }
    });
  }

  public on<T = unknown>(eventName: string, handler: (payload: T) => void): () => void {
    this.ensureBound();
    let set = this.listeners.get(eventName);
    if (!set) {
      set = new Set();
      this.listeners.set(eventName, set);
    }
    const wrapped = handler as EventHandler;
    set.add(wrapped);
    return () => {
      set?.delete(wrapped);
    };
  }

  public call<T = unknown>(method: string, params?: unknown): Promise<T> {
    this.ensureBound();
    if (!window.chrome?.webview) {
      return this.fallbackBrowserMode(method, params) as Promise<T>;
    }

    const id = `rpc_${++this.seq}_${Date.now()}`;
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, {
        resolve: resolve as (v: unknown) => void,
        reject,
      });

      window.chrome!.webview!.postMessage({
        id,
        method,
        params: params ?? null,
      });
    });
  }

  // Fallback when previewing UI directly in a normal browser outside WebView2
  private async fallbackBrowserMode(method: string, params?: unknown): Promise<unknown> {
    if (method === 'app.getInitState') {
      const defaults: InitState = {
        settings: {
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
          autoExitWithOsu: false,
          onlyRunTosuWithOsu: true,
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
        },
        status: {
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
        },
        downloads: [],
        ownedIds: [],
      };
      return defaults;
    }

    if (method === 'beatmaps.search') {
      return {
        items: [],
        hasMore: false,
        nextOffset: 0,
        mirrorUsed: 'preview',
        directMatch: false,
        error: 'WebView2 C# host not attached (browser preview mode).',
      } satisfies BeatmapSearchResult;
    }

    if (method === 'settings.update') {
      return { settings: params as AppSettings, status: {} as HostStatus };
    }

    return null;
  }

  // Typed helpers
  public getInitState() {
    return this.call<InitState>('app.getInitState');
  }

  public searchBeatmaps(query: BeatmapSearchQuery) {
    return this.call<BeatmapSearchResult>('beatmaps.search', query);
  }

  public lookupBeatmap(beatmapsetId?: number, beatmapId?: number) {
    return this.call<BeatmapsetItem | null>('beatmaps.lookup', { beatmapsetId, beatmapId });
  }

  public getBeatmapCountryRanking(req: BeatmapCountryRankingRequest) {
    return this.call<BeatmapCountryRankingResult>('beatmaps.getCountryRanking', req);
  }

  public getRecommendations(req: RecommendationRequest) {
    return this.call<RecommendationResult>('recommendations.get', req);
  }

  public getSessionSummary() {
    return this.call<SessionSummary>('session.getSummary');
  }

  public resetSession() {
    return this.call<SessionSummary>('session.reset');
  }

  public setDailyPpGoal(goal: number) {
    return this.call<{ settings: AppSettings; sessionSummary: SessionSummary }>('session.setGoal', { goal });
  }

  public enqueueBatchDownload(
    items: Array<{
      beatmapsetId: number;
      title: string;
      artist: string;
      creator: string;
      coverUrl: string;
      noVideo?: boolean;
    }>,
  ) {
    return this.call<DownloadTaskItem[]>('downloads.enqueueBatch', items);
  }

  public setHudDragUnlock(unlocked: boolean) {
    return this.call<{ unlocked: boolean; status: HostStatus }>('hud.setDragUnlock', { unlocked });
  }

  public toggleHudQuickVisibility() {
    return this.call<{ status: HostStatus }>('hud.toggleQuickVisibility');
  }

  public getProfile(username?: string, mode?: string) {
    return this.call<ProfileBundle>('profile.get', { username: username ?? '', mode: mode ?? '' });
  }

  public getLocalRecent() {
    return this.call<{
      localRecentPlays: LocalRecentPlayItem[];
      sessionPlays: SessionPlayItem[];
      detectedUsername: string;
    }>('profile.getLocalRecent');
  }

  public enqueueDownload(req: {
    beatmapsetId: number;
    title: string;
    artist: string;
    creator: string;
    coverUrl: string;
    noVideo?: boolean;
  }) {
    return this.call<DownloadTaskItem>('downloads.enqueue', req);
  }

  public cancelDownload(taskId: string) {
    return this.call<boolean>('downloads.cancel', { taskId });
  }

  public retryDownload(taskId: string) {
    return this.call<DownloadTaskItem | null>('downloads.retry', { taskId });
  }

  public clearFinishedDownloads() {
    return this.call<boolean>('downloads.clearFinished');
  }

  public updateSettings(settings: AppSettings) {
    return this.call<{ settings: AppSettings; status: HostStatus }>('settings.update', settings);
  }

  public rescanLibrary() {
    return this.call<{ ownedIds: number[]; status: HostStatus }>('library.rescan');
  }

  public browseOsuFolder() {
    return this.call<{
      selected: string | null;
      settings?: AppSettings;
      status?: HostStatus;
      ownedIds?: number[];
    }>('library.browseOsuFolder');
  }

  public openSongsFolder() {
    return this.call<boolean>('library.openSongsFolder');
  }

  public browseLazerExecutable() {
    return this.call<{
      selected: string | null;
      settings?: AppSettings;
      status?: HostStatus;
    }>('library.browseLazerExecutable');
  }

  public checkTosuUpdate() {
    return this.call<TosuReleaseInfo>('tosu.checkUpdate');
  }

  public installTosuUpdate() {
    return this.call<{
      result: TosuUpdateInstallResult;
      settings?: AppSettings;
      status?: HostStatus;
    }>('tosu.installUpdate');
  }

  public browseTosuExecutable() {
    return this.call<{
      selected: string | null;
      settings?: AppSettings;
      status?: HostStatus;
    }>('tosu.browseExecutable');
  }

  public restartTosu() {
    return this.call<{ status: HostStatus }>('tosu.restart');
  }

  public getLaunchStatus() {
    return this.call<{ status: HostStatus }>('launch.getStatus');
  }

  public createLaunchShortcut(disableStartup = true) {
    return this.call<{
      success: boolean;
      message: string;
      settings?: AppSettings;
      status?: HostStatus;
    }>('launch.createShortcut', { disableStartup });
  }

  public removeLaunchShortcut() {
    return this.call<{
      success: boolean;
      message: string;
      status?: HostStatus;
    }>('launch.removeShortcut');
  }

  public setLaunchTaskTrigger(enabled: boolean, disableStartup = true) {
    return this.call<{
      success: boolean;
      message: string;
      settings?: AppSettings;
      status?: HostStatus;
    }>('launch.setTaskTrigger', { enabled, disableStartup });
  }

  public closeOverlay() {
    return this.call<boolean>('overlay.close');
  }

  public dragWindow() {
    return this.call<boolean>('overlay.dragWindow');
  }

  public openExternalUrl(url: string) {
    return this.call<boolean>('overlay.openExternalUrl', { url });
  }
}

export const hostBridge = new HostBridgeClient();
