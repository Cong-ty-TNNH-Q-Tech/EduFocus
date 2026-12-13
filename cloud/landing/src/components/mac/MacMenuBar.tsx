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
  readonly viLocaleHref?: string;
  readonly enLocaleHref?: string;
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
  viLocaleHref = '/',
  enLocaleHref = '/en/',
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
      className="macos-menubar relative z-50 flex h-8 w-full shrink-0 select-none items-center justify-between gap-2 px-2.5 text-[12px] sm:px-3.5 min-[1400px]:px-5"
    >
      {/* Left macOS System & Active Application Menu Bar */}
      <div className="flex min-w-0 shrink items-center gap-0.5 sm:gap-1">
        {/* Top-Left System Crest Menu */}
        <div className="relative shrink-0">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'system' ? null : 'system')}
            aria-expanded={openMenu === 'system'}
            aria-label={menuBar.aboutProjectTitle}
            className={`mac-menubar-btn inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-md px-2 py-0.5 font-bold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              openMenu === 'system' ? 'mac-menubar-btn-active' : ''
            }`}
          >
            <GraduationCap className="h-4 w-4 shrink-0" />
          </button>

          {openMenu === 'system' ? (
            <div className="macos-popover macos-scroll absolute left-0 top-8 z-50 max-h-[calc(100dvh-3rem)] w-72 overflow-y-auto rounded-xl p-1.5 text-left text-xs">
              <button
                type="button"
                onClick={() => {
                  onOpenAboutMac();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left font-medium"
              >
                <span className="inline-flex items-center gap-2">
                  <Info className="h-3.5 w-3.5" />
                  <span>{isVi ? 'Giới thiệu về MacBook Đề tài...' : 'About This MacBook...'}</span>
                </span>
              </button>

              <div className="mac-hr my-1 h-px" />

              <button
                type="button"
                onClick={() => {
                  onToggleLaunchpad();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left"
              >
                <span>{isVi ? 'Bảng ứng dụng Launchpad' : 'Launchpad App Grid'}</span>
                <span className="font-mono text-[10px] opacity-70">F4</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleMissionControl();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left"
              >
                <span>Mission Control</span>
                <span className="font-mono text-[10px] opacity-70">F3</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleBrowserFullscreen();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left"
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
                <span className="font-mono text-[10px] opacity-70">F11</span>
              </button>

              <div className="mac-hr my-1 h-px" />

              <button
                type="button"
                onClick={() => {
                  onCloseAllWindows();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left"
              >
                <span>{isVi ? 'Đóng tất cả cửa sổ (Về Desktop)' : 'Close All Windows'}</span>
                <span className="font-mono text-[10px] opacity-70">⌥⌘W</span>
              </button>

              <div className="mac-hr my-1 h-px" />

              <button
                type="button"
                onClick={() => {
                  onLockScreen();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left"
              >
                <span className="inline-flex items-center gap-2">
                  <Lock className="h-3.5 w-3.5" />
                  <span>{isVi ? 'Màn hình khóa' : 'Lock Screen'}</span>
                </span>
                <span className="font-mono text-[10px] opacity-70">⌃⌘Q</span>
              </button>
            </div>
          ) : null}
        </div>

        {/* Bold Active Application Title */}
        <button
          type="button"
          onClick={() => {
            if (focusedSurface === null) {
              onOpenFinder();
            }
          }}
          className="mac-menubar-btn max-w-[5.75rem] shrink truncate whitespace-nowrap rounded-md px-2 py-0.5 font-bold tracking-tight focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 sm:max-w-[11rem] lg:max-w-none"
        >
          {activeMenuTitle}
        </button>

        {/* Project / Apps Dropdown */}
        <div className="relative shrink-0">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'file' ? null : 'file')}
            aria-expanded={openMenu === 'file'}
            aria-controls="macos-file-apps-menu"
            className={`mac-menubar-btn shrink-0 whitespace-nowrap rounded-md px-2 py-0.5 font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              openMenu === 'file' ? 'mac-menubar-btn-active' : ''
            }`}
          >
            {menuBar.fileMenu}
          </button>

          {openMenu === 'file' ? (
            <div
              id="macos-file-apps-menu"
              className="macos-popover macos-scroll absolute left-0 top-8 z-50 max-h-[calc(100dvh-3rem)] w-72 overflow-y-auto rounded-xl p-1.5 text-left text-xs"
            >
              <button
                type="button"
                onClick={() => {
                  onOpenFinder();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-left"
              >
                <MacAppIcon appId="finder" size="xs" />
                <span className="flex-1 font-medium">
                  {isVi ? 'Mở Finder (Thư mục Ứng dụng)' : 'Open Finder (Applications)'}
                </span>
                <span className="font-mono text-[10px] opacity-70">⌘N</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onOpenApp('authors');
                  setOpenMenu(null);
                }}
                className="mac-pill-indigo mt-1 flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-left font-semibold transition hover:brightness-105 min-[1240px]:hidden"
              >
                <span>{isVi ? 'Hồ sơ 2 tác giả' : '2 Student Authors'}</span>
                <span className="font-mono text-[10px] opacity-85">11B5 · 10C1</span>
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleTheme();
                }}
                aria-label={
                  theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark
                }
                className="mac-chip mt-1 flex min-h-11 w-full items-center justify-between gap-2 rounded-lg px-2.5 py-2 text-left font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 min-[1240px]:hidden"
              >
                <span className="inline-flex items-center gap-2">
                  {theme === 'dark' ? (
                    <Sun className="mac-accent-amber h-4 w-4 shrink-0" />
                  ) : (
                    <Moon className="mac-accent-indigo h-4 w-4 shrink-0" />
                  )}
                  <span>
                    {theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark}
                  </span>
                </span>
                <span className="font-mono text-[10px] opacity-80">
                  {theme === 'dark' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}
                </span>
              </button>

              <div className="mac-hr my-1 h-px" />

              {apps.map((app) => (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => {
                    onOpenApp(app.id);
                    setOpenMenu(null);
                  }}
                  className="mac-menu-item flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-left"
                >
                  <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                  <span className="min-w-0 flex-1 truncate">{app.shortName}</span>
                  {openAppIds.includes(app.id) ? (
                    <span className="h-1.5 w-1.5 rounded-full bg-sky-500" />
                  ) : null}
                </button>
              ))}

              {focusedSurface !== null ? (
                <>
                  <div className="mac-hr my-1 h-px" />
                  <button
                    type="button"
                    onClick={() => {
                      onCloseFocused();
                      setOpenMenu(null);
                    }}
                    className="mac-accent-rose flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 text-left font-medium transition hover:bg-rose-600 hover:text-white"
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

        {/* View Menu — enabled on Laptop & Desktop (1024px+) */}
        <div className="relative hidden shrink-0 lg:block">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'view' ? null : 'view')}
            aria-expanded={openMenu === 'view'}
            className={`mac-menubar-btn shrink-0 whitespace-nowrap rounded-md px-2 py-0.5 font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              openMenu === 'view' ? 'mac-menubar-btn-active' : ''
            }`}
          >
            {menuBar.viewMenu}
          </button>

          {openMenu === 'view' ? (
            <div className="macos-popover macos-scroll absolute left-0 top-8 z-50 max-h-[calc(100dvh-3rem)] w-72 overflow-y-auto rounded-xl p-1.5 text-left text-xs">
              <button
                type="button"
                onClick={() => {
                  onToggleBrowserFullscreen();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5"
              >
                <span className="inline-flex items-center gap-2">
                  <Maximize className="mac-accent-emerald h-3.5 w-3.5" />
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
                <span className="font-mono text-[10px] opacity-70">F11</span>
              </button>

              {focusedSurface !== null ? (
                <button
                  type="button"
                  onClick={() => {
                    onToggleWindowFullscreen();
                    setOpenMenu(null);
                  }}
                  className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5"
                >
                  <span>
                    {isWindowFullscreen ? menuBar.restoreAction : menuBar.maximizeAction}
                  </span>
                  <span className="font-mono text-[10px] opacity-70">⌃⌘F</span>
                </button>
              ) : null}

              <button
                type="button"
                onClick={() => {
                  onToggleStageManager();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5"
              >
                <span>Stage Manager</span>
                {stageManagerOn ? <Check className="mac-accent-cyan h-3.5 w-3.5" /> : null}
              </button>

              <button
                type="button"
                onClick={() => {
                  onToggleLaunchpad();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5"
              >
                <span className="inline-flex items-center gap-2">
                  <LayoutGrid className="mac-accent-violet h-3.5 w-3.5" />
                  <span>{menuBar.showAllAppsAction}</span>
                </span>
              </button>
            </div>
          ) : null}
        </div>

        {/* Window Menu — enabled on Laptop & Desktop (1024px+) */}
        <div className="relative hidden shrink-0 lg:block">
          <button
            type="button"
            onClick={() => setOpenMenu(openMenu === 'window' ? null : 'window')}
            aria-expanded={openMenu === 'window'}
            className={`mac-menubar-btn shrink-0 whitespace-nowrap rounded-md px-2 py-0.5 font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              openMenu === 'window' ? 'mac-menubar-btn-active' : ''
            }`}
          >
            {menuBar.windowMenu}
          </button>

          {openMenu === 'window' ? (
            <div className="macos-popover macos-scroll absolute left-0 top-8 z-50 max-h-[calc(100dvh-3rem)] w-64 overflow-y-auto rounded-xl p-1.5 text-left text-xs">
              <button
                type="button"
                onClick={() => {
                  onToggleMissionControl();
                  setOpenMenu(null);
                }}
                className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5"
              >
                <span className="inline-flex items-center gap-2">
                  <AppWindow className="mac-accent-cyan h-3.5 w-3.5" />
                  <span>Mission Control ({openAppIds.length})</span>
                </span>
                <span className="font-mono text-[10px] opacity-70">F3</span>
              </button>

              <div className="mac-hr my-1 h-px" />

              {openAppIds.length === 0 ? (
                <p className="mac-text-muted px-2.5 py-1.5 text-[11px]">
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
                      className="mac-menu-item flex w-full items-center justify-between rounded-lg px-2.5 py-1.5"
                    >
                      <span className="truncate">{app.shortName}</span>
                      <span className="mac-accent-cyan text-[10px] font-bold">
                        {isMin ? '⎯' : focusedSurface === id ? '✓' : ''}
                      </span>
                    </button>
                  );
                })
              )}
            </div>
          ) : null}
        </div>

        {/* Jury Q&A Menu — shown from 1400px+ */}
        <button
          type="button"
          onClick={() => onOpenApp('faq')}
          className="mac-menubar-btn hidden shrink-0 whitespace-nowrap rounded-md px-2 py-0.5 font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 min-[1400px]:inline-flex"
        >
          {menuBar.helpMenu}
        </button>
      </div>

      {/* Center Authentic MacBook Pro 16" Camera Notch + Green Privacy LED (1400px+) */}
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
        <span className="h-2.5 w-2.5 rounded-full bg-slate-900 ring-1 ring-indigo-400/40" />
        <span
          className={`h-1.5 w-1.5 rounded-full transition ${
            isCameraActive
              ? 'bg-emerald-400 shadow-[0_0_8px_#34d399]'
              : 'bg-slate-700'
          }`}
        />
      </div>

      {/* Right macOS Status Icons, Full Screen Toggle, Theme Toggle, Control Center & Clock */}
      <div className="flex shrink-0 items-center gap-1 sm:gap-1.5">
        {focusModeOn ? (
          <span
            title={isVi ? 'Chế độ Tập trung Giờ học đang bật' : 'Study Focus On'}
            className="mac-pill-indigo hidden shrink-0 items-center gap-1 whitespace-nowrap rounded-full px-2 py-0.5 text-[10px] font-semibold min-[1240px]:inline-flex"
          >
            <Moon className="h-3 w-3 shrink-0" />
            <span className="hidden min-[1536px]:inline">Focus</span>
          </span>
        ) : null}

        <span className="mac-pill-emerald hidden shrink-0 items-center gap-1 whitespace-nowrap rounded-full px-2 py-0.5 text-[10px] font-semibold min-[1536px]:inline-flex">
          <ShieldCheck className="h-3 w-3 shrink-0" />
          <span>Local-first · SQLCipher</span>
        </span>

        {/* Direct 1-Click True Browser Full Screen Button */}
        <button
          type="button"
          onClick={onToggleBrowserFullscreen}
          className={`inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-md px-2 py-0.5 text-[11px] font-semibold transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
            isBrowserFullscreen ? 'mac-pill-emerald' : 'mac-chip'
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
            <Minimize className="mac-accent-emerald h-3 w-3 shrink-0" />
          ) : (
            <Maximize className="mac-accent-cyan h-3 w-3 shrink-0" />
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
          className="mac-menubar-btn inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-md px-1.5 py-0.5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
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
            className={`mac-menubar-btn inline-flex shrink-0 items-center whitespace-nowrap rounded-md px-1.5 py-0.5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              openMenu === 'control' ? 'mac-menubar-btn-active' : ''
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

        {/* Light / Dark Appearance Toggle */}
        <button
          type="button"
          data-testid="menubar-theme-toggle"
          onClick={onToggleTheme}
          aria-label={theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark}
          title={theme === 'dark' ? menuBar.themeSwitchToLight : menuBar.themeSwitchToDark}
          className="mac-chip inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-md px-1.5 py-0.5 text-[11px] font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
        >
          {theme === 'dark' ? (
            <Sun className="mac-accent-amber h-3.5 w-3.5 shrink-0" />
          ) : (
            <Moon className="mac-accent-indigo h-3.5 w-3.5 shrink-0" />
          )}
          <span className="hidden min-[1400px]:inline">
            {theme === 'dark' ? menuBar.themeLightLabel : menuBar.themeDarkLabel}
          </span>
        </button>

        {/* macOS Input Source Language Pill (VI / EN) */}
        <div
          role="group"
          aria-label="Language switcher"
          className="mac-segmented inline-flex shrink-0 items-center whitespace-nowrap rounded-md p-0.5 text-[10px] font-bold"
        >
          <a
            href={viLocaleHref}
            onClick={handleLocaleClick('vi')}
            aria-current={locale === 'vi' ? 'page' : undefined}
            className={`shrink-0 whitespace-nowrap rounded-[4px] px-1.5 py-0.5 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              locale === 'vi' ? 'macos-segment-active' : 'mac-text-secondary'
            }`}
          >
            VI
          </a>
          <a
            href={enLocaleHref}
            onClick={handleLocaleClick('en')}
            aria-current={locale === 'en' ? 'page' : undefined}
            className={`shrink-0 whitespace-nowrap rounded-[4px] px-1.5 py-0.5 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${
              locale === 'en' ? 'macos-segment-active' : 'mac-text-secondary'
            }`}
          >
            EN
          </a>
        </div>

        <span
          aria-hidden="true"
          className="mac-text-secondary hidden shrink-0 items-center gap-1.5 whitespace-nowrap px-1 min-[1240px]:inline-flex"
        >
          <Wifi className="h-3.5 w-3.5 shrink-0" />
          <span className="font-mono text-[10px]">100%</span>
          <BatteryCharging className="mac-accent-emerald h-4 w-4 shrink-0" />
        </span>

        <span className="mac-text-primary hidden shrink-0 whitespace-nowrap px-1 font-medium tracking-tight sm:inline-block">
          {clockText}
        </span>
      </div>
    </header>
  );
}
