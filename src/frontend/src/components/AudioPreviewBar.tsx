import React from 'react';
import { Info, Pause, Play, Volume2, VolumeX, X } from 'lucide-react';
import type { AudioPreviewState } from '../hooks/useAudioPreview';
import type { BeatmapsetItem } from '../types/api';
import { TRANSLATIONS, type LangCode } from '../i18n/translations';
import { formatLength } from '../utils/osuColors';

interface AudioPreviewBarProps {
  lang: LangCode;
  audio: AudioPreviewState;
  onInspectTrack?: (item: BeatmapsetItem) => void;
}

export const AudioPreviewBar: React.FC<AudioPreviewBarProps> = ({ lang, audio, onInspectTrack }) => {
  const t = TRANSLATIONS[lang];
  if (!audio.activeTrack) return null;

  const track = audio.activeTrack;
  const thumb = track.covers?.list || `https://assets.ppy.sh/beatmaps/${track.id}/covers/list.jpg`;

  const handleSeekClick = (e: React.MouseEvent<HTMLDivElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    const ratio = (e.clientX - rect.left) / Math.max(1, rect.width);
    audio.seek(ratio);
  };

  const handleVolumeWheel = (e: React.WheelEvent<HTMLDivElement>) => {
    e.preventDefault();
    const delta = e.deltaY < 0 ? 0.05 : -0.05;
    audio.setVolume(audio.volume + delta);
  };

  return (
    <div className="relative z-20 shrink-0 px-3 pb-3 pt-1 pointer-events-none">
      <div className="pointer-events-auto relative overflow-hidden rounded-2xl bg-osu-panel/88 backdrop-blur-xl border border-white/12 ring-1 ring-inset ring-white/5 shadow-[0_12px_36px_rgba(0,0,0,0.58)] px-3.5 py-2 flex items-center justify-between gap-4 animate-osu-in">
        {/* Ambient blurred album art wash */}
        <img
          src={thumb}
          alt=""
          className="absolute -left-6 top-1/2 -translate-y-1/2 w-48 h-28 object-cover opacity-20 blur-2xl pointer-events-none"
        />

        {/* Track + Play/Pause + Equalizer */}
        <div className="relative z-10 flex items-center gap-3 min-w-0">
          <div className="relative w-10 h-10 rounded-lg overflow-hidden bg-black/50 shrink-0 ring-1 ring-white/15">
            <img src={thumb} alt="" className="w-full h-full object-cover" />
            <div className="absolute bottom-1 right-1 flex items-end gap-[2px] h-2.5 bg-black/65 px-1 py-0.5 rounded">
              <span
                className={`w-[2.5px] h-full rounded-full bg-osu-accent eq-bar ${!audio.isPlaying ? 'eq-bar-paused' : ''}`}
                style={{ animationDelay: '0ms' }}
              />
              <span
                className={`w-[2.5px] h-full rounded-full bg-osu-accent eq-bar ${!audio.isPlaying ? 'eq-bar-paused' : ''}`}
                style={{ animationDelay: '150ms' }}
              />
              <span
                className={`w-[2.5px] h-full rounded-full bg-osu-accent eq-bar ${!audio.isPlaying ? 'eq-bar-paused' : ''}`}
                style={{ animationDelay: '300ms' }}
              />
            </div>
          </div>

          <button
            type="button"
            onClick={() => audio.toggleTrack(track)}
            className="w-8 h-8 rounded-full bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep flex items-center justify-center shrink-0 shadow-osu-glow hover:scale-105 transition-transform"
          >
            {audio.isPlaying ? (
              <Pause className="w-3.5 h-3.5 fill-current" />
            ) : (
              <Play className="w-3.5 h-3.5 fill-current ml-0.5" />
            )}
          </button>

          <div className="min-w-0 max-w-[200px]">
            <div className="text-xs font-extrabold text-white truncate">{track.title}</div>
            <div className="text-[11px] text-white/60 truncate">
              {track.artist} · <span className="text-osu-accent font-semibold">{t.previewPlaying}</span>
            </div>
          </div>
        </div>

        {/* 60fps Interactive Click-to-Seek Scrubber */}
        <div className="relative z-10 flex-1 max-w-md flex items-center gap-2.5">
          <span className="text-[10.5px] text-white/60 tabular-nums w-8 text-right shrink-0">
            {formatLength(audio.currentTime)}
          </span>
          <div
            onClick={handleSeekClick}
            className="group relative flex-1 h-4 flex items-center cursor-pointer"
          >
            <div className="w-full h-1.5 group-hover:h-2 rounded-full bg-black/55 overflow-hidden transition-all">
              <div
                className="h-full rounded-full bg-gradient-to-r from-osu-accent to-osu-accentHover"
                style={{ width: `${Math.round(audio.progress * 1000) / 10}%` }}
              />
            </div>
            <div
              className="absolute w-3 h-3 -ml-1.5 rounded-full bg-white border-2 border-osu-accent shadow-osu-glow opacity-0 group-hover:opacity-100 transition-opacity pointer-events-none"
              style={{ left: `${Math.round(audio.progress * 1000) / 10}%` }}
            />
          </div>
          <span className="text-[10.5px] text-white/50 tabular-nums w-8 shrink-0">
            {audio.duration > 0 ? formatLength(audio.duration) : '0:10'}
          </span>
        </div>

        {/* Volume (with Mouse Wheel) + Inspect + Working Dismiss */}
        <div
          onWheel={handleVolumeWheel}
          className="relative z-10 flex items-center gap-2 shrink-0"
        >
          {onInspectTrack && track.beatmaps.length > 0 && (
            <button
              type="button"
              onClick={() => onInspectTrack(track)}
              title={t.profileInspect}
              className="p-1.5 rounded-lg bg-white/5 hover:bg-white/10 text-white/75 hover:text-white border border-white/10 transition-colors"
            >
              <Info className="w-3.5 h-3.5" />
            </button>
          )}

          <button
            type="button"
            onClick={() => audio.setVolume(audio.volume > 0 ? 0 : 0.45)}
            className="text-white/70 hover:text-white"
            title={t.volume}
          >
            {audio.volume <= 0.01 ? <VolumeX className="w-4 h-4" /> : <Volume2 className="w-4 h-4" />}
          </button>

          <div className="relative w-20 h-4 flex items-center">
            <div className="w-full h-1.5 rounded-full bg-black/55 overflow-hidden pointer-events-none">
              <div
                className="h-full bg-osu-accent rounded-full"
                style={{ width: `${Math.round(audio.volume * 100)}%` }}
              />
            </div>
            <input
              type="range"
              min={0}
              max={1}
              step={0.02}
              value={audio.volume}
              onChange={(e) => audio.setVolume(Number(e.target.value))}
              className="absolute inset-0 opacity-0 cursor-pointer"
            />
          </div>

          <span className="w-8 text-[10.5px] text-white/60 tabular-nums text-right">
            {Math.round(audio.volume * 100)}%
          </span>

          <button
            type="button"
            onClick={audio.dismiss}
            aria-label={t.closeHint}
            className="p-1.5 rounded-lg text-white/55 hover:text-white hover:bg-white/10 transition-colors"
          >
            <X className="w-3.5 h-3.5" />
          </button>
        </div>
      </div>
    </div>
  );
};
