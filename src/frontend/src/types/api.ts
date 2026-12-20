export interface AppSettings {
  language: 'vi' | 'en';
  accentHue: number;
  hotkey: string;
  showFloatingHandle: boolean;
  floatingHandleSide: 'right' | 'left';
  importMode: 'InstantSmart' | 'SilentSongs';
  defaultNoVideo: boolean;
  preferredMirror: 'auto' | 'osudirect' | 'sayobot' | 'beatconnect' | 'nerinyan' | 'catboy';
  maxConcurrentDownloads: number;
  clipboardMode: 'Toast' | 'AutoDownload' | 'Off';
  osuDirectory: string;
  startWithWindows: boolean;
  audioVolume: number;
  showNsfwByDefault: boolean;
  osuUsername: string;
  profileMode: 'auto' | 'osu' | 'taiko' | 'fruits' | 'mania';
  liveHudEnabled: boolean;
  liveHudShowPp: boolean;
  liveHudShowHits: boolean;
  liveHudShowInMenu: boolean;
  liveHudPosition: 'TopLeft' | 'TopRight' | 'BottomLeft' | 'BottomRight';
  liveHudMonitor: 'OsuMonitor' | 'SecondaryMonitor';
  liveHudOpacity: number;
  telemetryEndpoint: string;
  autoManageTosu: boolean;
  tosuExecutablePath: string;
  tosuIngameOverlayEnabled: boolean;
}

export interface HostStatus {
  osuRunning: boolean;
  osuPlayingMap: boolean;
  currentPlayingTitle?: string | null;
  standaloneMode: boolean;
  resolvedOsuDirectory: string;
  ownedBeatmapsetCount: number;
  pendingImportCount: number;
  hotkeyError: string;
  telemetryConnected?: boolean;
  telemetrySource?: string;
  tosuManagedByApp?: boolean;
  tosuRunning?: boolean;
  resolvedTosuPath?: string;
  tosuError?: string;
  osuExclusiveFullscreen?: boolean;
  monitorCount?: number;
  tosuIngameOverlayActive?: boolean;
  tosuIngameOverlayUrl?: string;
}

export interface BeatmapCovers {
  cover: string;
  cover2x: string;
  card: string;
  card2x: string;
  list: string;
  slimcover: string;
}

export interface BeatmapDifficulty {
  id: number;
  beatmapsetId: number;
  version: string;
  mode: string;
  modeInt: number;
  difficultyRating: number;
  totalLength: number;
  hitLength: number;
  ar: number;
  cs: number;
  od: number;
  hp: number;
  bpm: number;
  maxCombo?: number | null;
  countCircles: number;
  countSliders: number;
  countSpinners: number;
  playcount: number;
  passcount: number;
  status: string;
  estimatedSsPp?: number;
}

export interface BeatmapsetItem {
  id: number;
  title: string;
  titleUnicode: string;
  artist: string;
  artistUnicode: string;
  creator: string;
  source: string;
  tags: string;
  status: string;
  ranked: number;
  bpm: number;
  favouriteCount: number;
  playCount: number;
  nsfw: boolean;
  video: boolean;
  storyboard: boolean;
  previewUrl: string;
  rankedDate?: string | null;
  lastUpdated?: string | null;
  genreId: number;
  languageId: number;
  covers: BeatmapCovers;
  beatmaps: BeatmapDifficulty[];
  minStars?: number;
  maxStars?: number;
  maxSsPp?: number;
  owned: boolean;
  sourceMirror: string;
}

export interface BeatmapSearchQuery {
  query: string;
  mode: number | null;
  status: string;
  sort: string;
  offset: number;
  limit: number;
  minStars?: number | null;
  maxStars?: number | null;
  minBpm?: number | null;
  maxBpm?: number | null;
  minAr?: number | null;
  maxAr?: number | null;
  minCs?: number | null;
  maxCs?: number | null;
  minOd?: number | null;
  maxOd?: number | null;
  minHp?: number | null;
  maxHp?: number | null;
  minLength?: number | null;
  maxLength?: number | null;
  genreId?: number | null;
  languageId?: number | null;
  includeNsfw: boolean;
  hideOwned: boolean;
}

export interface BeatmapSearchResult {
  items: BeatmapsetItem[];
  hasMore: boolean;
  nextOffset: number;
  mirrorUsed: string;
  directMatch: boolean;
  error?: string | null;
}

export type DownloadStatus =
  | 'Queued'
  | 'Downloading'
  | 'WaitingForGameplayEnd'
  | 'Importing'
  | 'Completed'
  | 'Failed'
  | 'Cancelled';

export interface DownloadTaskItem {
  id: string;
  beatmapsetId: number;
  title: string;
  artist: string;
  creator: string;
  coverUrl: string;
  noVideo: boolean;
  status: DownloadStatus;
  progress: number;
  bytesReceived: number;
  totalBytes?: number | null;
  speedBytesPerSec: number;
  activeMirror: string;
  errorMessage?: string | null;
  savedFilePath?: string | null;
  createdAt: string;
}

export interface OsuUserGradeCounts {
  ssh: number;
  ss: number;
  sh: number;
  s: number;
  a: number;
}

export interface OsuUserProfile {
  id: number;
  username: string;
  avatarUrl: string;
  coverUrl: string;
  countryCode: string;
  countryName: string;
  mode: string;
  defaultPlaymode: string;
  isSupporter: boolean;
  isOnline: boolean;
  title?: string | null;
  joinDate?: string | null;
  globalRank?: number | null;
  countryRank?: number | null;
  highestRank?: number | null;
  pp: number;
  hitAccuracy: number;
  playCount: number;
  playTimeSeconds: number;
  rankedScore: number;
  totalScore: number;
  maxCombo: number;
  levelCurrent: number;
  levelProgress: number;
  gradeCounts: OsuUserGradeCounts;
  rankHistory: number[];
}

export interface OsuScoreItem {
  id: number;
  beatmapId: number;
  beatmapsetId: number;
  title: string;
  artist: string;
  creator: string;
  version: string;
  coverUrl: string;
  previewUrl: string;
  status: string;
  mode: string;
  modeInt: number;
  difficultyRating: number;
  bpm: number;
  totalLength: number;
  rank: string;
  passed: boolean;
  perfect: boolean;
  pp?: number | null;
  accuracy: number;
  score: number;
  maxCombo: number;
  mods: string[];
  countGeki: number;
  count300: number;
  countKatu: number;
  count100: number;
  count50: number;
  countMiss: number;
  endedAt: string;
  owned: boolean;
}

export interface LocalRecentPlayItem {
  beatmapsetId: number;
  beatmapId: number;
  beatmapMd5: string;
  title: string;
  artist: string;
  creator: string;
  version: string;
  coverUrl: string;
  previewUrl: string;
  modeInt: number;
  difficultyRating: number;
  playerName: string;
  rank: string;
  accuracy: number;
  score: number;
  maxCombo: number;
  perfect: boolean;
  mods: string[];
  countGeki: number;
  count300: number;
  countKatu: number;
  count100: number;
  count50: number;
  countMiss: number;
  playedAt: string;
}

export interface SessionPlayItem {
  rawTitle: string;
  artist: string;
  title: string;
  version: string;
  startedAt: string;
  durationSeconds: number;
}

export interface ProfileBundle {
  profile?: OsuUserProfile | null;
  recentScores: OsuScoreItem[];
  bestScores: OsuScoreItem[];
  localRecentPlays: LocalRecentPlayItem[];
  sessionPlays: SessionPlayItem[];
  detectedUsername: string;
  error?: string | null;
}

export interface InitState {
  settings: AppSettings;
  status: HostStatus;
  downloads: DownloadTaskItem[];
  ownedIds: number[];
  detectedUsername?: string;
  sessionPlays?: SessionPlayItem[];
}
