import {
  Bluetooth,
  BookOpen,
  Layers2,
  Maximize,
  Minimize,
  Monitor,
  Moon,
  Radio,
  Sun,
  SunDim,
  Volume2,
  Wifi,
} from 'lucide-react';
import type { Locale, MacLocaleData } from '../../data/macDesktopData';
import type { LandingTheme, LandingThemePreference } from '../../theme/landingTheme';

export type MacWallpaperId = 'sequoia' | 'sonoma' | 'monterey' | 'midnight';
export type MacBrightnessLevel = 'full' | 'comfortable' | 'dim';

export interface MacControlCenterProps {
  readonly locale: Locale;
  readonly theme: LandingTheme;
  readonly themePreference?: LandingThemePreference;
  readonly menuBar: MacLocaleData['menuBar'];
  readonly wallpaper: MacWallpaperId;
  readonly brightness: MacBrightnessLevel;
  readonly focusModeOn: boolean;
  readonly stageManagerOn: boolean;
  readonly isBrowserFullscreen: boolean;
  readonly onSelectTheme: (theme: LandingThemePreference) => void;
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
  { id: 'sequoia', label: 'Sequoia', swatchClass: 'from-blue-700 via-purple-700 to-orange-500' },
  { id: 'sonoma', label: 'Sonoma', swatchClass: 'from-indigo-600 via-teal-600 to-sky-500' },
  { id: 'monterey', label: 'Monterey', swatchClass: 'from-purple-600 via-fuchsia-600 to-indigo-700' },
  { id: 'midnight', label: 'Midnight', swatchClass: 'from-slate-700 via-slate-800 to-slate-950' },
];

const TILE = 'mac-card-soft rounded-2xl';
const CIRCLE_ON =
  'inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-blue-600 text-white';
const CIRCLE_OFF = 'mac-chip inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full';

export function MacControlCenter({
  locale,
  theme,
  themePreference = theme,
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

  const appearanceOptions: readonly {
    readonly id: LandingThemePreference;
    readonly label: string;
    readonly Icon: typeof Sun;
  }[] = [
    { id: 'light', label: menuBar.themeLightLabel, Icon: Sun },
    { id: 'dark', label: menuBar.themeDarkLabel, Icon: Moon },
    { id: 'system', label: menuBar.themeAutoLabel, Icon: Monitor },
  ];

  return (
    <div
      role="dialog"
      aria-label="macOS Control Center"
      className="macos-popover macos-scroll animate-window-open fixed right-2 top-9 z-50 max-h-[calc(100dvh-3rem)] w-[19.5rem] max-w-[calc(100vw-1rem)] overflow-y-auto rounded-[18px] p-2.5 text-xs sm:absolute sm:right-0"
    >
      {/* Connectivity + Focus / Stage Manager / Full Screen */}
      <div className="grid grid-cols-2 gap-2">
        <div className={`${TILE} space-y-2.5 p-2.5`}>
          {[
            { Icon: Wifi, title: 'Wi-Fi', sub: 'EduFocus-5G' },
            { Icon: Bluetooth, title: 'Bluetooth', sub: isVi ? 'Đang bật' : 'On' },
            { Icon: Radio, title: 'AirDrop', sub: isVi ? 'Chỉ danh bạ' : 'Contacts Only' },
          ].map(({ Icon, title, sub }) => (
            <div key={title} className="flex items-center gap-2">
              <span className={CIRCLE_ON}>
                <Icon className="h-3.5 w-3.5" />
              </span>
              <div className="min-w-0">
                <p className="mac-text-primary text-[11.5px] font-semibold leading-tight">{title}</p>
                <p className="mac-text-muted truncate text-[10.5px] leading-tight">{sub}</p>
              </div>
            </div>
          ))}
        </div>

        <div className="flex flex-col gap-2">
          <button
            type="button"
            onClick={onToggleFocusMode}
            aria-pressed={focusModeOn}
            className={`${TILE} flex flex-1 items-center gap-2 p-2.5 text-left`}
          >
            <span className={focusModeOn ? CIRCLE_ON : CIRCLE_OFF}>
              <BookOpen className="h-3.5 w-3.5" />
            </span>
            <span className="min-w-0">
              <span className="mac-text-primary block truncate text-[11.5px] font-semibold leading-tight">
                {isVi ? 'Giờ Tự Học' : 'Study Focus'}
              </span>
              <span className="mac-text-muted block text-[10.5px] leading-tight">
                {focusModeOn ? (isVi ? 'Đang bật' : 'On') : isVi ? 'Tắt' : 'Off'}
              </span>
            </span>
          </button>

          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              onClick={onToggleStageManager}
              aria-pressed={stageManagerOn}
              className={`${TILE} flex flex-col items-center justify-center gap-1.5 p-2 text-center`}
            >
              <span className={stageManagerOn ? CIRCLE_ON : CIRCLE_OFF}>
                <Layers2 className="h-3.5 w-3.5" />
              </span>
              <span className="mac-text-primary text-[10px] font-medium leading-tight">Stage Mgr</span>
            </button>

            <button
              type="button"
              onClick={onToggleBrowserFullscreen}
              aria-pressed={isBrowserFullscreen}
              className={`${TILE} flex flex-col items-center justify-center gap-1.5 p-2 text-center`}
            >
              <span className={isBrowserFullscreen ? CIRCLE_ON : CIRCLE_OFF}>
                {isBrowserFullscreen ? (
                  <Minimize className="h-3.5 w-3.5" />
                ) : (
                  <Maximize className="h-3.5 w-3.5" />
                )}
              </span>
              <span className="mac-text-primary text-[10px] font-medium leading-tight">
                {isVi ? 'Full màn' : 'Full Screen'}
              </span>
            </button>
          </div>
        </div>
      </div>

      {/* Appearance: Light / Dark / Auto (follows macOS / Windows setting) */}
      <div className={`${TILE} mt-2 p-2.5`}>
        <div className="flex items-center justify-between">
          <span className="mac-text-primary text-[11.5px] font-semibold">{menuBar.themeSectionLabel}</span>
          <span className="mac-text-muted text-[10.5px]">
            {themePreference === 'system'
              ? `${menuBar.themeAutoLabel} · ${theme === 'light' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}`
              : theme === 'light'
                ? menuBar.themeLightLabel
                : menuBar.themeDarkLabel}
          </span>
        </div>
        <div
          className="mac-segmented mt-2 grid grid-cols-3 gap-0.5 rounded-lg p-0.5"
          role="group"
          aria-label={menuBar.themeSectionLabel}
        >
          {appearanceOptions.map(({ id, label, Icon }) => {
            const active = themePreference === id;
            return (
              <button
                key={id}
                type="button"
                onClick={() => onSelectTheme(id)}
                aria-pressed={active}
                className={`inline-flex min-h-9 items-center justify-center gap-1.5 rounded-md px-1.5 text-[11px] font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
                  active ? 'macos-segment-active' : 'mac-segmented-item'
                }`}
              >
                <Icon className="h-3.5 w-3.5 shrink-0" />
                <span>{label}</span>
              </button>
            );
          })}
        </div>
      </div>

      {/* Display brightness */}
      <div className={`${TILE} mt-2 p-2.5`}>
        <div className="flex items-center justify-between">
          <span className="mac-text-primary text-[11.5px] font-semibold">
            {isVi ? 'Màn hình' : 'Display'}
          </span>
          <span className="mac-text-muted text-[10.5px] tabular-nums">
            {brightness === 'full' ? '100%' : brightness === 'comfortable' ? '85%' : '70%'}
          </span>
        </div>
        <div className="mt-2 flex items-center gap-2">
          <SunDim className="mac-text-muted h-3.5 w-3.5 shrink-0" />
          <div className="mac-segmented grid flex-1 grid-cols-3 gap-0.5 rounded-lg p-0.5">
            {(['dim', 'comfortable', 'full'] as const).map((lvl) => (
              <button
                key={lvl}
                type="button"
                onClick={() => onSelectBrightness(lvl)}
                aria-pressed={brightness === lvl}
                className={`rounded-md py-1 text-[10.5px] font-medium tabular-nums ${
                  brightness === lvl ? 'macos-segment-active' : 'mac-segmented-item'
                }`}
              >
                {lvl === 'dim' ? '70%' : lvl === 'comfortable' ? '85%' : '100%'}
              </button>
            ))}
          </div>
          <Sun className="mac-text-muted h-4 w-4 shrink-0" />
        </div>
      </div>

      {/* Sound */}
      <div className={`${TILE} mt-2 flex items-center justify-between px-2.5 py-2`}>
        <span className="mac-text-primary inline-flex items-center gap-2 text-[11.5px] font-semibold">
          <Volume2 className="h-3.5 w-3.5" />
          <span>{isVi ? 'Âm thanh' : 'Sound'}</span>
        </span>
        <span className="mac-text-muted text-[10.5px]">MacBook Pro · Stereo</span>
      </div>

      {/* Wallpaper */}
      <div className={`${TILE} mt-2 p-2.5`}>
        <p className="mac-text-primary text-[11.5px] font-semibold">
          {isVi ? 'Hình nền' : 'Wallpaper'}
        </p>
        <div className="mt-2 grid grid-cols-4 gap-1.5">
          {WALLPAPER_OPTIONS.map((opt) => {
            const active = wallpaper === opt.id;
            return (
              <button
                key={opt.id}
                type="button"
                onClick={() => onSelectWallpaper(opt.id)}
                aria-pressed={active}
                className="group flex flex-col items-center gap-1 rounded-lg p-0.5"
              >
                <span
                  className={`h-8 w-full rounded-md bg-gradient-to-br ${opt.swatchClass} ${
                    active ? 'ring-2 ring-blue-600 ring-offset-1 ring-offset-transparent' : 'opacity-90 group-hover:opacity-100'
                  }`}
                />
                <span
                  className={`text-[10px] font-medium ${active ? 'mac-text-primary' : 'mac-text-muted'}`}
                >
                  {opt.label}
                </span>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}
