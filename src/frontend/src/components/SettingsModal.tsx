import React, { useEffect, useState } from 'react';
import {
  Activity,
  AlertTriangle,
  CloudDownload,
  Download,
  ExternalLink,
  FolderOpen,
  Keyboard,
  Loader2,
  Lock,
  Monitor,
  Move,
  Palette,
  RefreshCw,
  Rocket,
  RotateCcw,
  Save,
  Settings2,
  ShieldAlert,
  ShieldCheck,
  Trash2,
  Users,
  X,
} from 'lucide-react';
import type { AppSettings, HostStatus, TosuReleaseInfo } from '../types/api';
import { TRANSLATIONS } from '../i18n/translations';
import { hostBridge } from '../services/hostBridge';

interface SettingsModalProps {
  open: boolean;
  settings: AppSettings;
  status: HostStatus;
  onSave: (next: AppSettings) => Promise<void>;
  onLibraryRefreshed: (ownedIds: number[] | null, status: HostStatus, settings?: AppSettings) => void;
  onClose: () => void;
}

type SettingsTab = 'appearance' | 'hud' | 'downloads' | 'system';

const ACCENT_SWATCHES = [
  { name: 'osu! Pink', hue: 333 },
  { name: 'Coral Red', hue: 352 },
  { name: 'Amber Gold', hue: 36 },
  { name: 'Emerald', hue: 148 },
  { name: 'Cyan', hue: 192 },
  { name: 'Cobalt', hue: 220 },
  { name: 'Lazer Violet', hue: 272 },
];

const PillToggle: React.FC<{
  checked: boolean;
  onChange: (next: boolean) => void;
  label: string;
  sublabel?: string;
}> = ({ checked, onChange, label, sublabel }) => (
  <button
    type="button"
    role="switch"
    aria-checked={checked}
    onClick={() => onChange(!checked)}
    className="w-full flex items-center justify-between gap-3 bg-osu-bg/70 hover:bg-osu-bg/90 border border-white/10 rounded-xl p-3 text-left transition-colors"
  >
    <div className="min-w-0">
      <div className="text-xs font-semibold text-white/95">{label}</div>
      {sublabel && <div className="text-[10.5px] text-white/50 mt-0.5">{sublabel}</div>}
    </div>
    <span
      className={`relative shrink-0 w-9 h-5 rounded-full transition-colors duration-150 ${
        checked ? 'bg-osu-accent' : 'bg-white/15'
      }`}
    >
      <span
        className={`absolute top-0.5 left-0.5 w-4 h-4 rounded-full bg-white shadow transition-transform duration-150 ${
          checked ? 'translate-x-4' : 'translate-x-0'
        }`}
      />
    </span>
  </button>
);

export const SettingsModal: React.FC<SettingsModalProps> = ({
  open,
  settings,
  status,
  onSave,
  onLibraryRefreshed,
  onClose,
}) => {
  const [draft, setDraft] = useState<AppSettings>(settings);
  const [activeTab, setActiveTab] = useState<SettingsTab>('appearance');
  const [recordingHotkey, setRecordingHotkey] = useState(false);
  const [recordingHudHotkey, setRecordingHudHotkey] = useState(false);
  const [heldMods, setHeldMods] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);
  const [checkingTosuUpdate, setCheckingTosuUpdate] = useState(false);
  const [installingTosuUpdate, setInstallingTosuUpdate] = useState(false);
  const [tosuRelease, setTosuRelease] = useState<TosuReleaseInfo | null>(null);
  const [tosuUpdateMsg, setTosuUpdateMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [launchBusy, setLaunchBusy] = useState<'shortcut' | 'task' | null>(null);
  const [launchMsg, setLaunchMsg] = useState<{ ok: boolean; text: string } | null>(null);

  useEffect(() => {
    if (open) {
      setDraft(settings);
      setRecordingHotkey(false);
      setRecordingHudHotkey(false);
      setHeldMods([]);
      setLaunchMsg(null);
      hostBridge.getLaunchStatus().then((res) => {
        if (res?.status) {
          onLibraryRefreshed(null, res.status);
        }
      }).catch(() => {});
    }
  }, [open, settings]);

  useEffect(() => {
    if (open) {
      document.documentElement.style.setProperty('--osu-hue', String(draft.accentHue));
    }
  }, [draft.accentHue, open]);

  if (!open) return null;

  const t = TRANSLATIONS[draft.language];

  const handleHotkeyKeyDown = (e: React.KeyboardEvent<HTMLButtonElement>) => {
    if (!recordingHotkey) return;
    e.preventDefault();
    e.stopPropagation();

    if (e.key === 'Escape') {
      setRecordingHotkey(false);
      setHeldMods([]);
      return;
    }

    const mods: string[] = [];
    if (e.ctrlKey) mods.push('Ctrl');
    if (e.altKey) mods.push('Alt');
    if (e.shiftKey) mods.push('Shift');

    if (['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) {
      setHeldMods(mods);
      return;
    }

    let keyName = e.key;
    if (keyName === ' ') keyName = 'Space';
    else if (keyName.length === 1) keyName = keyName.toUpperCase();

    const isFnOrNav =
      /^F([1-9]|1[0-2])$/.test(keyName) ||
      ['Insert', 'Home', 'End', 'PageUp', 'PageDown'].includes(keyName);
    if (mods.length === 0 && !isFnOrNav) return;

    setDraft((prev) => ({ ...prev, hotkey: [...mods, keyName].join('+') }));
    setRecordingHotkey(false);
    setHeldMods([]);
  };

  const handleHudHotkeyKeyDown = (e: React.KeyboardEvent<HTMLButtonElement>) => {
    if (!recordingHudHotkey) return;
    e.preventDefault();
    e.stopPropagation();

    if (e.key === 'Escape') {
      setRecordingHudHotkey(false);
      setHeldMods([]);
      return;
    }

    const mods: string[] = [];
    if (e.ctrlKey) mods.push('Ctrl');
    if (e.altKey) mods.push('Alt');
    if (e.shiftKey) mods.push('Shift');

    if (['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) {
      setHeldMods(mods);
      return;
    }

    let keyName = e.key;
    if (keyName === ' ') keyName = 'Space';
    else if (keyName.length === 1) keyName = keyName.toUpperCase();

    const isFnOrNav =
      /^F([1-9]|1[0-2])$/.test(keyName) ||
      ['Insert', 'Home', 'End', 'PageUp', 'PageDown'].includes(keyName);
    if (mods.length === 0 && !isFnOrNav) return;

    setDraft((prev) => ({ ...prev, liveHudToggleHotkey: [...mods, keyName].join('+') }));
    setRecordingHudHotkey(false);
    setHeldMods([]);
  };

  const handleToggleHudDragUnlock = async () => {
    const nextUnlocked = !status.liveHudDragUnlocked;
    // Persist current HUD toggles before unlocking drag so user sees accurate HUD size
    await onSave(draft);
    const res = await hostBridge.setHudDragUnlock(nextUnlocked);
    if (res?.status) {
      onLibraryRefreshed(null, res.status);
    }
    if (nextUnlocked) {
      onClose();
    }
  };

  const handleBrowseOsuFolder = async () => {
    const res = await hostBridge.browseOsuFolder();
    if (res?.selected && res.settings && res.status) {
      setDraft((prev) => ({ ...prev, osuDirectory: res.selected! }));
      onLibraryRefreshed(res.ownedIds ?? [], res.status, res.settings);
    }
  };

  const handleRescan = async () => {
    const res = await hostBridge.rescanLibrary();
    if (res) {
      onLibraryRefreshed(res.ownedIds, res.status);
    }
  };

  const handleBrowseTosu = async () => {
    const res = await hostBridge.browseTosuExecutable();
    if (res?.selected && res.settings && res.status) {
      setDraft((prev) => ({ ...prev, tosuExecutablePath: res.selected! }));
      onLibraryRefreshed(null, res.status, res.settings);
    }
  };

  const handleRestartTosu = async () => {
    const res = await hostBridge.restartTosu();
    if (res?.status) {
      onLibraryRefreshed(null, res.status);
    }
  };

  const handleBrowseLazerExe = async () => {
    const res = await hostBridge.browseLazerExecutable();
    if (res?.selected && res.settings && res.status) {
      setDraft((p) => ({ ...p, lazerExecutablePath: res.selected! }));
      onLibraryRefreshed(null, res.status, res.settings);
    }
  };

  const handleCreateShortcut = async () => {
    setLaunchBusy('shortcut');
    setLaunchMsg(null);
    try {
      const res = await hostBridge.createLaunchShortcut(true);
      if (res) {
        setLaunchMsg({ ok: res.success, text: res.message });
        if (res.settings) {
          setDraft((p) => ({
            ...p,
            startWithWindows: res.settings!.startWithWindows,
            autoExitWithOsu: res.settings!.autoExitWithOsu,
          }));
        }
        if (res.status) {
          onLibraryRefreshed(null, res.status, res.settings);
        }
      }
    } catch (err) {
      setLaunchMsg({ ok: false, text: err instanceof Error ? err.message : 'Shortcut creation failed' });
    } finally {
      setLaunchBusy(null);
    }
  };

  const handleRemoveShortcut = async () => {
    setLaunchBusy('shortcut');
    setLaunchMsg(null);
    try {
      const res = await hostBridge.removeLaunchShortcut();
      if (res) {
        setLaunchMsg({ ok: res.success, text: res.message });
        if (res.status) {
          onLibraryRefreshed(null, res.status);
        }
      }
    } catch (err) {
      setLaunchMsg({ ok: false, text: err instanceof Error ? err.message : 'Shortcut removal failed' });
    } finally {
      setLaunchBusy(null);
    }
  };

  const handleToggleTaskTrigger = async (enabled: boolean) => {
    setLaunchBusy('task');
    setLaunchMsg(null);
    try {
      const res = await hostBridge.setLaunchTaskTrigger(enabled, true);
      if (res) {
        setLaunchMsg({ ok: res.success, text: res.message });
        if (res.settings) {
          setDraft((p) => ({
            ...p,
            startWithWindows: res.settings!.startWithWindows,
            autoExitWithOsu: res.settings!.autoExitWithOsu,
          }));
        }
        if (res.status) {
          onLibraryRefreshed(null, res.status, res.settings);
        }
      }
    } catch (err) {
      setLaunchMsg({ ok: false, text: err instanceof Error ? err.message : 'Task Scheduler setup failed' });
    } finally {
      setLaunchBusy(null);
    }
  };

  const handleCheckTosuUpdate = async () => {
    setCheckingTosuUpdate(true);
    setTosuUpdateMsg(null);
    try {
      const info = await hostBridge.checkTosuUpdate();
      setTosuRelease(info);
      if (info?.error) {
        setTosuUpdateMsg({ ok: false, text: info.error });
      }
    } catch (err) {
      setTosuUpdateMsg({ ok: false, text: err instanceof Error ? err.message : 'Check failed' });
    } finally {
      setCheckingTosuUpdate(false);
    }
  };

  const handleInstallTosuUpdate = async () => {
    setInstallingTosuUpdate(true);
    setTosuUpdateMsg(null);
    try {
      const res = await hostBridge.installTosuUpdate();
      if (res?.result) {
        setTosuUpdateMsg({ ok: res.result.success, text: res.result.message });
        if (res.result.success && res.settings && res.status) {
          setDraft((p) => ({ ...p, tosuExecutablePath: res.settings!.tosuExecutablePath }));
          onLibraryRefreshed(null, res.status, res.settings);
          setTosuRelease((prev) =>
            prev ? { ...prev, currentVersion: res.result.installedVersion, updateAvailable: false } : prev
          );
        } else if (res.status) {
          onLibraryRefreshed(null, res.status);
        }
      }
    } catch (err) {
      setTosuUpdateMsg({ ok: false, text: err instanceof Error ? err.message : 'Update failed' });
    } finally {
      setInstallingTosuUpdate(false);
    }
  };

  const handleSave = async () => {
    setSaving(true);
    try {
      await onSave(draft);
      onClose();
    } finally {
      setSaving(false);
    }
  };

  const handleCancel = () => {
    document.documentElement.style.setProperty('--osu-hue', String(settings.accentHue));
    onClose();
  };

  const navItems: { id: SettingsTab; label: string; icon: React.ReactNode }[] = [
    { id: 'appearance', label: t.secGeneral, icon: <Palette className="w-4 h-4" /> },
    { id: 'hud', label: 'Live PP HUD', icon: <Activity className="w-4 h-4" /> },
    { id: 'downloads', label: t.secDownload, icon: <Download className="w-4 h-4" /> },
    { id: 'system', label: t.secSystem, icon: <Settings2 className="w-4 h-4" /> },
  ];

  const corners: { id: AppSettings['liveHudPosition']; label: string; posCls: string }[] = [
    { id: 'TopLeft', label: 'TL', posCls: 'top-2 left-2' },
    { id: 'TopRight', label: 'TR', posCls: 'top-2 right-2' },
    { id: 'BottomLeft', label: 'BL', posCls: 'bottom-2 left-2' },
    { id: 'BottomRight', label: 'BR', posCls: 'bottom-2 right-2' },
  ];

  return (
    <div
      onClick={handleCancel}
      className="fixed inset-0 z-50 bg-black/75 backdrop-blur-md animate-backdrop-in flex items-center justify-center p-4"
    >
      <div
        onClick={(e) => e.stopPropagation()}
        className="w-full max-w-3xl h-[560px] max-h-[88vh] flex flex-col rounded-2xl overflow-hidden bg-osu-surface/[0.98] border border-white/15 ring-1 ring-osu-accent/20 shadow-osu-modal animate-osu-in"
      >
        {/* Header */}
        <div className="px-5 py-3.5 border-b border-white/10 flex items-center justify-between shrink-0">
          <h2 className="text-sm font-extrabold text-white">{t.settingsTitle}</h2>
          <button
            type="button"
            onClick={handleCancel}
            className="p-1.5 rounded-lg bg-black/35 text-white/70 hover:text-white border border-white/10"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* 2-Pane Sidebar + Content */}
        <div className="flex-1 flex overflow-hidden">
          <aside className="w-48 shrink-0 bg-osu-panel/90 border-r border-white/10 p-2.5 space-y-1">
            {navItems.map((item) => {
              const active = activeTab === item.id;
              return (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => setActiveTab(item.id)}
                  className={`w-full flex items-center gap-2.5 px-3 py-2.5 rounded-xl text-xs font-bold transition-all text-left ${
                    active
                      ? 'bg-osu-accentDim text-osu-accent border border-osu-accent/45'
                      : 'text-white/65 hover:text-white hover:bg-white/5 border border-transparent'
                  }`}
                >
                  {item.icon}
                  <span className="truncate">{item.label}</span>
                </button>
              );
            })}
          </aside>

          <div className="flex-1 overflow-y-auto p-5 space-y-4 text-xs">
            {activeTab === 'appearance' && (
              <>
                {/* Keycap Hotkey Recorder */}
                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                  <div className="flex items-center justify-between">
                    <label className="font-bold text-white/90">{t.hotkeyLabel}</label>
                    <button
                      type="button"
                      onClick={() => setDraft((p) => ({ ...p, hotkey: 'Alt+D' }))}
                      className="inline-flex items-center gap-1 text-[10.5px] text-white/50 hover:text-white"
                    >
                      <RotateCcw className="w-3 h-3" /> Reset
                    </button>
                  </div>

                  <button
                    type="button"
                    onClick={() => {
                      setRecordingHotkey(true);
                      setHeldMods([]);
                    }}
                    onBlur={() => {
                      setRecordingHotkey(false);
                      setHeldMods([]);
                    }}
                    onKeyDown={handleHotkeyKeyDown}
                    onKeyUp={() => setHeldMods([])}
                    className={`w-full flex items-center justify-between px-3 py-2.5 rounded-lg border transition-all ${
                      recordingHotkey
                        ? 'bg-osu-accentDim border-osu-accent text-osu-accent ring-2 ring-osu-accent/30'
                        : 'bg-osu-surface border-white/12 text-white hover:border-osu-accent/60'
                    }`}
                  >
                    <div className="flex items-center gap-1.5 flex-wrap">
                      {recordingHotkey ? (
                        heldMods.length > 0 ? (
                          <>
                            {heldMods.map((k) => (
                              <kbd
                                key={k}
                                className="px-1.5 py-0.5 rounded bg-osu-accent text-osu-bgDeep font-mono font-bold text-[11px]"
                              >
                                {k}
                              </kbd>
                            ))}
                            <span className="animate-pulse">+ ...</span>
                          </>
                        ) : (
                          <span className="font-semibold animate-pulse">{t.hotkeyPressPrompt}</span>
                        )
                      ) : (
                        draft.hotkey.split('+').map((k, idx) => (
                          <React.Fragment key={`${k}-${idx}`}>
                            {idx > 0 && <span className="text-white/40">+</span>}
                            <kbd className="px-2 py-0.5 rounded bg-osu-bg border border-white/20 border-b-2 text-[11px] font-mono font-bold text-white">
                              {k}
                            </kbd>
                          </React.Fragment>
                        ))
                      )}
                    </div>
                    <Keyboard className="w-4 h-4 opacity-70 shrink-0" />
                  </button>

                  {status.hotkeyError && (
                    <div className="text-[11px] text-amber-300 bg-amber-500/15 border border-amber-400/30 rounded-lg px-2.5 py-1.5">
                      ⚠ {status.hotkeyError}
                    </div>
                  )}
                </div>

                {/* Language */}
                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                  <label className="block font-bold text-white/90">{t.langLabel}</label>
                  <div className="grid grid-cols-2 gap-2">
                    {(['vi', 'en'] as const).map((code) => (
                      <button
                        key={code}
                        type="button"
                        onClick={() => setDraft((p) => ({ ...p, language: code }))}
                        className={`py-2 rounded-lg font-bold border transition-all ${
                          draft.language === code
                            ? 'bg-osu-accent text-osu-bgDeep border-osu-accent'
                            : 'bg-osu-surface text-white/75 border-white/10 hover:text-white'
                        }`}
                      >
                        {code === 'vi' ? 'Tiếng Việt' : 'English'}
                      </button>
                    ))}
                  </div>
                </div>

                {/* Curated Swatches + Rainbow Hue Slider */}
                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-3">
                  <div className="flex items-center justify-between">
                    <label className="font-bold text-white/90">{t.accentHueLabel}</label>
                    <span className="px-2 py-0.5 rounded-full bg-osu-accentDim text-osu-accent font-extrabold tabular-nums text-[11px]">
                      {draft.accentHue}°
                    </span>
                  </div>

                  <div className="flex items-center gap-2.5 flex-wrap">
                    {ACCENT_SWATCHES.map((sw) => {
                      const active = Math.abs(draft.accentHue - sw.hue) <= 4;
                      return (
                        <button
                          key={sw.name}
                          type="button"
                          title={sw.name}
                          onClick={() => setDraft((p) => ({ ...p, accentHue: sw.hue }))}
                          className={`w-6 h-6 rounded-full transition-transform hover:scale-110 ${
                            active ? 'ring-2 ring-white ring-offset-2 ring-offset-osu-bg scale-110' : ''
                          }`}
                          style={{ backgroundColor: `hsl(${sw.hue} 86% 65%)` }}
                        />
                      );
                    })}
                  </div>

                  <input
                    type="range"
                    min={0}
                    max={360}
                    value={draft.accentHue}
                    onChange={(e) => setDraft((p) => ({ ...p, accentHue: Number(e.target.value) }))}
                    className="w-full hue-slider"
                  />
                </div>

                {/* Floating Handle */}
                <div className="space-y-2">
                  <PillToggle
                    checked={draft.showFloatingHandle}
                    onChange={(v) => setDraft((p) => ({ ...p, showFloatingHandle: v }))}
                    label={t.floatingHandleLabel}
                  />
                  {draft.showFloatingHandle && (
                    <div className="grid grid-cols-2 gap-2 pl-2">
                      {(['left', 'right'] as const).map((side) => (
                        <button
                          key={side}
                          type="button"
                          onClick={() => setDraft((p) => ({ ...p, floatingHandleSide: side }))}
                          className={`py-1.5 rounded-lg font-semibold border transition-all ${
                            draft.floatingHandleSide === side
                              ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                              : 'bg-osu-bg/60 text-white/65 border-white/10 hover:text-white'
                          }`}
                        >
                          {side === 'left' ? t.sideLeft : t.sideRight}
                        </button>
                      ))}
                    </div>
                  )}
                </div>
              </>
            )}

            {activeTab === 'hud' && (
              <>
                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 flex flex-wrap items-center justify-between gap-2">
                  <span
                    className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-[11px] font-bold border ${
                      status.telemetryConnected
                        ? 'bg-emerald-500/20 text-emerald-300 border-emerald-400/50'
                        : status.tosuManagedByApp
                          ? 'bg-sky-500/20 text-sky-200 border-sky-400/45'
                          : status.tosuWaitingForOsu
                            ? 'bg-sky-500/15 text-sky-200 border-sky-400/40'
                            : 'bg-amber-500/15 text-amber-300 border-amber-400/40'
                    }`}
                  >
                    <span
                      className={`w-2 h-2 rounded-full ${
                        status.telemetryConnected
                          ? 'bg-emerald-400 animate-pulse-glow'
                          : status.tosuManagedByApp
                            ? 'bg-sky-400 animate-pulse'
                            : status.tosuWaitingForOsu
                              ? 'bg-sky-400'
                              : 'bg-amber-400'
                      }`}
                    />
                    {status.telemetryConnected
                      ? `${t.hudConnected} (${status.telemetrySource || 'tosu'}${
                          status.tosuManagedByApp ? ` · ${t.hudManagedBadge}` : ''
                        })`
                      : status.tosuManagedByApp
                        ? `${t.hudManagedBadge}...`
                        : status.tosuWaitingForOsu
                          ? t.hudWaitingOsu
                          : t.hudDisconnected}
                  </span>

                  <button
                    type="button"
                    onClick={() => hostBridge.openExternalUrl('https://github.com/tosuapp/tosu/releases/latest')}
                    className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg text-[11px] font-bold bg-osu-surface hover:bg-osu-cardHover text-white border border-white/12"
                  >
                    <ExternalLink className="w-3.5 h-3.5" />
                    <span>{t.hudDownloadTosu}</span>
                  </button>
                </div>

                <PillToggle
                  checked={draft.liveHudEnabled}
                  onChange={(v) => setDraft((p) => ({ ...p, liveHudEnabled: v }))}
                  label={t.hudEnableLabel}
                  sublabel={t.hudSafeNote}
                />

                {draft.liveHudEnabled && (
                  <div className="space-y-3">
                    <PillToggle
                      checked={draft.autoManageTosu}
                      onChange={(v) => setDraft((p) => ({ ...p, autoManageTosu: v }))}
                      label={t.hudAutoManageTosu}
                      sublabel={t.hudAutoManageTosuSub}
                    />

                    {draft.autoManageTosu && (
                      <PillToggle
                        checked={draft.onlyRunTosuWithOsu !== false}
                        onChange={(v) => setDraft((p) => ({ ...p, onlyRunTosuWithOsu: v }))}
                        label={t.hudOnlyRunWithOsu}
                        sublabel={t.hudOnlyRunWithOsuSub}
                      />
                    )}

                    {draft.autoManageTosu && (
                      <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3 space-y-2">
                        <label className="block font-bold text-white/85">{t.hudTosuPathLabel}</label>
                        <div className="flex items-center gap-2">
                          <div className="flex-1 bg-osu-surface px-2.5 py-1.5 rounded-lg border border-white/12 text-white/80 truncate select-text text-[11px]">
                            {draft.tosuExecutablePath || status.resolvedTosuPath || t.hudTosuNotFound}
                          </div>
                          <button
                            type="button"
                            onClick={handleBrowseTosu}
                            className="flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-osu-card hover:bg-osu-cardHover text-white font-bold border border-white/12 shrink-0 text-[11px]"
                          >
                            <FolderOpen className="w-3.5 h-3.5" />
                            <span>{t.hudTosuBrowse}</span>
                          </button>
                          <button
                            type="button"
                            onClick={handleRestartTosu}
                            title={t.hudTosuRestart}
                            className="p-1.5 rounded-lg bg-osu-card hover:bg-osu-cardHover text-white border border-white/12 shrink-0"
                          >
                            <RefreshCw className="w-3.5 h-3.5" />
                          </button>
                        </div>
                        {status.tosuError && (
                          <div className="text-[11px] text-amber-300 bg-amber-500/15 border border-amber-400/30 rounded-lg px-2.5 py-1">
                            ⚠ {status.tosuError}
                          </div>
                        )}

                        {/* 1-Click GitHub tosu.exe Auto-Updater */}
                        <div className="pt-2 border-t border-white/8 space-y-2">
                          <div className="flex flex-wrap items-center justify-between gap-2">
                            <div className="text-[11px] text-white/80 font-semibold">
                              <span>{t.tosuUpdateTitle}</span>
                              {status.tosuVersion && (
                                <span className="ml-1.5 px-1.5 py-0.5 rounded bg-white/10 text-[10px] font-extrabold text-osu-accent">
                                  {status.tosuVersion}
                                </span>
                              )}
                            </div>
                            <div className="flex items-center gap-1.5">
                              <button
                                type="button"
                                disabled={checkingTosuUpdate || installingTosuUpdate}
                                onClick={handleCheckTosuUpdate}
                                className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-osu-surface hover:bg-osu-cardHover text-white font-bold border border-white/12 text-[10.5px] disabled:opacity-50"
                              >
                                {checkingTosuUpdate ? (
                                  <Loader2 className="w-3 h-3 animate-spin" />
                                ) : (
                                  <RefreshCw className="w-3 h-3" />
                                )}
                                <span>{t.tosuUpdateCheckBtn}</span>
                              </button>
                              <button
                                type="button"
                                disabled={installingTosuUpdate || checkingTosuUpdate}
                                onClick={handleInstallTosuUpdate}
                                className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep font-extrabold text-[10.5px] disabled:opacity-50"
                              >
                                {installingTosuUpdate ? (
                                  <Loader2 className="w-3 h-3 animate-spin" />
                                ) : (
                                  <CloudDownload className="w-3 h-3" />
                                )}
                                <span>{installingTosuUpdate ? t.tosuUpdating : t.tosuUpdateInstallBtn}</span>
                              </button>
                            </div>
                          </div>

                          {tosuRelease && !tosuRelease.error && (
                            <div
                              className={`text-[10.5px] rounded-lg px-2.5 py-1.5 border ${
                                tosuRelease.updateAvailable
                                  ? 'bg-sky-500/15 border-sky-400/40 text-sky-200'
                                  : 'bg-emerald-500/12 border-emerald-400/35 text-emerald-200'
                              }`}
                            >
                              {tosuRelease.updateAvailable
                                ? `${t.tosuUpdateAvailable}: ${tosuRelease.latestVersion} (${tosuRelease.assetName || 'windows zip'})`
                                : `${t.tosuUpdateUpToDate} (${tosuRelease.latestVersion})`}
                            </div>
                          )}

                          {tosuUpdateMsg && (
                            <div
                              className={`text-[10.5px] rounded-lg px-2.5 py-1.5 border ${
                                tosuUpdateMsg.ok
                                  ? 'bg-emerald-500/15 border-emerald-400/40 text-emerald-200'
                                  : 'bg-rose-500/15 border-rose-400/40 text-rose-200'
                              }`}
                            >
                              {tosuUpdateMsg.text}
                            </div>
                          )}
                        </div>
                      </div>
                    )}

                    <PillToggle
                      checked={draft.liveHudShowTitle ?? true}
                      onChange={(v) => setDraft((p) => ({ ...p, liveHudShowTitle: v }))}
                      label={t.hudShowTitleLabel}
                    />
                    <PillToggle
                      checked={draft.liveHudShowPp}
                      onChange={(v) => setDraft((p) => ({ ...p, liveHudShowPp: v }))}
                      label={t.hudShowPpLabel}
                    />
                    <PillToggle
                      checked={draft.liveHudShowHits}
                      onChange={(v) => setDraft((p) => ({ ...p, liveHudShowHits: v }))}
                      label={t.hudShowHitsLabel}
                    />
                    <PillToggle
                      checked={draft.liveHudShowStrainGraph}
                      onChange={(v) => setDraft((p) => ({ ...p, liveHudShowStrainGraph: v }))}
                      label={t.hudShowStrainLabel}
                    />
                    <PillToggle
                      checked={draft.liveHudShowHitError}
                      onChange={(v) => setDraft((p) => ({ ...p, liveHudShowHitError: v }))}
                      label={t.hudShowHitErrorLabel}
                    />
                    <PillToggle
                      checked={draft.liveHudShowInMenu}
                      onChange={(v) => setDraft((p) => ({ ...p, liveHudShowInMenu: v }))}
                      label={t.hudShowInMenuLabel}
                    />

                    {/* Quick Toggle Live HUD Hotkey (Alt+H) */}
                    <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                      <div className="flex items-center justify-between gap-2">
                        <label className="font-bold text-white/90">{t.hudToggleHotkeyLabel}</label>
                        <button
                          type="button"
                          onClick={() => setDraft((p) => ({ ...p, liveHudToggleHotkey: 'Alt+H' }))}
                          className="inline-flex items-center gap-1 text-[10.5px] text-white/50 hover:text-white shrink-0"
                        >
                          <RotateCcw className="w-3 h-3" /> Reset
                        </button>
                      </div>

                      <div className="flex items-center gap-2">
                        <button
                          type="button"
                          onClick={() => {
                            setRecordingHudHotkey(true);
                            setHeldMods([]);
                          }}
                          onBlur={() => {
                            setRecordingHudHotkey(false);
                            setHeldMods([]);
                          }}
                          onKeyDown={handleHudHotkeyKeyDown}
                          onKeyUp={() => setHeldMods([])}
                          className={`flex-1 flex items-center justify-between px-3 py-2 rounded-lg border transition-all ${
                            recordingHudHotkey
                              ? 'bg-osu-accentDim border-osu-accent text-osu-accent ring-2 ring-osu-accent/30'
                              : 'bg-osu-surface border-white/12 text-white hover:border-osu-accent/60'
                          }`}
                        >
                          <div className="flex items-center gap-1.5 flex-wrap">
                            {recordingHudHotkey ? (
                              heldMods.length > 0 ? (
                                <>
                                  {heldMods.map((k) => (
                                    <kbd
                                      key={k}
                                      className="px-1.5 py-0.5 rounded bg-osu-accent text-osu-bgDeep font-mono font-bold text-[11px]"
                                    >
                                      {k}
                                    </kbd>
                                  ))}
                                  <span className="animate-pulse">+ ...</span>
                                </>
                              ) : (
                                <span className="font-semibold animate-pulse">{t.hotkeyPressPrompt}</span>
                              )
                            ) : (
                              (draft.liveHudToggleHotkey || 'Alt+H').split('+').map((k, idx) => (
                                <React.Fragment key={`${k}-${idx}`}>
                                  {idx > 0 && <span className="text-white/40">+</span>}
                                  <kbd className="px-2 py-0.5 rounded bg-osu-bg border border-white/20 border-b-2 text-[11px] font-mono font-bold text-white">
                                    {k}
                                  </kbd>
                                </React.Fragment>
                              ))
                            )}
                          </div>
                          <Keyboard className="w-4 h-4 opacity-70 shrink-0" />
                        </button>

                        {status.liveHudQuickHidden && (
                          <button
                            type="button"
                            onClick={async () => {
                              const res = await hostBridge.toggleHudQuickVisibility();
                              if (res?.status) onLibraryRefreshed(null, res.status);
                            }}
                            className="px-2.5 py-2 rounded-lg bg-amber-500/20 text-amber-200 border border-amber-400/45 text-[10.5px] font-bold shrink-0"
                          >
                            {t.hudQuickHiddenBadge}
                          </button>
                        )}
                      </div>

                      {status.hudHotkeyError && (
                        <div className="text-[11px] text-amber-300 bg-amber-500/15 border border-amber-400/30 rounded-lg px-2.5 py-1.5">
                          ⚠ {status.hudHotkeyError}
                        </div>
                      )}
                    </div>

                    {/* Exclusive Fullscreen status advisory banner */}
                    {status.osuExclusiveFullscreen && (
                      <div
                        className={`rounded-xl border p-3 flex items-start gap-2.5 text-[11px] leading-relaxed ${
                          draft.liveHudMonitor === 'SecondaryMonitor' && (status.monitorCount ?? 1) > 1
                            ? 'bg-emerald-500/12 border-emerald-400/35 text-emerald-200'
                            : draft.tosuIngameOverlayEnabled
                              ? 'bg-sky-500/12 border-sky-400/35 text-sky-200'
                              : 'bg-amber-500/12 border-amber-400/40 text-amber-200'
                        }`}
                      >
                        <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
                        <div className="space-y-0.5">
                          <div className="font-extrabold">{t.hudFullscreenWarningTitle}</div>
                          <div className="opacity-90">
                            {draft.liveHudMonitor === 'SecondaryMonitor' && (status.monitorCount ?? 1) > 1
                              ? t.hudFullscreenSecondaryOk
                              : draft.tosuIngameOverlayEnabled
                                ? t.hudFullscreenIngameOk
                                : t.hudFullscreenWarningBody}
                          </div>
                        </div>
                      </div>
                    )}

                    {/* Zero-Touch Target Monitor Picker (supports 2nd Monitor while osu! runs Exclusive Fullscreen) */}
                    <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                      <div className="flex items-center justify-between gap-2">
                        <label className="font-bold text-white/90 inline-flex items-center gap-1.5">
                          <Monitor className="w-3.5 h-3.5 text-osu-accent" />
                          <span>{t.hudMonitorLabel}</span>
                        </label>
                        <span className="text-[10.5px] font-bold text-white/55">
                          {t.hudMonitorDetected}: {status.monitorCount ?? 1} {t.hudMonitorUnit}
                        </span>
                      </div>
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                        {(
                          [
                            { id: 'OsuMonitor', label: t.hudMonitorOsu, disabled: false },
                            {
                              id: 'SecondaryMonitor',
                              label: t.hudMonitorSecondary,
                              disabled: (status.monitorCount ?? 1) < 2,
                            },
                          ] as const
                        ).map((opt) => (
                          <button
                            key={opt.id}
                            type="button"
                            disabled={opt.disabled}
                            onClick={() => setDraft((p) => ({ ...p, liveHudMonitor: opt.id }))}
                            className={`px-3 py-2 rounded-lg text-[11px] font-bold border transition-all text-left ${
                              draft.liveHudMonitor === opt.id
                                ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                                : opt.disabled
                                  ? 'bg-osu-bg/35 text-white/30 border-white/5 cursor-not-allowed'
                                  : 'bg-osu-surface/80 text-white/75 border-white/10 hover:text-white'
                            }`}
                          >
                            {opt.label}
                          </button>
                        ))}
                      </div>
                      {(status.monitorCount ?? 1) < 2 && (
                        <div className="text-[10.5px] text-white/45">{t.hudMonitorNeedTwo}</div>
                      )}
                    </div>

                    {/* Visual 16:9 4-Corner HUD Position Picker */}
                    <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 grid grid-cols-1 sm:grid-cols-2 gap-4 items-center">
                      <div className="space-y-1.5">
                        <label className="block font-bold text-white/90">{t.hudPositionLabel}</label>
                        <div className="relative aspect-video w-full max-w-[220px] rounded-xl bg-osu-bgDeep border border-white/15 overflow-hidden">
                          {/* Subtle osu! circle playfield visual cue */}
                          <div className="absolute inset-0 flex items-center justify-center pointer-events-none">
                            <div className="w-14 h-14 rounded-full border border-white/10" />
                          </div>
                          {corners.map((c) => {
                            const active = draft.liveHudPosition === c.id;
                            return (
                              <button
                                key={c.id}
                                type="button"
                                onClick={() => setDraft((p) => ({ ...p, liveHudPosition: c.id }))}
                                className={`absolute ${c.posCls} px-2 py-1 rounded-md text-[10px] font-extrabold transition-all ${
                                  active
                                    ? 'bg-osu-accent text-osu-bgDeep shadow-osu-glow scale-105'
                                    : 'bg-white/5 text-white/50 border border-dashed border-white/20 hover:border-osu-accent/60 hover:text-white'
                                }`}
                              >
                                {active ? '★ PP' : c.label}
                              </button>
                            );
                          })}
                          {draft.liveHudPosition === 'Custom' && (
                            <span
                              style={{
                                left: `${Math.round(draft.liveHudCustomXRatio * 74 + 4)}%`,
                                top: `${Math.round(draft.liveHudCustomYRatio * 72 + 4)}%`,
                              }}
                              className="absolute px-1.5 py-0.5 rounded-md bg-osu-accent text-osu-bgDeep text-[9.5px] font-extrabold shadow-osu-glow pointer-events-none"
                            >
                              ★ Custom
                            </span>
                          )}
                        </div>

                        <div className="flex flex-wrap items-center gap-2 pt-1">
                          <button
                            type="button"
                            onClick={handleToggleHudDragUnlock}
                            className={`inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-[11px] font-extrabold border transition-all ${
                              status.liveHudDragUnlocked
                                ? 'bg-amber-400 text-osu-bgDeep border-amber-300'
                                : 'bg-osu-accentDim hover:bg-osu-accent/30 text-osu-accent border-osu-accent/50'
                            }`}
                          >
                            {status.liveHudDragUnlocked ? (
                              <>
                                <Lock className="w-3.5 h-3.5" />
                                <span>{t.hudDragLockBtn}</span>
                              </>
                            ) : (
                              <>
                                <Move className="w-3.5 h-3.5" />
                                <span>{t.hudDragUnlockBtn}</span>
                              </>
                            )}
                          </button>
                          {draft.liveHudPosition === 'Custom' && (
                            <span className="text-[10px] font-bold text-osu-accent">{t.hudDragCustomBadge}</span>
                          )}
                        </div>
                      </div>

                      <div className="space-y-3">
                        <div className="space-y-1">
                          <div className="flex justify-between">
                            <label className="font-bold text-white/85">{t.hudOpacityLabel}</label>
                            <span className="text-osu-accent font-extrabold tabular-nums">
                              {Math.round(draft.liveHudOpacity * 100)}%
                            </span>
                          </div>
                          <input
                            type="range"
                            min={0.35}
                            max={1}
                            step={0.05}
                            value={draft.liveHudOpacity}
                            onChange={(e) => setDraft((p) => ({ ...p, liveHudOpacity: Number(e.target.value) }))}
                            className="w-full accent-[hsl(var(--osu-hue),85%,64%)]"
                          />
                        </div>

                        <div className="space-y-1">
                          <label className="block font-bold text-white/85">{t.hudEndpointLabel}</label>
                          <input
                            type="text"
                            value={draft.telemetryEndpoint}
                            onChange={(e) => setDraft((p) => ({ ...p, telemetryEndpoint: e.target.value }))}
                            placeholder="http://127.0.0.1:24050"
                            className="w-full bg-osu-surface px-2.5 py-1.5 rounded-lg border border-white/12 focus:border-osu-accent text-white outline-none select-text"
                          />
                        </div>
                      </div>
                    </div>

                    {/* Advanced Opt-In: tosu In-Game Overlay for Exclusive Fullscreen (Off by default) */}
                    <div className="rounded-xl bg-amber-500/[0.07] border border-amber-400/30 p-3.5 space-y-2.5">
                      <div className="flex items-start justify-between gap-3">
                        <div className="flex items-start gap-2 min-w-0">
                          <ShieldAlert className="w-4 h-4 text-amber-300 shrink-0 mt-0.5" />
                          <div className="min-w-0">
                            <div className="font-bold text-amber-100">{t.hudIngameToggleLabel}</div>
                            <div className="text-[10.5px] text-amber-200/80 mt-0.5 leading-relaxed">
                              {t.hudIngameToggleWarn}
                            </div>
                          </div>
                        </div>
                        <button
                          type="button"
                          role="switch"
                          aria-checked={draft.tosuIngameOverlayEnabled}
                          onClick={() =>
                            setDraft((p) => ({ ...p, tosuIngameOverlayEnabled: !p.tosuIngameOverlayEnabled }))
                          }
                          className={`relative w-10 h-5 rounded-full transition-colors shrink-0 border mt-0.5 ${
                            draft.tosuIngameOverlayEnabled
                              ? 'bg-amber-400 border-amber-300'
                              : 'bg-osu-bgDeep border-white/20'
                          }`}
                        >
                          <span
                            className={`absolute top-0.5 w-3.5 h-3.5 rounded-full bg-white shadow transition-transform ${
                              draft.tosuIngameOverlayEnabled ? 'translate-x-5' : 'translate-x-0.5'
                            }`}
                          />
                        </button>
                      </div>

                      {draft.tosuIngameOverlayEnabled && (
                        <div className="rounded-lg bg-black/30 border border-white/10 p-2.5 space-y-2 text-[11px] text-white/85">
                          <div className="space-y-1 text-white/80 leading-relaxed">
                            <div>{t.hudIngameGuideStep1}</div>
                            <div>{t.hudIngameGuideStep2}</div>
                          </div>
                          <div className="flex flex-wrap items-center gap-2 pt-0.5">
                            <button
                              type="button"
                              onClick={() =>
                                hostBridge.openExternalUrl(draft.telemetryEndpoint || 'http://127.0.0.1:24050')
                              }
                              className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-osu-surface hover:bg-osu-cardHover text-white font-bold border border-white/15"
                            >
                              <ExternalLink className="w-3 h-3" />
                              <span>{t.hudOpenTosuDashboard}</span>
                            </button>
                            {status.tosuIngameOverlayUrl && (
                              <button
                                type="button"
                                onClick={() => hostBridge.openExternalUrl(status.tosuIngameOverlayUrl!)}
                                className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-osu-accentDim hover:bg-osu-accent/30 text-osu-accent font-bold border border-osu-accent/40"
                              >
                                <ExternalLink className="w-3 h-3" />
                                <span>{t.hudPreviewIngameHud}</span>
                              </button>
                            )}
                          </div>
                        </div>
                      )}
                    </div>
                  </div>
                )}
              </>
            )}

            {activeTab === 'downloads' && (
              <>
                {status.edition === 'lazer' ? (
                  <div className="rounded-xl bg-osu-accentDim/40 border border-osu-accent/35 p-3.5 text-[11.5px] text-white/85 leading-relaxed">
                    <div className="font-extrabold text-osu-accent mb-1">osu!lazer IPC Auto-Import</div>
                    <div>{t.lazerImportNote}</div>
                  </div>
                ) : (
                  <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                    <label className="block font-bold text-white/90">{t.importModeLabel}</label>
                    <div className="grid grid-cols-1 gap-2">
                      {(
                        [
                          { id: 'InstantSmart', label: t.importInstantSmart },
                          { id: 'SilentSongs', label: t.importSilentSongs },
                        ] as const
                      ).map((opt) => (
                        <button
                          key={opt.id}
                          type="button"
                          onClick={() => setDraft((p) => ({ ...p, importMode: opt.id }))}
                          className={`text-left p-2.5 rounded-lg border font-semibold transition-all ${
                            draft.importMode === opt.id
                              ? 'bg-osu-accentDim border-osu-accent/70 text-white'
                              : 'bg-osu-surface/60 border-white/10 text-white/70 hover:text-white'
                          }`}
                        >
                          {opt.label}
                        </button>
                      ))}
                    </div>
                  </div>
                )}

                <PillToggle
                  checked={draft.defaultNoVideo}
                  onChange={(v) => setDraft((p) => ({ ...p, defaultNoVideo: v }))}
                  label={t.defaultNoVideoLabel}
                />

                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 grid grid-cols-1 sm:grid-cols-2 gap-3.5">
                  <div className="space-y-1.5">
                    <label className="block font-bold text-white/90">{t.preferredMirrorLabel}</label>
                    <select
                      value={draft.preferredMirror}
                      onChange={(e) =>
                        setDraft((p) => ({
                          ...p,
                          preferredMirror: e.target.value as AppSettings['preferredMirror'],
                        }))
                      }
                      className="w-full bg-osu-surface text-white px-2.5 py-2 rounded-lg border border-white/12 outline-none"
                    >
                      <option value="auto">{t.mirrorAuto}</option>
                      <option value="osudirect">osu.direct</option>
                      <option value="sayobot">Sayobot</option>
                      <option value="beatconnect">BeatConnect (Download)</option>
                      <option value="nerinyan">Nerinyan</option>
                      <option value="catboy">Catboy (Mino)</option>
                    </select>
                  </div>

                  <div className="space-y-1.5">
                    <label className="block font-bold text-white/90">
                      {t.maxConcurrentLabel}: <span className="text-osu-accent">{draft.maxConcurrentDownloads}</span>
                    </label>
                    <input
                      type="range"
                      min={1}
                      max={5}
                      value={draft.maxConcurrentDownloads}
                      onChange={(e) => setDraft((p) => ({ ...p, maxConcurrentDownloads: Number(e.target.value) }))}
                      className="w-full accent-[hsl(var(--osu-hue),85%,64%)] mt-2"
                    />
                  </div>
                </div>

                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                  <label className="block font-bold text-white/90">{t.clipboardModeLabel}</label>
                  <div className="grid grid-cols-3 gap-1.5">
                    {(
                      [
                        { id: 'Toast', label: '1-Click Toast' },
                        { id: 'AutoDownload', label: 'Auto Download' },
                        { id: 'Off', label: 'Off' },
                      ] as const
                    ).map((opt) => (
                      <button
                        key={opt.id}
                        type="button"
                        onClick={() => setDraft((p) => ({ ...p, clipboardMode: opt.id }))}
                        className={`py-2 px-2 rounded-lg font-bold border transition-all ${
                          draft.clipboardMode === opt.id
                            ? 'bg-osu-accentDim text-osu-accent border-osu-accent/60'
                            : 'bg-osu-surface/60 text-white/65 border-white/10 hover:text-white'
                        }`}
                      >
                        {opt.label}
                      </button>
                    ))}
                  </div>
                </div>

                {/* Multiplayer Missing Beatmap Helper */}
                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                  <label className="font-bold text-white/90 inline-flex items-center gap-1.5">
                    <Users className="w-3.5 h-3.5 text-osu-accent" />
                    <span>{t.multiModeLabel}</span>
                  </label>
                  <div className="grid grid-cols-1 gap-1.5">
                    {(
                      [
                        { id: 'Toast', label: t.multiToast },
                        { id: 'AutoDownload', label: t.multiAuto },
                        { id: 'Off', label: t.multiOff },
                      ] as const
                    ).map((opt) => (
                      <button
                        key={opt.id}
                        type="button"
                        onClick={() => setDraft((p) => ({ ...p, multiplayerMode: opt.id }))}
                        className={`text-left px-3 py-2 rounded-lg font-semibold border transition-all ${
                          draft.multiplayerMode === opt.id
                            ? 'bg-osu-accentDim text-white border-osu-accent/65'
                            : 'bg-osu-surface/60 text-white/70 border-white/10 hover:text-white'
                        }`}
                      >
                        {opt.label}
                      </button>
                    ))}
                  </div>
                </div>
              </>
            )}

            {activeTab === 'system' && (
              <>
                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                  <label className="block font-bold text-white/90">{t.profileUsernameLabel}</label>
                  <input
                    type="text"
                    value={draft.osuUsername}
                    onChange={(e) => setDraft((p) => ({ ...p, osuUsername: e.target.value }))}
                    placeholder={t.profileUsernameAutoHint}
                    className="w-full bg-osu-surface px-3 py-2 rounded-lg border border-white/12 focus:border-osu-accent text-white placeholder-white/40 outline-none select-text"
                  />
                </div>

                <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                  <label className="block font-bold text-white/90">
                    {status.edition === 'lazer' ? t.lazerDataDirLabel : t.osuFolderLabel}
                  </label>
                  <div className="flex items-center gap-2">
                    <div className="flex-1 bg-osu-surface px-3 py-2 rounded-lg border border-white/12 text-white/80 truncate select-text">
                      {draft.osuDirectory || status.resolvedOsuDirectory || t.osuFolderNotFound}
                    </div>
                    <button
                      type="button"
                      onClick={handleBrowseOsuFolder}
                      className="flex items-center gap-1.5 px-3 py-2 rounded-lg bg-osu-card hover:bg-osu-cardHover text-white font-bold border border-white/12 shrink-0"
                    >
                      <FolderOpen className="w-3.5 h-3.5" />
                      <span>{t.browseFolder}</span>
                    </button>
                    <button
                      type="button"
                      onClick={handleRescan}
                      title={t.rescanSongs}
                      className="p-2 rounded-lg bg-osu-card hover:bg-osu-cardHover text-white border border-white/12 shrink-0"
                    >
                      <RefreshCw className="w-3.5 h-3.5" />
                    </button>
                  </div>
                </div>

                {status.edition === 'lazer' && (
                  <div className="rounded-xl bg-osu-bg/65 border border-white/10 p-3.5 space-y-2">
                    <label className="block font-bold text-white/90">{t.lazerExeLabel}</label>
                    <div className="flex items-center gap-2">
                      <div className="flex-1 bg-osu-surface px-3 py-2 rounded-lg border border-white/12 text-white/80 truncate select-text">
                        {draft.lazerExecutablePath || status.resolvedLazerExecutablePath || t.lazerExeNotFound}
                      </div>
                      <button
                        type="button"
                        onClick={handleBrowseLazerExe}
                        className="flex items-center gap-1.5 px-3 py-2 rounded-lg bg-osu-card hover:bg-osu-cardHover text-white font-bold border border-white/12 shrink-0"
                      >
                        <FolderOpen className="w-3.5 h-3.5" />
                        <span>{t.lazerExeBrowse}</span>
                      </button>
                    </div>
                  </div>
                )}

                {/* Smart Zero-Startup Launch Automation (Way 1 Shortcut + Way 2 Task Scheduler Event 4688) */}
                <div className="rounded-xl bg-osu-bg/70 border border-osu-accent/30 p-3.5 space-y-3">
                  <div className="flex items-start gap-2">
                    <Rocket className="w-4 h-4 text-osu-accent shrink-0 mt-0.5" />
                    <div className="min-w-0">
                      <div className="text-xs font-extrabold text-white">{t.launchSmartTitle}</div>
                      <div className="text-[10.5px] text-white/55 mt-0.5">{t.launchSmartSubtitle}</div>
                    </div>
                  </div>

                  {/* Option 1: Desktop Launcher Shortcut */}
                  <div className="rounded-lg bg-osu-surface/75 border border-white/10 p-3 space-y-2">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className="text-[11.5px] font-bold text-white">{t.launchWay1Title}</span>
                        <span className="px-1.5 py-0.5 rounded bg-emerald-500/15 text-emerald-300 border border-emerald-400/30 text-[9.5px] font-bold">
                          {t.launchWay1Badge}
                        </span>
                      </div>
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-extrabold border ${
                          status.launchShortcutExists
                            ? 'bg-emerald-500/15 text-emerald-300 border-emerald-400/40'
                            : 'bg-white/5 text-white/50 border-white/10'
                        }`}
                      >
                        {status.launchShortcutExists ? t.launchStatusCreated : t.launchStatusOff}
                      </span>
                    </div>
                    <p className="text-[10.5px] text-white/60 leading-relaxed">{t.launchWay1Desc}</p>
                    <div className="flex flex-wrap items-center gap-2 pt-0.5">
                      <button
                        type="button"
                        disabled={launchBusy !== null}
                        onClick={handleCreateShortcut}
                        className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-[11px] font-extrabold bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep disabled:opacity-60"
                      >
                        {launchBusy === 'shortcut' ? (
                          <Loader2 className="w-3.5 h-3.5 animate-spin" />
                        ) : (
                          <Rocket className="w-3.5 h-3.5" />
                        )}
                        <span>{status.launchShortcutExists ? t.launchWay1UpdateBtn : t.launchWay1CreateBtn}</span>
                      </button>
                      {status.launchShortcutExists && (
                        <button
                          type="button"
                          disabled={launchBusy !== null}
                          onClick={handleRemoveShortcut}
                          className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg text-[11px] font-bold bg-rose-500/15 hover:bg-rose-500/25 text-rose-200 border border-rose-400/35 disabled:opacity-60"
                        >
                          <Trash2 className="w-3.5 h-3.5" />
                          <span>{t.launchWay1RemoveBtn}</span>
                        </button>
                      )}
                    </div>
                  </div>

                  {/* Option 2: Windows Task Scheduler Event 4688 */}
                  <div className="rounded-lg bg-osu-surface/75 border border-white/10 p-3 space-y-2">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className="text-[11.5px] font-bold text-white">{t.launchWay2Title}</span>
                        <span className="px-1.5 py-0.5 rounded bg-sky-500/15 text-sky-300 border border-sky-400/30 text-[9.5px] font-bold">
                          {t.launchWay2Badge}
                        </span>
                      </div>
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-extrabold border ${
                          status.taskTriggerInstalled
                            ? 'bg-emerald-500/15 text-emerald-300 border-emerald-400/40'
                            : 'bg-white/5 text-white/50 border-white/10'
                        }`}
                      >
                        {status.taskTriggerInstalled ? t.launchStatusActive : t.launchStatusOff}
                      </span>
                    </div>
                    <p className="text-[10.5px] text-white/60 leading-relaxed">{t.launchWay2Desc}</p>
                    {status.resolvedOsuExecutablePath && (
                      <div className="text-[10px] font-mono text-white/55 bg-black/25 border border-white/8 rounded px-2 py-1 truncate select-text">
                        {t.launchTargetExeLabel} {status.resolvedOsuExecutablePath}
                      </div>
                    )}
                    <div className="flex flex-wrap items-center gap-2 pt-0.5">
                      {!status.taskTriggerInstalled ? (
                        <button
                          type="button"
                          disabled={launchBusy !== null}
                          onClick={() => handleToggleTaskTrigger(true)}
                          className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-[11px] font-extrabold bg-sky-500/20 hover:bg-sky-500/30 text-sky-200 border border-sky-400/45 disabled:opacity-60"
                        >
                          {launchBusy === 'task' ? (
                            <Loader2 className="w-3.5 h-3.5 animate-spin" />
                          ) : (
                            <ShieldCheck className="w-3.5 h-3.5" />
                          )}
                          <span>{launchBusy === 'task' ? t.launchWay2Working : t.launchWay2EnableBtn}</span>
                        </button>
                      ) : (
                        <>
                          <button
                            type="button"
                            disabled={launchBusy !== null}
                            onClick={() => handleToggleTaskTrigger(true)}
                            className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-[11px] font-bold bg-osu-card hover:bg-osu-cardHover text-white border border-white/15 disabled:opacity-60"
                          >
                            <RefreshCw className="w-3 h-3" />
                            <span>{t.launchWay1UpdateBtn}</span>
                          </button>
                          <button
                            type="button"
                            disabled={launchBusy !== null}
                            onClick={() => handleToggleTaskTrigger(false)}
                            className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg text-[11px] font-bold bg-rose-500/15 hover:bg-rose-500/25 text-rose-200 border border-rose-400/35 disabled:opacity-60"
                          >
                            {launchBusy === 'task' ? (
                              <Loader2 className="w-3.5 h-3.5 animate-spin" />
                            ) : (
                              <Trash2 className="w-3.5 h-3.5" />
                            )}
                            <span>{t.launchWay2DisableBtn}</span>
                          </button>
                        </>
                      )}
                    </div>
                  </div>

                  {launchMsg && (
                    <div
                      className={`text-[11px] rounded-lg px-2.5 py-1.5 border ${
                        launchMsg.ok
                          ? 'bg-emerald-500/15 border-emerald-400/35 text-emerald-200'
                          : 'bg-amber-500/15 border-amber-400/35 text-amber-200'
                      }`}
                    >
                      {launchMsg.text}
                    </div>
                  )}
                </div>

                <PillToggle
                  checked={Boolean(draft.autoExitWithOsu)}
                  onChange={(v) => setDraft((p) => ({ ...p, autoExitWithOsu: v }))}
                  label={t.autoExitWithOsuLabel}
                  sublabel={t.autoExitWithOsuSub}
                />

                <PillToggle
                  checked={draft.startWithWindows}
                  onChange={(v) => setDraft((p) => ({ ...p, startWithWindows: v }))}
                  label={t.startWithWindowsLabel}
                  sublabel={t.startWithWindowsSub}
                />
              </>
            )}
          </div>
        </div>

        {/* Footer */}
        <div className="px-5 py-3 border-t border-white/10 bg-osu-panel/90 flex items-center justify-end gap-2 shrink-0">
          <button
            type="button"
            onClick={handleCancel}
            className="px-4 py-2 rounded-lg text-xs font-semibold text-white/75 hover:text-white hover:bg-white/5"
          >
            {t.cancel}
          </button>
          <button
            type="button"
            disabled={saving}
            onClick={handleSave}
            className="flex items-center gap-1.5 px-4 py-2 rounded-lg text-xs font-extrabold bg-osu-accent hover:bg-osu-accentHover text-osu-bgDeep shadow-osu-glow disabled:opacity-60"
          >
            <Save className="w-3.5 h-3.5" />
            <span>{t.saveSettings}</span>
          </button>
        </div>
      </div>
    </div>
  );
};
