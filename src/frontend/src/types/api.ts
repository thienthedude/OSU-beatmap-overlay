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
  lazerExecutablePath?: string;
  startWithWindows: boolean;
  autoExitWithOsu?: boolean;
  onlyRunTosuWithOsu?: boolean;
  audioVolume: number;
  showNsfwByDefault: boolean;
  osuUsername: string;
  profileMode: 'auto' | 'osu' | 'taiko' | 'fruits' | 'mania';
  liveHudEnabled: boolean;
  liveHudToggleHotkey: string;
  liveHudShowPp: boolean;
  liveHudShowHits: boolean;
  liveHudShowTitle: boolean;
  liveHudShowStrainGraph: boolean;
  liveHudShowHitError: boolean;
  liveHudShowInMenu: boolean;
  liveHudPosition: 'TopLeft' | 'TopRight' | 'BottomLeft' | 'BottomRight' | 'Custom';
  liveHudCustomXRatio: number;
  liveHudCustomYRatio: number;
  liveHudMonitor: 'OsuMonitor' | 'SecondaryMonitor';
  liveHudOpacity: number;
  telemetryEndpoint: string;
  autoManageTosu: boolean;
  tosuExecutablePath: string;
  tosuIngameOverlayEnabled: boolean;
  multiplayerMode: 'Toast' | 'AutoDownload' | 'Off';
  dailyPpGoal: number;
}

export interface HostStatus {
  edition?: 'stable' | 'lazer';
  resolvedLazerExecutablePath?: string;
  resolvedOsuExecutablePath?: string;
  launchShortcutExists?: boolean;
  launchShortcutPath?: string;
  taskTriggerInstalled?: boolean;
  taskTriggerName?: string;
  autoExitActiveForSession?: boolean;
  tosuWaitingForOsu?: boolean;
  tosuVersion?: string;
  osuRunning: boolean;
  osuPlayingMap: boolean;
  currentPlayingTitle?: string | null;
  standaloneMode: boolean;
  resolvedOsuDirectory: string;
  ownedBeatmapsetCount: number;
  pendingImportCount: number;
  hotkeyError: string;
  hudHotkeyError?: string;
  liveHudQuickHidden?: boolean;
  liveHudDragUnlocked?: boolean;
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
  currentBeatmapId?: number;
  currentBeatmapsetId?: number;
  currentBeatmapChecksum?: string;
  currentBeatmapTitle?: string;
  currentBeatmapArtist?: string;
  currentBeatmapVersion?: string;
  currentBeatmapModeInt?: number;
  detectedCountryCode?: string;
  inGameLeaderboardType?: string;
  inGameRank?: number;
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

export interface SessionRecordedPlay {
  beatmapsetId: number;
  beatmapId: number;
  title: string;
  artist: string;
  version: string;
  modeInt: number;
  stars: number;
  keyCount: number;
  mods: string;
  pp: number;
  accuracy: number;
  grade: string;
  passed: boolean;
  outcome?: 'Pass' | 'Fail' | 'Quit' | 'Retry' | string;
  progressPercent?: number;
  countGeki: number;
  count300: number;
  countKatu: number;
  count100: number;
  count50: number;
  countMiss: number;
  durationSeconds: number;
  playedAt: string;
}

export interface SessionSummary {
  dateKey: string;
  startedAt: string;
  username: string;
  modeInt: number;
  startPp: number;
  currentPp: number;
  ppDelta: number;
  startGlobalRank: number;
  currentGlobalRank: number;
  rankDelta: number;
  dailyPpGoal: number;
  totalPlays: number;
  passCount: number;
  failCount?: number;
  quitCount?: number;
  retryCount?: number;
  failOrRetryCount: number;
  totalPlaySeconds: number;
  bestPlay?: SessionRecordedPlay | null;
  plays: SessionRecordedPlay[];
}

export interface RecommendationRequest {
  username?: string;
  mode?: string;
  preset: 'farm' | 'push' | 'warmup';
  keyCountFilter?: number | null;
  manualStars?: number | null;
  limit?: number;
}

export interface SkillProfileDna {
  username: string;
  mode: string;
  modeInt: number;
  comfortStars: number;
  minTargetStars: number;
  maxTargetStars: number;
  minBpm: number;
  maxBpm: number;
  targetPp: number;
  preferredKeyCount?: number | null;
  sampledTopPlays: number;
}

export interface RecommendedBeatmapItem {
  beatmapset: BeatmapsetItem;
  matchScore: number;
  matchedStars: number;
  estimatedTargetPp: number;
  matchedDiffName: string;
  matchReason: string;
}

export interface RecommendationResult {
  preset: 'farm' | 'push' | 'warmup';
  dna: SkillProfileDna;
  items: RecommendedBeatmapItem[];
  mirrorUsed: string;
  error?: string | null;
}

export interface BeatmapRankScoreEntry {
  globalRank: number;
  countryRank: number;
  userId: number;
  username: string;
  avatarUrl: string;
  countryCode: string;
  countryName: string;
  score: number;
  accuracy: number;
  pp?: number | null;
  maxCombo: number;
  rank: string;
  mods: string[];
  countGeki: number;
  count300: number;
  countKatu: number;
  count100: number;
  count50: number;
  countMiss: number;
  endedAt: string;
  isCurrentUser: boolean;
  sourceTag: 'online' | 'tosu' | 'local' | string;
}

export interface BeatmapCountryRankingRequest {
  beatmapId: number;
  beatmapsetId?: number;
  beatmapChecksum?: string;
  mode?: string;
  countryCode?: string;
  username?: string;
  classicOnly?: boolean;
  forceRefresh?: boolean;
}

export interface BeatmapCountryRankingResult {
  beatmapId: number;
  beatmapsetId: number;
  title: string;
  artist: string;
  version: string;
  mode: string;
  modeInt: number;
  countryCode: string;
  classicOnly: boolean;
  source: string;
  totalGlobalFetched: number;
  countryScores: BeatmapRankScoreEntry[];
  globalScores: BeatmapRankScoreEntry[];
  myBestScore?: BeatmapRankScoreEntry | null;
  myCountryRank?: number | null;
  myGlobalRank?: number | null;
  myRankSource: 'top50_match' | 'tosu_ingame_country' | 'local_pb' | 'not_played' | string;
  pointsToNextCountryRank?: number | null;
  nextCountryTargetName?: string | null;
  nextCountryTargetRank?: number | null;
  pointsToTop50Global?: number | null;
  top50CutoffScore?: number | null;
  hasTosuCountryData: boolean;
  error?: string | null;
}

export interface TosuReleaseInfo {
  currentVersion: string;
  latestVersion: string;
  updateAvailable: boolean;
  downloadUrl: string;
  assetName: string;
  releasePageUrl: string;
  publishedAt: string;
  error?: string | null;
}

export interface TosuUpdateInstallResult {
  success: boolean;
  installedVersion: string;
  installedExePath: string;
  message: string;
}

export interface InitState {
  settings: AppSettings;
  status: HostStatus;
  downloads: DownloadTaskItem[];
  ownedIds: number[];
  detectedUsername?: string;
  sessionPlays?: SessionPlayItem[];
  sessionSummary?: SessionSummary;
}
