import {
  Bluetooth,
  Layers2,
  Maximize,
  Minimize,
  Moon,
  Radio,
  Sparkles,
  Sun,
  Volume2,
  Wifi,
} from 'lucide-react';
import type { Locale, MacLocaleData } from '../../data/macDesktopData';
import type { LandingTheme } from '../../theme/landingTheme';

export type MacWallpaperId = 'sequoia' | 'sonoma' | 'monterey' | 'midnight';
export type MacBrightnessLevel = 'full' | 'comfortable' | 'dim';

export interface MacControlCenterProps {
  readonly locale: Locale;
  readonly theme: LandingTheme;
  readonly menuBar: MacLocaleData['menuBar'];
  readonly wallpaper: MacWallpaperId;
  readonly brightness: MacBrightnessLevel;
  readonly focusModeOn: boolean;
  readonly stageManagerOn: boolean;
  readonly isBrowserFullscreen: boolean;
  readonly onSelectTheme: (theme: LandingTheme) => void;
  readonly onSelectWallpaper: (wp: MacWallpaperId) => void;
  readonly onSelectBrightness: (level: MacBrightnessLevel) => void;
  readonly onToggleFocusMode: () => void;
  readonly onToggleStageManager: () => void;
  readonly onToggleBrowserFullscreen: () => void;
}

const WALLPAPER_OPTIONS: readonly {
  readonly id: MacWallpaperId;
  readonly label: string;
  readonly swatchClass: string;
}[] = [
  {
    id: 'sequoia',
    label: 'Sequoia',
    swatchClass: 'from-blue-500 via-purple-600 to-orange-400',
  },
  {
    id: 'sonoma',
    label: 'Sonoma',
    swatchClass: 'from-indigo-500 via-teal-500 to-cyan-400',
  },
  {
    id: 'monterey',
    label: 'Monterey',
    swatchClass: 'from-purple-500 via-fuchsia-500 to-indigo-700',
  },
  {
    id: 'midnight',
    label: 'Midnight',
    swatchClass: 'from-slate-700 via-blue-950 to-slate-950',
  },
];

export function MacControlCenter({
  locale,
  theme,
  menuBar,
  wallpaper,
  brightness,
  focusModeOn,
  stageManagerOn,
  isBrowserFullscreen,
  onSelectTheme,
  onSelectWallpaper,
  onSelectBrightness,
  onToggleFocusMode,
  onToggleStageManager,
  onToggleBrowserFullscreen,
}: MacControlCenterProps) {
  const isVi = locale === 'vi';

  return (
    <div
      role="dialog"
      aria-label="macOS Control Center"
      className="macos-popover animate-window-open absolute right-2 top-9 z-50 w-80 rounded-2xl p-3 text-xs text-slate-100"
    >
      {/* Top 2x2 macOS Connectivity & Mode Grid */}
      <div className="grid grid-cols-2 gap-2.5">
        {/* Wi-Fi / Bluetooth / AirDrop Card */}
        <div className="space-y-2 rounded-xl border border-white/12 bg-slate-950/45 p-2.5">
          <div className="flex items-center gap-2">
            <span className="inline-flex h-7 w-7 items-center justify-center rounded-full bg-blue-500 text-white">
              <Wifi className="h-3.5 w-3.5" />
            </span>
            <div className="min-w-0">
              <p className="font-semibold text-white">Wi-Fi</p>
              <p className="truncate text-[10px] text-slate-300">EduFocus-5G</p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <span className="inline-flex h-7 w-7 items-center justify-center rounded-full bg-blue-500 text-white">
              <Bluetooth className="h-3.5 w-3.5" />
            </span>
            <div className="min-w-0">
              <p className="font-semibold text-white">Bluetooth</p>
              <p className="truncate text-[10px] text-slate-300">{isVi ? 'Đang bật' : 'On'}</p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <span className="inline-flex h-7 w-7 items-center justify-center rounded-full bg-blue-500 text-white">
              <Radio className="h-3.5 w-3.5" />
            </span>
            <div className="min-w-0">
              <p className="font-semibold text-white">AirDrop</p>
              <p className="truncate text-[10px] text-slate-300">
                {isVi ? 'Chỉ danh bạ' : 'Contacts Only'}
              </p>
            </div>
          </div>
        </div>

        {/* Right Stack: Focus Mode + Stage Manager + Full Screen */}
        <div className="flex flex-col justify-between gap-2">
          <button
            type="button"
            onClick={onToggleFocusMode}
            className={`flex items-center gap-2.5 rounded-xl border p-2.5 text-left transition ${
              focusModeOn
                ? 'border-indigo-400/50 bg-indigo-500/35 text-white'
                : 'border-white/12 bg-slate-950/45 text-slate-200 hover:bg-white/10'
            }`}
          >
            <span
              className={`inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full ${
                focusModeOn ? 'bg-indigo-400 text-slate-950' : 'bg-white/15 text-slate-200'
              }`}
            >
              <Moon className="h-3.5 w-3.5" />
            </span>
            <span className="min-w-0">
              <span className="block truncate font-semibold">
                {isVi ? 'Giờ Tự Học' : 'Study Focus'}
              </span>
              <span className="block text-[10px] text-slate-300">
                {focusModeOn ? (isVi ? 'Đang bật' : 'Active') : isVi ? 'Tắt' : 'Off'}
              </span>
            </span>
          </button>

          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              onClick={onToggleStageManager}
              className={`flex flex-col items-center justify-center gap-1 rounded-xl border p-2 text-center transition ${
                stageManagerOn
                  ? 'border-cyan-400/50 bg-cyan-500/30 text-white'
                  : 'border-white/12 bg-slate-950/45 text-slate-300 hover:bg-white/10'
              }`}
            >
              <Layers2 className="h-4 w-4 text-cyan-300" />
              <span className="text-[10px] font-semibold">Stage Mgr</span>
            </button>

            <button
              type="button"
              onClick={onToggleBrowserFullscreen}
              className={`flex flex-col items-center justify-center gap-1 rounded-xl border p-2 text-center transition ${
                isBrowserFullscreen
                  ? 'border-emerald-400/50 bg-emerald-500/30 text-white'
                  : 'border-white/12 bg-slate-950/45 text-slate-300 hover:bg-white/10'
              }`}
            >
              {isBrowserFullscreen ? (
                <Minimize className="h-4 w-4 text-emerald-300" />
              ) : (
                <Maximize className="h-4 w-4 text-emerald-300" />
              )}
              <span className="text-[10px] font-semibold">
                {isVi ? 'Full màn' : 'Full Screen'}
              </span>
            </button>
          </div>
        </div>
      </div>

      {/* Light / Dark Appearance Mode Switcher (#214) */}
      <div className="mt-2.5 rounded-xl border border-white/12 bg-slate-950/45 p-2.5">
        <div className="flex items-center justify-between">
          <span className="inline-flex items-center gap-1.5 text-[11px] font-semibold text-white">
            {theme === 'light' ? (
              <Sun className="h-3.5 w-3.5 text-amber-300" />
            ) : (
              <Moon className="h-3.5 w-3.5 text-indigo-300" />
            )}
            <span>{menuBar.themeSectionLabel}</span>
          </span>
          <span className="font-mono text-[10px] text-slate-300">
            {theme === 'light' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}
          </span>
        </div>
        <div className="mt-2 grid grid-cols-2 gap-1.5" role="group" aria-label={menuBar.themeSectionLabel}>
          <button
            type="button"
            onClick={() => onSelectTheme('light')}
            aria-pressed={theme === 'light'}
            className={`inline-flex min-h-11 items-center justify-center gap-1.5 rounded-lg px-2 py-1.5 text-[11px] font-semibold transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-400 ${
              theme === 'light'
                ? 'macos-segment-active'
                : 'bg-white/10 text-slate-300 hover:bg-white/20'
            }`}
          >
            <Sun className="h-3.5 w-3.5 shrink-0" />
            <span>{menuBar.themeLightLabel}</span>
          </button>
          <button
            type="button"
            onClick={() => onSelectTheme('dark')}
            aria-pressed={theme === 'dark'}
            className={`inline-flex min-h-11 items-center justify-center gap-1.5 rounded-lg px-2 py-1.5 text-[11px] font-semibold transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-400 ${
              theme === 'dark'
                ? 'macos-segment-active'
                : 'bg-white/10 text-slate-300 hover:bg-white/20'
            }`}
          >
            <Moon className="h-3.5 w-3.5 shrink-0" />
            <span>{menuBar.themeDarkLabel}</span>
          </button>
        </div>
      </div>

      {/* Display Brightness Control */}
      <div className="mt-2.5 rounded-xl border border-white/12 bg-slate-950/45 p-2.5">
        <div className="flex items-center justify-between">
          <span className="inline-flex items-center gap-1.5 text-[11px] font-semibold text-white">
            <Sun className="h-3.5 w-3.5 text-amber-300" />
            <span>{isVi ? 'Độ sáng Màn hình Retina' : 'Retina Display'}</span>
          </span>
          <span className="font-mono text-[10px] text-slate-300">
            {brightness === 'full' ? '100%' : brightness === 'comfortable' ? '85%' : '70%'}
          </span>
        </div>
        <div className="mt-2 grid grid-cols-3 gap-1.5">
          {(['dim', 'comfortable', 'full'] as const).map((lvl) => (
            <button
              key={lvl}
              type="button"
              onClick={() => onSelectBrightness(lvl)}
              className={`rounded-lg py-1 text-[10px] font-semibold transition ${
                brightness === lvl
                  ? 'macos-segment-active'
                  : 'bg-white/10 text-slate-300 hover:bg-white/20'
              }`}
            >
              {lvl === 'dim' ? '70%' : lvl === 'comfortable' ? '85%' : '100%'}
            </button>
          ))}
        </div>
      </div>

      {/* Sound Status Pill */}
      <div className="mt-2 flex items-center justify-between rounded-xl border border-white/12 bg-slate-950/45 px-2.5 py-2">
        <span className="inline-flex items-center gap-1.5 text-[11px] font-semibold text-white">
          <Volume2 className="h-3.5 w-3.5 text-cyan-300" />
          <span>{isVi ? 'Âm thanh MacBook Pro' : 'MacBook Pro Speakers'}</span>
        </span>
        <span className="rounded-full bg-white/15 px-2 py-0.5 font-mono text-[10px] text-slate-200">
          Stereo
        </span>
      </div>

      {/* Dynamic macOS Wallpaper Switcher */}
      <div className="mt-2.5 rounded-xl border border-white/12 bg-slate-950/45 p-2.5">
        <p className="inline-flex items-center gap-1.5 text-[11px] font-semibold text-white">
          <Sparkles className="h-3.5 w-3.5 text-fuchsia-300" />
          <span>{isVi ? 'Hình nền macOS' : 'macOS Wallpaper'}</span>
        </p>
        <div className="mt-2 grid grid-cols-4 gap-1.5">
          {WALLPAPER_OPTIONS.map((opt) => {
            const active = wallpaper === opt.id;
            return (
              <button
                key={opt.id}
                type="button"
                onClick={() => onSelectWallpaper(opt.id)}
                className={`flex flex-col items-center gap-1 rounded-lg p-1 transition ${
                  active ? 'bg-white/20 ring-1 ring-cyan-300' : 'hover:bg-white/10'
                }`}
              >
                <span
                  className={`h-6 w-full rounded bg-gradient-to-br ${opt.swatchClass}`}
                />
                <span className="text-[9px] font-medium text-slate-200">{opt.label}</span>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}
