import React from 'react';
import {
  AlertCircle,
  CheckCircle2,
  Clock,
  FolderOpen,
  Loader2,
  RefreshCw,
  Shield,
  Trash2,
  X,
  Zap,
} from 'lucide-react';
import type { DownloadTaskItem } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { formatBytes } from '../utils/osuColors';
import { hostBridge } from '../services/hostBridge';

interface DownloadQueueDrawerProps {
  lang: LangCode;
  open: boolean;
  downloads: DownloadTaskItem[];
  onClose: () => void;
}

export const DownloadQueueDrawer: React.FC<DownloadQueueDrawerProps> = ({
  lang,
  open,
  downloads,
  onClose,
}) => {
  const t = TRANSLATIONS[lang];

  const activeDownloads = downloads.filter(
    (d) => d.status === 'Downloading' || d.status === 'Importing' || d.status === 'Queued'
  );
  const deferredDownloads = downloads.filter((d) => d.status === 'WaitingForGameplayEnd');
  const finishedCount = downloads.filter(
    (d) => d.status === 'Completed' || d.status === 'Failed' || d.status === 'Cancelled'
  ).length;
  const totalSpeed = downloads.reduce(
    (sum, d) => sum + (d.status === 'Downloading' ? d.speedBytesPerSec : 0),
    0
  );

  const statusLabel = (s: DownloadTaskItem['status']) => {
    switch (s) {
      case 'Queued':
        return t.queued;
      case 'Downloading':
        return t.downloading;
      case 'WaitingForGameplayEnd':
        return t.waitingGameplay;
      case 'Importing':
        return t.importing;
      case 'Completed':
        return t.completed;
      case 'Failed':
        return t.failed;
      case 'Cancelled':
        return t.cancelled;
    }
  };

  const formatEta = (task: DownloadTaskItem): string => {
    if (!task.totalBytes || task.speedBytesPerSec <= 1024) return '';
    const rem = Math.max(0, task.totalBytes - task.bytesReceived);
    const sec = Math.ceil(rem / task.speedBytesPerSec);
    if (sec < 60) return `~${sec}s`;
    return `~${Math.floor(sec / 60)}m ${sec % 60}s`;
  };

  return (
    <div
      onClick={onClose}
      className={`fixed inset-0 z-40 flex justify-end transition-all duration-300 ease-osu-out ${
        open ? 'bg-black/55 backdrop-blur-sm pointer-events-auto' : 'bg-black/0 pointer-events-none'
      }`}
    >
      <aside
        onClick={(e) => e.stopPropagation()}
        className={`w-full max-w-[430px] h-full bg-osu-panel/92 backdrop-blur-2xl border-l border-white/12 shadow-2xl flex flex-col transition-transform duration-300 ease-osu-out ${
          open ? 'translate-x-0' : 'translate-x-full'
        }`}
      >
        {/* Header */}
        <div className="px-4 py-3.5 border-b border-white/10 space-y-2">
          <div className="flex items-center justify-between">
            <div>
              <h2 className="text-sm font-extrabold text-white">{t.queueTitle}</h2>
              <p className="text-[11px] text-white/55 tabular-nums">
                {activeDownloads.length} active · {deferredDownloads.length} deferred · {finishedCount} done
              </p>
            </div>
            <div className="flex items-center gap-1.5">
              <button
                type="button"
                onClick={() => hostBridge.openSongsFolder()}
                title={t.openSongsFolder}
                className="flex items-center gap-1 px-2.5 py-1.5 rounded-lg text-xs font-semibold bg-black/35 hover:bg-osu-cardHover text-white/85 border border-white/10 transition-colors"
              >
                <FolderOpen className="w-3.5 h-3.5" />
                <span>Songs/</span>
              </button>
              <button
                type="button"
                disabled={finishedCount === 0}
                onClick={() => hostBridge.clearFinishedDownloads()}
                title={t.clearFinished}
                className="p-1.5 rounded-lg bg-black/35 hover:bg-osu-cardHover text-white/75 border border-white/10 disabled:opacity-35 transition-colors"
              >
                <Trash2 className="w-3.5 h-3.5" />
              </button>
              <button
                type="button"
                onClick={onClose}
                className="p-1.5 rounded-lg bg-black/35 hover:bg-rose-500/25 text-white/75 border border-white/10 transition-colors"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
          </div>

          {/* Live Throughput Strip */}
          {totalSpeed > 0 && (
            <div className="flex items-center justify-between px-2.5 py-1.5 rounded-lg bg-osu-accentDim border border-osu-accent/35 text-[11px] font-bold text-osu-accent tabular-nums">
              <span className="inline-flex items-center gap-1.5">
                <Zap className="w-3.5 h-3.5" />
                <span>{formatBytes(totalSpeed)}/s</span>
              </span>
              <span>{activeDownloads.length} downloading</span>
            </div>
          )}
        </div>

        {/* Queue List */}
        <div className="flex-1 overflow-y-auto p-3 space-y-2.5">
          {downloads.length === 0 ? (
            <div className="h-full flex flex-col items-center justify-center text-center px-6">
              <p className="text-sm font-bold text-white/75">{t.queueEmpty}</p>
              <p className="text-xs text-white/45 mt-1.5">{t.queueEmptyHint}</p>
            </div>
          ) : (
            downloads.map((task) => {
              const isDeferred = task.status === 'WaitingForGameplayEnd';
              const isFinished =
                task.status === 'Completed' || task.status === 'Failed' || task.status === 'Cancelled';
              const eta = formatEta(task);

              return (
                <div
                  key={task.id}
                  className={`rounded-xl border p-3 space-y-2 transition-all ${
                    isDeferred
                      ? 'bg-amber-500/10 border-amber-400/35 border-l-2 border-l-amber-400'
                      : isFinished
                        ? 'bg-osu-bg/65 border-white/8 opacity-85'
                        : 'bg-osu-bg/85 border-white/12 shadow-sm'
                  }`}
                >
                  <div className="flex items-start gap-2.5">
                    <img
                      src={task.coverUrl}
                      alt=""
                      className="w-11 h-11 rounded-lg object-cover bg-black/50 shrink-0 ring-1 ring-white/10"
                    />
                    <div className="flex-1 min-w-0">
                      <div className="text-xs font-extrabold text-white truncate">{task.title}</div>
                      <div className="text-[11px] text-white/65 truncate">{task.artist}</div>
                      <div className="flex items-center gap-1.5 mt-1 flex-wrap">
                        <span className="text-[10px] px-1.5 py-0.5 rounded bg-white/10 text-white/80 font-semibold">
                          {task.noVideo ? 'No Video' : 'With Video'}
                        </span>
                        {task.activeMirror && (
                          <span className="inline-flex items-center gap-1 text-[10px] px-1.5 py-0.5 rounded bg-osu-accentDim text-osu-accent font-semibold">
                            <span className="w-1.5 h-1.5 rounded-full bg-osu-accent" />
                            {task.activeMirror}
                          </span>
                        )}
                        {task.status === 'Downloading' && task.speedBytesPerSec > 0 && (
                          <span className="inline-flex items-center gap-0.5 text-[10px] font-mono font-bold px-1.5 py-0.5 rounded bg-emerald-500/15 text-emerald-300 border border-emerald-400/30 tabular-nums">
                            <Zap className="w-2.5 h-2.5" />
                            {formatBytes(task.speedBytesPerSec)}/s
                          </span>
                        )}
                      </div>
                    </div>

                    <div className="flex items-center gap-1 shrink-0">
                      {(task.status === 'Queued' || task.status === 'Downloading') && (
                        <button
                          type="button"
                          onClick={() => hostBridge.cancelDownload(task.id)}
                          title={t.cancel}
                          className="p-1 rounded-md text-white/55 hover:text-rose-300 hover:bg-rose-500/20"
                        >
                          <X className="w-3.5 h-3.5" />
                        </button>
                      )}
                      {(task.status === 'Failed' || task.status === 'Cancelled') && (
                        <button
                          type="button"
                          onClick={() => hostBridge.retryDownload(task.id)}
                          title={t.retry}
                          className="p-1 rounded-md text-osu-accent hover:bg-osu-accentDim"
                        >
                          <RefreshCw className="w-3.5 h-3.5" />
                        </button>
                      )}
                    </div>
                  </div>

                  {/* Progress / Indeterminate / Deferred Bar */}
                  {task.status === 'Queued' && (
                    <div className="h-1.5 bg-black/55 rounded-full overflow-hidden">
                      <div className="h-full w-1/3 bg-osu-accent/60 rounded-full animate-pulse" />
                    </div>
                  )}
                  {(task.status === 'Downloading' || task.status === 'Importing') && (
                    <div className="h-1.5 bg-black/60 rounded-full overflow-hidden">
                      <div
                        className="h-full bg-gradient-to-r from-osu-accent to-osu-accentHover shadow-[0_0_10px_hsl(var(--osu-hue)_86%_65%/0.55)] transition-all duration-150"
                        style={{ width: `${Math.max(4, Math.min(100, task.progress))}%` }}
                      />
                    </div>
                  )}
                  {isDeferred && (
                    <div className="space-y-1">
                      <div className="h-1.5 bg-amber-500/25 rounded-full overflow-hidden">
                        <div className="h-full w-full bg-amber-400/85" />
                      </div>
                      <p className="text-[10.5px] text-amber-200/90 flex items-center gap-1.5">
                        <Shield className="w-3 h-3 text-amber-400 shrink-0" />
                        <span>
                          {lang === 'vi'
                            ? 'Đã tải xong — tự động nạp vào osu! ngay khi kết thúc bài.'
                            : 'Downloaded — auto-imports into osu! as soon as your map ends.'}
                        </span>
                      </p>
                    </div>
                  )}

                  {/* Footer */}
                  <div className="flex items-center justify-between text-[11px]">
                    <span className="flex items-center gap-1.5">
                      {task.status === 'Completed' && <CheckCircle2 className="w-3.5 h-3.5 text-emerald-400" />}
                      {isDeferred && <Clock className="w-3.5 h-3.5 text-amber-400 animate-pulse" />}
                      {(task.status === 'Downloading' || task.status === 'Importing') && (
                        <Loader2 className="w-3.5 h-3.5 text-osu-accent animate-spin" />
                      )}
                      {task.status === 'Failed' && <AlertCircle className="w-3.5 h-3.5 text-rose-400" />}
                      <span
                        className={
                          task.status === 'Completed'
                            ? 'text-emerald-300 font-bold'
                            : isDeferred
                              ? 'text-amber-300 font-bold'
                              : task.status === 'Failed'
                                ? 'text-rose-300 font-bold'
                                : 'text-white/80 font-medium'
                        }
                      >
                        {statusLabel(task.status)}
                        {task.status === 'Downloading' && task.progress > 0 ? ` · ${Math.round(task.progress)}%` : ''}
                      </span>
                    </span>

                    {task.status === 'Downloading' && (
                      <span className="text-white/60 tabular-nums font-mono text-[10.5px]">
                        {formatBytes(task.bytesReceived)}
                        {task.totalBytes ? ` / ${formatBytes(task.totalBytes)}` : ''}
                        {eta ? ` · ${eta}` : ''}
                      </span>
                    )}
                  </div>

                  {task.errorMessage && task.status === 'Failed' && (
                    <p className="text-[10.5px] text-rose-300/90 bg-rose-500/10 border border-rose-500/25 rounded-md px-2 py-1 break-words">
                      {task.errorMessage}
                    </p>
                  )}
                </div>
              );
            })
          )}
        </div>
      </aside>
    </div>
  );
};
