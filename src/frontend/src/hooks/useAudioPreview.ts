import { useCallback, useEffect, useRef, useState } from 'react';
import type { BeatmapsetItem } from '../types/api';

export interface AudioPreviewState {
  activeTrack: BeatmapsetItem | null;
  isPlaying: boolean;
  progress: number; // 0..1
  currentTime: number;
  duration: number;
  volume: number; // 0..1
  toggleTrack: (item: BeatmapsetItem) => void;
  seek: (ratio: number) => void;
  stop: () => void;
  dismiss: () => void;
  setVolume: (vol: number) => void;
}

export function useAudioPreview(
  initialVolume: number,
  onVolumeCommit?: (vol: number) => void
): AudioPreviewState {
  const audioRef = useRef<HTMLAudioElement | null>(null);
  const rafRef = useRef<number | null>(null);
  const [activeTrack, setActiveTrack] = useState<BeatmapsetItem | null>(null);
  const [isPlaying, setIsPlaying] = useState(false);
  const [progress, setProgress] = useState(0);
  const [currentTime, setCurrentTime] = useState(0);
  const [duration, setDuration] = useState(0);
  const [volume, setVolumeState] = useState(initialVolume);

  useEffect(() => {
    setVolumeState(initialVolume);
    if (audioRef.current) {
      audioRef.current.volume = Math.max(0, Math.min(1, initialVolume));
    }
  }, [initialVolume]);

  useEffect(() => {
    const audio = new Audio();
    audio.preload = 'none';
    audio.volume = Math.max(0, Math.min(1, volume));
    audioRef.current = audio;

    const handleLoadedMetadata = () => {
      if (Number.isFinite(audio.duration) && audio.duration > 0) {
        setDuration(audio.duration);
      }
    };

    const handleEnded = () => {
      setIsPlaying(false);
      setProgress(0);
      setCurrentTime(0);
    };

    const handleError = () => {
      setIsPlaying(false);
    };

    audio.addEventListener('loadedmetadata', handleLoadedMetadata);
    audio.addEventListener('ended', handleEnded);
    audio.addEventListener('error', handleError);

    return () => {
      if (rafRef.current) cancelAnimationFrame(rafRef.current);
      audio.pause();
      audio.src = '';
      audio.removeEventListener('loadedmetadata', handleLoadedMetadata);
      audio.removeEventListener('ended', handleEnded);
      audio.removeEventListener('error', handleError);
    };
  }, []);

  // Smooth 60fps progress loop while playing
  useEffect(() => {
    if (!isPlaying) {
      if (rafRef.current) {
        cancelAnimationFrame(rafRef.current);
        rafRef.current = null;
      }
      return;
    }

    const tick = () => {
      const audio = audioRef.current;
      if (audio && Number.isFinite(audio.duration) && audio.duration > 0) {
        setCurrentTime(audio.currentTime);
        setDuration(audio.duration);
        setProgress(Math.max(0, Math.min(1, audio.currentTime / audio.duration)));
      }
      rafRef.current = requestAnimationFrame(tick);
    };

    rafRef.current = requestAnimationFrame(tick);
    return () => {
      if (rafRef.current) {
        cancelAnimationFrame(rafRef.current);
        rafRef.current = null;
      }
    };
  }, [isPlaying]);

  const stop = useCallback(() => {
    const audio = audioRef.current;
    if (audio) {
      audio.pause();
      audio.currentTime = 0;
    }
    setIsPlaying(false);
    setProgress(0);
    setCurrentTime(0);
  }, []);

  const dismiss = useCallback(() => {
    stop();
    setActiveTrack(null);
    setDuration(0);
  }, [stop]);

  const seek = useCallback((ratio: number) => {
    const audio = audioRef.current;
    if (!audio || !Number.isFinite(audio.duration) || audio.duration <= 0) return;
    const clamped = Math.max(0, Math.min(1, ratio));
    audio.currentTime = clamped * audio.duration;
    setCurrentTime(audio.currentTime);
    setProgress(clamped);
  }, []);

  const toggleTrack = useCallback(
    (item: BeatmapsetItem) => {
      const audio = audioRef.current;
      if (!audio) return;

      if (activeTrack?.id === item.id) {
        if (isPlaying) {
          audio.pause();
          setIsPlaying(false);
        } else {
          audio.play().then(() => setIsPlaying(true)).catch(() => setIsPlaying(false));
        }
        return;
      }

      const url = item.previewUrl || `https://b.ppy.sh/preview/${item.id}.mp3`;
      audio.pause();
      audio.src = url;
      audio.currentTime = 0;
      audio.volume = Math.max(0, Math.min(1, volume));
      setActiveTrack(item);
      setProgress(0);
      setCurrentTime(0);
      setDuration(0);
      audio.play().then(() => setIsPlaying(true)).catch(() => setIsPlaying(false));
    },
    [activeTrack?.id, isPlaying, volume]
  );

  const setVolume = useCallback(
    (nextVol: number) => {
      const clamped = Math.max(0, Math.min(1, nextVol));
      setVolumeState(clamped);
      if (audioRef.current) {
        audioRef.current.volume = clamped;
      }
      onVolumeCommit?.(clamped);
    },
    [onVolumeCommit]
  );

  return {
    activeTrack,
    isPlaying,
    progress,
    currentTime,
    duration,
    volume,
    toggleTrack,
    seek,
    stop,
    dismiss,
    setVolume,
  };
}
