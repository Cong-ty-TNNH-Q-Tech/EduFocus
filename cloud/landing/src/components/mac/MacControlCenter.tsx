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
    swatchClass: 'from-slate-600 via-blue-900 to-slate-950',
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
      className="macos-popover macos-scroll animate-window-open fixed right-2.5 top-9 z-50 max-h-[calc(100dvh-3rem)] w-80 max-w-[calc(100vw-1.25rem)] overflow-y-auto rounded-2xl p-3 text-xs sm:absolute sm:right-0"
    >
      {/* Top 2x2 macOS Connectivity & Mode Grid */}
      <div className="grid grid-cols-2 gap-2.5">
        {/* Wi-Fi / Bluetooth / AirDrop Card */}
        <div className="mac-card-soft space-y-2 rounded-xl p-2.5">
          <div className="flex items-center gap-2">
            <span className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-blue-600 text-white">
              <Wifi className="h-3.5 w-3.5" />
            </span>
            <div className="min-w-0">
              <p className="mac-text-primary font-semibold">Wi-Fi</p>
              <p className="mac-text-muted truncate text-[10px]">EduFocus-5G</p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <span className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-blue-600 text-white">
              <Bluetooth className="h-3.5 w-3.5" />
            </span>
            <div className="min-w-0">
              <p className="mac-text-primary font-semibold">Bluetooth</p>
              <p className="mac-text-muted truncate text-[10px]">{isVi ? 'Đang bật' : 'On'}</p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <span className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-blue-600 text-white">
              <Radio className="h-3.5 w-3.5" />
            </span>
            <div className="min-w-0">
              <p className="mac-text-primary font-semibold">AirDrop</p>
              <p className="mac-text-muted truncate text-[10px]">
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
            className={`flex items-center gap-2.5 rounded-xl p-2.5 text-left transition ${
              focusModeOn ? 'mac-pill-indigo' : 'mac-card-soft'
            }`}
          >
            <span
              className={`inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full ${
                focusModeOn ? 'bg-indigo-600 text-white' : 'mac-chip'
              }`}
            >
              <Moon className="h-3.5 w-3.5" />
            </span>
            <span className="min-w-0">
              <span className="mac-text-primary block truncate font-semibold">
                {isVi ? 'Giờ Tự Học' : 'Study Focus'}
              </span>
              <span className="mac-text-muted block text-[10px]">
                {focusModeOn ? (isVi ? 'Đang bật' : 'Active') : isVi ? 'Tắt' : 'Off'}
              </span>
            </span>
          </button>

          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              onClick={onToggleStageManager}
              className={`flex flex-col items-center justify-center gap-1 rounded-xl p-2 text-center transition ${
                stageManagerOn ? 'mac-pill-cyan' : 'mac-card-soft'
              }`}
            >
              <Layers2 className="mac-accent-cyan h-4 w-4" />
              <span className="mac-text-primary text-[10px] font-semibold">Stage Mgr</span>
            </button>

            <button
              type="button"
              onClick={onToggleBrowserFullscreen}
              className={`flex flex-col items-center justify-center gap-1 rounded-xl p-2 text-center transition ${
                isBrowserFullscreen ? 'mac-pill-emerald' : 'mac-card-soft'
              }`}
            >
              {isBrowserFullscreen ? (
                <Minimize className="mac-accent-emerald h-4 w-4" />
              ) : (
                <Maximize className="mac-accent-emerald h-4 w-4" />
              )}
              <span className="mac-text-primary text-[10px] font-semibold">
                {isVi ? 'Full màn' : 'Full Screen'}
              </span>
            </button>
          </div>
        </div>
      </div>

      {/* Light / Dark Appearance Mode Switcher */}
      <div className="mac-card-soft mt-2.5 rounded-xl p-2.5">
        <div className="flex items-center justify-between">
          <span className="mac-text-primary inline-flex items-center gap-1.5 text-[11px] font-semibold">
            {theme === 'light' ? (
              <Sun className="mac-accent-amber h-3.5 w-3.5" />
            ) : (
              <Moon className="mac-accent-indigo h-3.5 w-3.5" />
            )}
            <span>{menuBar.themeSectionLabel}</span>
          </span>
          <span className="mac-text-muted font-mono text-[10px]">
            {theme === 'light' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}
          </span>
        </div>
        <div
          className="mac-segmented mt-2 grid grid-cols-2 gap-1 rounded-xl p-1"
          role="group"
          aria-label={menuBar.themeSectionLabel}
        >
          <button
            type="button"
            onClick={() => onSelectTheme('light')}
            aria-pressed={theme === 'light'}
            className={`inline-flex min-h-11 items-center justify-center gap-1.5 rounded-lg px-2 py-1.5 text-[11px] font-semibold transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              theme === 'light' ? 'macos-segment-active' : 'mac-segmented-item'
            }`}
          >
            <Sun className="h-3.5 w-3.5 shrink-0" />
            <span>{menuBar.themeLightLabel}</span>
          </button>
          <button
            type="button"
            onClick={() => onSelectTheme('dark')}
            aria-pressed={theme === 'dark'}
            className={`inline-flex min-h-11 items-center justify-center gap-1.5 rounded-lg px-2 py-1.5 text-[11px] font-semibold transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              theme === 'dark' ? 'macos-segment-active' : 'mac-segmented-item'
            }`}
          >
            <Moon className="h-3.5 w-3.5 shrink-0" />
            <span>{menuBar.themeDarkLabel}</span>
          </button>
        </div>
      </div>

      {/* Display Brightness Control */}
      <div className="mac-card-soft mt-2.5 rounded-xl p-2.5">
        <div className="flex items-center justify-between">
          <span className="mac-text-primary inline-flex items-center gap-1.5 text-[11px] font-semibold">
            <Sun className="mac-accent-amber h-3.5 w-3.5" />
            <span>{isVi ? 'Độ sáng Màn hình Retina' : 'Retina Display'}</span>
          </span>
          <span className="mac-text-muted font-mono text-[10px]">
            {brightness === 'full' ? '100%' : brightness === 'comfortable' ? '85%' : '70%'}
          </span>
        </div>
        <div className="mac-segmented mt-2 grid grid-cols-3 gap-1 rounded-lg p-0.5">
          {(['dim', 'comfortable', 'full'] as const).map((lvl) => (
            <button
              key={lvl}
              type="button"
              onClick={() => onSelectBrightness(lvl)}
              className={`rounded-md py-1 text-[10px] font-semibold transition ${
                brightness === lvl ? 'macos-segment-active' : 'mac-segmented-item'
              }`}
            >
              {lvl === 'dim' ? '70%' : lvl === 'comfortable' ? '85%' : '100%'}
            </button>
          ))}
        </div>
      </div>

      {/* Sound Status Pill */}
      <div className="mac-card-soft mt-2 flex items-center justify-between rounded-xl px-2.5 py-2">
        <span className="mac-text-primary inline-flex items-center gap-1.5 text-[11px] font-semibold">
          <Volume2 className="mac-accent-cyan h-3.5 w-3.5" />
          <span>{isVi ? 'Âm thanh MacBook Pro' : 'MacBook Pro Speakers'}</span>
        </span>
        <span className="mac-chip rounded-full px-2 py-0.5 font-mono text-[10px]">Stereo</span>
      </div>

      {/* Dynamic macOS Wallpaper Switcher */}
      <div className="mac-card-soft mt-2.5 rounded-xl p-2.5">
        <p className="mac-text-primary inline-flex items-center gap-1.5 text-[11px] font-semibold">
          <Sparkles className="mac-accent-violet h-3.5 w-3.5" />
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
                  active ? 'mac-chip ring-2 ring-blue-500' : 'hover:opacity-90'
                }`}
              >
                <span
                  className={`h-6 w-full rounded bg-gradient-to-br ${opt.swatchClass}`}
                />
                <span className="mac-text-secondary text-[9.5px] font-semibold">{opt.label}</span>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}
