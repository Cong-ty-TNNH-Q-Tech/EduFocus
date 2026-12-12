import { useEffect, useRef, useState, type MouseEvent as ReactMouseEvent } from 'react';
import {
  AppWindow,
  BatteryCharging,
  Check,
  GraduationCap,
  Info,
  LayoutGrid,
  Lock,
  Maximize,
  Minimize,
  Moon,
  Search,
  ShieldCheck,
  SlidersHorizontal,
  Sun,
  Wifi,
  XCircle,
} from 'lucide-react';
import type { Locale, MacAppDefinition, MacAppId, MacLocaleData } from '../../data/macDesktopData';
import type { LandingTheme } from '../../theme/landingTheme';
import { MacAppIcon } from './MacAppIcon';
import {
  MacControlCenter,
  type MacBrightnessLevel,
  type MacWallpaperId,
} from './MacControlCenter';

export type ActiveSurfaceKind = MacAppId | 'finder' | 'trash' | null;

export interface MacMenuBarProps {
  readonly locale: Locale;
  readonly theme: LandingTheme;
  readonly menuBar: MacLocaleData['menuBar'];
  readonly apps: readonly MacAppDefinition[];
  readonly focusedSurface: ActiveSurfaceKind;
  readonly openAppIds: readonly MacAppId[];
  readonly minimizedAppIds: readonly MacAppId[];
  readonly isWindowFullscreen: boolean;
  readonly isBrowserFullscreen: boolean;
  readonly wallpaper: MacWallpaperId;
  readonly brightness: MacBrightnessLevel;
  readonly focusModeOn: boolean;
  readonly stageManagerOn: boolean;
  readonly onOpenApp: (id: MacAppId) => void;
  readonly onOpenFinder: () => void;
  readonly onCloseFocused: () => void;
  readonly onCloseAllWindows: () => void;
  readonly onToggleWindowFullscreen: () => void;
  readonly onToggleBrowserFullscreen: () => void;
  readonly onToggleLaunchpad: () => void;
  readonly onToggleMissionControl: () => void;
  readonly onOpenSpotlight: () => void;
  readonly onOpenAboutMac: () => void;
  readonly onLockScreen: () => void;
  readonly onSelectWallpaper: (wp: MacWallpaperId) => void;
  readonly onSelectBrightness: (level: MacBrightnessLevel) => void;
  readonly onToggleFocusMode: () => void;
  readonly onToggleStageManager: () => void;
  readonly onToggleTheme: () => void;
  readonly onSelectTheme: (theme: LandingTheme) => void;
  readonly onSelectLocale: (locale: Locale) => void;
}

type OpenDropdown = 'system' | 'file' | 'view' | 'window' | 'control' | null;

export function MacMenuBar({
  locale,
  theme,
  menuBar,
  apps,
  focusedSurface,
  openAppIds,
  minimizedAppIds,
  isWindowFullscreen,
  isBrowserFullscreen,
  wallpaper,
  brightness,
  focusModeOn,
  stageManagerOn,
  onOpenApp,
  onOpenFinder,
  onCloseFocused,
  onCloseAllWindows,
  onToggleWindowFullscreen,
  onToggleBrowserFullscreen,
  onToggleLaunchpad,
  onToggleMissionControl,
  onOpenSpotlight,
  onOpenAboutMac,
  onLockScreen,
  onSelectWallpaper,
  onSelectBrightness,
  onToggleFocusMode,
  onToggleStageManager,
  onToggleTheme,
  onSelectTheme,
  onSelectLocale,
}: MacMenuBarProps) {
  const [openMenu, setOpenMenu] = useState<OpenDropdown>(null);
  const [clockText, setClockText] = useState<string>(
    locale === 'vi' ? 'T6, 11 thg 12  20:00' : 'Fri Dec 11  20:00',
  );
  const headerRef = useRef<HTMLElement | null>(null);
  const isVi = locale === 'vi';

  const activeAppObj = apps.find((a) => a.id === focusedSurface);
  const activeMenuTitle =
    focusedSurface === null || focusedSurface === 'finder'
      ? 'Finder'
      : focusedSurface === 'trash'
        ? isVi
          ? 'Thùng rác'
          : 'Trash'
        : activeAppObj?.shortName ?? 'Finder';

  // Camera LED lights up when an AI Vision / Simulator app is active
  const isCameraActive = focusedSurface === 'features' || focusedSurface === 'overview';

  useEffect(() => {
    const updateClock = () => {
      try {
        const now = new Date();
        const formatted = new Intl.DateTimeFormat(locale === 'vi' ? 'vi-VN' : 'en-US', {
          weekday: 'short',
          day: '2-digit',
          month: 'short',
          hour: '2-digit',
          minute: '2-digit',
          hour12: false,
        }).format(now);
        setClockText(formatted);
      } catch {
        setClockText(locale === 'vi' ? 'T6, 11 thg 12  20:00' : 'Fri Dec 11  20:00');
      }
    };

    updateClock();
    const timer = window.setInterval(updateClock, 15_000);
    return () => window.clearInterval(timer);
  }, [locale]);

  useEffect(() => {
    if (!openMenu) {
      return;
    }
    const handleOutside = (event: MouseEvent) => {
      if (headerRef.current && !headerRef.current.contains(event.target as Node)) {
        setOpenMenu(null);
      }
    };
    const handleEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpenMenu(null);
      }
    };
    document.addEventListener('mousedown', handleOutside);
    document.addEventListener('keydown', handleEscape);
    return () => {
      document.removeEventListener('mousedown', handleOutside);
      document.removeEventListener('keydown', handleEscape);
    };
  }, [openMenu]);

  const handleLocaleClick = (target: Locale) => (event: ReactMouseEvent<HTMLAnchorElement>) => {
    if (
      event.button === 0 &&
      !event.metaKey &&
      !event.ctrlKey &&
      !event.shiftKey &&
      !event.altKey
    ) {
      event.preventDefault();
      onSelectLocale(target);
    }
  };

  return (
    <header
      ref={headerRef}
      className="macos-menubar relative z-50 flex h-8 w-full shrink-0 select-none items-center justify-between gap-2 px-2.5 text-[12px] text-slate-100 sm:px-3.5 min-[1400px]:px-5"
    >
      {/* Left macOS System & Active Application Menu Bar */}
      <div className="flex min-w-0 shrink-0 items-center gap-0.5 sm:gap-1">
        {/* Top-Left System Crest Menu (like Apple menu ) */}
        <div className="relative shrink-0">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'system' ? null : 'system')}
            aria-expanded={openMenu === 'system'}
            aria-label={menuBar.aboutProjectTitle}
            className={`inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded px-2 py-0.5 font-bold text-white transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 ${
              openMenu === 'system' ? 'bg-white/20' : 'hover:bg-white/14'
            }`}
          >
            <GraduationCap className="h-4 w-4 shrink-0 text-white" />
          </button>

          {openMenu === 'system' ? (
            <div className="macos-popover absolute left-0 top-7 z-50 w-68 rounded-xl p-1.5 text-left text-xs text-slate-100">
              <button
                type="button"
                onClick={() => {
                  onOpenAboutMac();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left font-medium text-white transition hover:bg-blue-500"
              >
                <span className="inline-flex items-center gap-2">
                  <Info className="h-3.5 w-3.5" />
                  <span>{isVi ? 'Giới thiệu về MacBook Đề tài...' : 'About This MacBook...'}</span>
                </span>
              </button>

              <div className="my-1 h-px bg-white/12" />

              <button
                type="button"
                onClick={() => {
                  onToggleLaunchpad();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
              >
                <span>{isVi ? 'Bảng ứng dụng Launchpad' : 'Launchpad App Grid'}</span>
                <span className="font-mono text-[10px] opacity-75">F4</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleMissionControl();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
              >
                <span>Mission Control</span>
                <span className="font-mono text-[10px] opacity-75">F3</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleBrowserFullscreen();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
              >
                <span>
                  {isBrowserFullscreen
                    ? isVi
                      ? 'Thoát Toàn màn hình'
                      : 'Exit Full Screen'
                    : isVi
                      ? 'Chế độ Toàn màn hình'
                      : 'Enter Full Screen'}
                </span>
                <span className="font-mono text-[10px] opacity-75">F11</span>
              </button>

              <div className="my-1 h-px bg-white/12" />

              <button
                type="button"
                onClick={() => {
                  onCloseAllWindows();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
              >
                <span>{isVi ? 'Đóng tất cả cửa sổ (Về Desktop)' : 'Close All Windows'}</span>
                <span className="font-mono text-[10px] opacity-75">⌥⌘W</span>
              </button>

              <div className="my-1 h-px bg-white/12" />

              <button
                type="button"
                onClick={() => {
                  onLockScreen();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
              >
                <span className="inline-flex items-center gap-2">
                  <Lock className="h-3.5 w-3.5" />
                  <span>{isVi ? 'Màn hình khóa' : 'Lock Screen'}</span>
                </span>
                <span className="font-mono text-[10px] opacity-75">⌃⌘Q</span>
              </button>
            </div>
          ) : null}
        </div>

        {/* Bold Active Application Title (Finder on Desktop, App Name when open) */}
        <button
          type="button"
          onClick={() => {
            if (focusedSurface === null) {
              onOpenFinder();
            }
          }}
          className="max-w-[9.5rem] shrink-0 truncate whitespace-nowrap rounded px-2 py-0.5 font-bold tracking-tight text-white transition hover:bg-white/12 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 sm:max-w-none"
        >
          {activeMenuTitle}
        </button>

        {/* File / Project Apps Dropdown (acts as quick menu below desktop breakpoint too) */}
        <div className="relative shrink-0">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'file' ? null : 'file')}
            aria-expanded={openMenu === 'file'}
            aria-controls="macos-file-apps-menu"
            className={`shrink-0 whitespace-nowrap rounded px-2 py-0.5 font-medium text-slate-100 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 ${
              openMenu === 'file' ? 'bg-white/20' : 'hover:bg-white/12'
            }`}
          >
            {menuBar.fileMenu}
          </button>

          {openMenu === 'file' ? (
            <div
              id="macos-file-apps-menu"
              className="macos-popover absolute left-0 top-7 z-50 w-72 rounded-xl p-1.5 text-left text-xs"
            >
              <button
                type="button"
                onClick={() => {
                  onOpenFinder();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
              >
                <MacAppIcon appId="finder" size="xs" />
                <span className="flex-1 font-medium">
                  {isVi ? 'Mở Finder (Thư mục Ứng dụng)' : 'Open Finder (Applications)'}
                </span>
                <span className="font-mono text-[10px] opacity-75">⌘N</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onOpenApp('authors');
                  setOpenMenu(null);
                }}
                className="mt-1 flex w-full items-center justify-between gap-2 rounded-lg border border-indigo-400/35 bg-indigo-500/20 px-2.5 py-1.5 text-left font-semibold text-indigo-100 transition hover:bg-indigo-500 hover:text-white min-[1240px]:hidden"
              >
                <span>{isVi ? 'Hồ sơ 2 tác giả' : '2 Student Authors'}</span>
                <span className="font-mono text-[10px] opacity-80">11B5 · 10C1</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleTheme();
                }}
                aria-label={
                  theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark
                }
                className="mt-1 flex min-h-11 w-full items-center justify-between gap-2 rounded-lg border border-white/12 bg-white/8 px-2.5 py-2 text-left font-semibold text-slate-100 transition hover:bg-blue-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-400 min-[1240px]:hidden"
              >
                <span className="inline-flex items-center gap-2">
                  {theme === 'dark' ? (
                    <Sun className="h-4 w-4 shrink-0 text-amber-300" />
                  ) : (
                    <Moon className="h-4 w-4 shrink-0 text-indigo-300" />
                  )}
                  <span>
                    {theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark}
                  </span>
                </span>
                <span className="font-mono text-[10px] opacity-80">
                  {theme === 'dark' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}
                </span>
              </button>

              <div className="my-1 h-px bg-white/12" />

              {apps.map((app) => (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => {
                    onOpenApp(app.id);
                    setOpenMenu(null);
                  }}
                  className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-left text-slate-100 transition hover:bg-blue-500"
                >
                  <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                  <span className="min-w-0 flex-1 truncate">{app.shortName}</span>
                  {openAppIds.includes(app.id) ? (
                    <span className="h-1.5 w-1.5 rounded-full bg-cyan-300" />
                  ) : null}
                </button>
              ))}

              {focusedSurface !== null ? (
                <>
                  <div className="my-1 h-px bg-white/12" />
                  <button
                    type="button"
                    onClick={() => {
                      onCloseFocused();
                      setOpenMenu(null);
                    }}
                    className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left text-rose-200 transition hover:bg-rose-600 hover:text-white"
                  >
                    <span className="inline-flex items-center gap-2">
                      <XCircle className="h-3.5 w-3.5" />
                      <span>{isVi ? 'Đóng cửa sổ đang xem' : 'Close Active Window'}</span>
                    </span>
                    <span className="font-mono text-[10px]">⌘W</span>
                  </button>
                </>
              ) : null}
            </div>
          ) : null}
        </div>

        {/* View Menu — enabled from 1240px+ to prevent mid-desktop crowding */}
        <div className="relative hidden shrink-0 min-[1240px]:block">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'view' ? null : 'view')}
            aria-expanded={openMenu === 'view'}
            className={`shrink-0 whitespace-nowrap rounded px-2 py-0.5 font-medium text-slate-100 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 ${
              openMenu === 'view' ? 'bg-white/20' : 'hover:bg-white/12'
            }`}
          >
            {menuBar.viewMenu}
          </button>

          {openMenu === 'view' ? (
            <div className="macos-popover absolute left-0 top-7 z-50 w-68 rounded-xl p-1.5 text-left text-xs">
              <button
                type="button"
                onClick={() => {
                  onToggleBrowserFullscreen();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-slate-100 transition hover:bg-blue-500"
              >
                <span className="inline-flex items-center gap-2">
                  <Maximize className="h-3.5 w-3.5 text-emerald-300" />
                  <span>
                    {isBrowserFullscreen
                      ? isVi
                        ? 'Thoát Toàn màn hình MacBook'
                        : 'Exit MacBook Full Screen'
                      : isVi
                        ? 'Toàn màn hình MacBook (Full Screen)'
                        : 'Enter MacBook Full Screen'}
                  </span>
                </span>
                <span className="font-mono text-[10px] opacity-75">F11</span>
              </button>

              {focusedSurface !== null ? (
                <button
                  type="button"
                  onClick={() => {
                    onToggleWindowFullscreen();
                    setOpenMenu(null);
                  }}
                  className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-slate-100 transition hover:bg-blue-500"
                >
                  <span>
                    {isWindowFullscreen ? menuBar.restoreAction : menuBar.maximizeAction}
                  </span>
                  <span className="font-mono text-[10px] opacity-75">⌃⌘F</span>
                </button>
              ) : null}

              <button
                type="button"
                onClick={() => {
                  onToggleStageManager();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-slate-100 transition hover:bg-blue-500"
              >
                <span>Stage Manager</span>
                {stageManagerOn ? <Check className="h-3.5 w-3.5 text-cyan-300" /> : null}
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleLaunchpad();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-slate-100 transition hover:bg-blue-500"
              >
                <span className="inline-flex items-center gap-2">
                  <LayoutGrid className="h-3.5 w-3.5 text-fuchsia-300" />
                  <span>{menuBar.showAllAppsAction}</span>
                </span>
              </button>
            </div>
          ) : null}
        </div>

        {/* Window Menu — enabled from 1240px+ */}
        <div className="relative hidden shrink-0 min-[1240px]:block">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'window' ? null : 'window')}
            aria-expanded={openMenu === 'window'}
            className={`shrink-0 whitespace-nowrap rounded px-2 py-0.5 font-medium text-slate-100 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 ${
              openMenu === 'window' ? 'bg-white/20' : 'hover:bg-white/12'
            }`}
          >
            {menuBar.windowMenu}
          </button>

          {openMenu === 'window' ? (
            <div className="macos-popover absolute left-0 top-7 z-50 w-64 rounded-xl p-1.5 text-left text-xs">
              <button
                type="button"
                onClick={() => {
                  onToggleMissionControl();
                  setOpenMenu(null);
                }}
                className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-slate-100 transition hover:bg-blue-500"
              >
                <span className="inline-flex items-center gap-2">
                  <AppWindow className="h-3.5 w-3.5 text-cyan-300" />
                  <span>Mission Control ({openAppIds.length})</span>
                </span>
                <span className="font-mono text-[10px] opacity-75">F3</span>
              </button>

              <div className="my-1 h-px bg-white/12" />

              {openAppIds.length === 0 ? (
                <p className="px-2.5 py-1.5 text-[11px] text-slate-400">
                  {isVi ? 'Chưa mở cửa sổ nào' : 'No open windows'}
                </p>
              ) : (
                openAppIds.map((id) => {
                  const app = apps.find((a) => a.id === id);
                  if (!app) return null;
                  const isMin = minimizedAppIds.includes(id);
                  return (
                    <button
                      key={id}
                      type="button"
                      onClick={() => {
                        onOpenApp(id);
                        setOpenMenu(null);
                      }}
                      className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-slate-100 transition hover:bg-blue-500"
                    >
                      <span className="truncate">{app.shortName}</span>
                      <span className="text-[10px] text-cyan-200">
                        {isMin ? '⎯' : focusedSurface === id ? '✓' : ''}
                      </span>
                    </button>
                  );
                })
              )}
            </div>
          ) : null}
        </div>

        {/* Jury Q&A Menu — shown from 1400px+ so 1024–1399px viewports never crowd or wrap */}
        <button
          type="button"
          onClick={() => onOpenApp('faq')}
          className="hidden shrink-0 whitespace-nowrap rounded px-2 py-0.5 font-medium text-slate-200 transition hover:bg-white/12 hover:text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 min-[1400px]:inline-flex"
        >
          {menuBar.helpMenu}
        </button>
      </div>

      {/* Center Authentic MacBook Pro 16" Camera Notch + Green Privacy LED (shown from 1400px+ to avoid colliding with menus) */}
      <div
        aria-hidden="true"
        title={
          isCameraActive
            ? isVi
              ? 'Đèn báo quyền riêng tư MacBook: Mô phỏng AI Ánh mắt trên RAM đang mở'
              : 'MacBook Privacy LED: In-RAM Gaze AI Simulation Active'
            : 'FaceTime HD Camera'
        }
        className="macos-notch pointer-events-auto absolute left-1/2 top-0 hidden h-6 w-40 -translate-x-1/2 items-center justify-center gap-2.5 rounded-b-xl min-[1400px]:flex"
      >
        <span className="h-2.5 w-2.5 rounded-full bg-slate-900 ring-1 ring-indigo-500/35" />
        <span
          className={`h-1.5 w-1.5 rounded-full transition ${
            isCameraActive
              ? 'bg-emerald-400 shadow-[0_0_8px_#34d399]'
              : 'bg-slate-800/70'
          }`}
        />
      </div>

      {/* Right macOS Status Icons, Full Screen Toggle, Control Center & Clock */}
      <div className="flex shrink-0 items-center gap-1 sm:gap-1.5">
        {focusModeOn ? (
          <span
            title={isVi ? 'Chế độ Tập trung Giờ học đang bật' : 'Study Focus On'}
            className="hidden shrink-0 items-center gap-1 whitespace-nowrap rounded-full bg-indigo-500/25 px-2 py-0.5 text-[10px] font-semibold text-indigo-200 min-[1240px]:inline-flex"
          >
            <Moon className="h-3 w-3 shrink-0 text-indigo-300" />
            <span className="hidden min-[1536px]:inline">Focus</span>
          </span>
        ) : null}

        <span className="hidden shrink-0 items-center gap-1 whitespace-nowrap rounded-full border border-emerald-400/25 bg-emerald-500/15 px-2 py-0.5 text-[10px] font-medium text-emerald-200 min-[1536px]:inline-flex">
          <ShieldCheck className="h-3 w-3 shrink-0 text-emerald-300" />
          <span>Local-first · SQLCipher</span>
        </span>

        {/* Direct 1-Click True Browser Full Screen Button */}
        <button
          type="button"
          onClick={onToggleBrowserFullscreen}
          className={`inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-md border px-2 py-0.5 text-[11px] font-semibold transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 ${
            isBrowserFullscreen
              ? 'border-emerald-400/45 bg-emerald-500/25 text-emerald-100 hover:bg-emerald-500/35'
              : 'border-white/20 bg-white/10 text-white hover:bg-white/20'
          }`}
          title={
            isBrowserFullscreen
              ? isVi
                ? 'Thoát chế độ Toàn màn hình (Esc)'
                : 'Exit Full Screen (Esc)'
              : isVi
                ? 'Mở Toàn màn hình MacBook (Full Screen)'
                : 'Enter MacBook Full Screen'
          }
        >
          {isBrowserFullscreen ? (
            <Minimize className="h-3 w-3 shrink-0 text-emerald-300" />
          ) : (
            <Maximize className="h-3 w-3 shrink-0 text-cyan-300" />
          )}
          <span className="sr-only sm:not-sr-only">
            {isBrowserFullscreen
              ? isVi
                ? 'Thoát Full'
                : 'Exit Full'
              : isVi
                ? 'Full màn hình'
                : 'Full Screen'}
          </span>
        </button>

        {/* Spotlight Search Icon */}
        <button
          type="button"
          onClick={onOpenSpotlight}
          className="inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded px-1.5 py-0.5 text-slate-100 transition hover:bg-white/15 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300"
          aria-label={menuBar.spotlightHint}
          title={`${menuBar.spotlightHint} (⌘K)`}
        >
          <Search className="h-3.5 w-3.5 shrink-0" />
        </button>

        {/* macOS Control Center Button */}
        <div className="relative shrink-0">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'control' ? null : 'control')}
            aria-expanded={openMenu === 'control'}
            aria-label="Control Center"
            title="Control Center"
            className={`inline-flex shrink-0 items-center whitespace-nowrap rounded px-1.5 py-0.5 text-slate-100 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-300 ${
              openMenu === 'control' ? 'bg-white/22' : 'hover:bg-white/15'
            }`}
          >
            <SlidersHorizontal className="h-3.5 w-3.5 shrink-0" />
          </button>

          {openMenu === 'control' ? (
            <MacControlCenter
              locale={locale}
              theme={theme}
              menuBar={menuBar}
              wallpaper={wallpaper}
              brightness={brightness}
              focusModeOn={focusModeOn}
              stageManagerOn={stageManagerOn}
              isBrowserFullscreen={isBrowserFullscreen}
              onSelectTheme={onSelectTheme}
              onSelectWallpaper={onSelectWallpaper}
              onSelectBrightness={onSelectBrightness}
              onToggleFocusMode={onToggleFocusMode}
              onToggleStageManager={onToggleStageManager}
              onToggleBrowserFullscreen={onToggleBrowserFullscreen}
            />
          ) : null}
        </div>

        {/* Light / Dark Appearance Toggle (placed right before Language Switcher) */}
        <button
          type="button"
          data-testid="menubar-theme-toggle"
          onClick={onToggleTheme}
          aria-label={theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark}
          title={theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark}
          className="inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded border border-white/18 bg-white/10 px-1.5 py-0.5 text-[11px] font-semibold text-slate-100 transition hover:bg-white/20 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-400"
        >
          {theme === 'dark' ? (
            <Sun className="h-3.5 w-3.5 shrink-0 text-amber-300" />
          ) : (
            <Moon className="h-3.5 w-3.5 shrink-0 text-indigo-300" />
          )}
          <span className="hidden min-[1400px]:inline">
            {theme === 'dark' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}
          </span>
        </button>

        {/* macOS Input Source Language Pill (VI / EN) */}
        <div
          role="group"
          aria-label="Language switcher"
          className="inline-flex shrink-0 items-center whitespace-nowrap rounded border border-white/18 bg-slate-950/45 p-0.5 text-[10px] font-bold"
        >
          <a
            href="/"
            onClick={handleLocaleClick('vi')}
            aria-current={locale === 'vi' ? 'page' : undefined}
            className={`shrink-0 whitespace-nowrap rounded-[3px] px-1.5 py-0.2 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-400 ${
              locale === 'vi'
                ? 'macos-segment-active'
                : 'text-slate-300 hover:text-white'
            }`}
          >
            VI
          </a>
          <a
            href="/en/"
            onClick={handleLocaleClick('en')}
            aria-current={locale === 'en' ? 'page' : undefined}
            className={`shrink-0 whitespace-nowrap rounded-[3px] px-1.5 py-0.2 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-cyan-400 ${
              locale === 'en'
                ? 'macos-segment-active'
                : 'text-slate-300 hover:text-white'
            }`}
          >
            EN
          </a>
        </div>

        <span
          aria-hidden="true"
          className="hidden shrink-0 items-center gap-1.5 whitespace-nowrap px-1 text-slate-200 min-[1240px]:inline-flex"
        >
          <Wifi className="h-3.5 w-3.5 shrink-0" />
          <span className="font-mono text-[10px] text-slate-300">100%</span>
          <BatteryCharging className="h-4 w-4 shrink-0 text-emerald-300" />
        </span>

        <span className="hidden shrink-0 whitespace-nowrap px-1 font-medium tracking-tight text-white sm:inline-block">
          {clockText}
        </span>
      </div>
    </header>
  );
}
