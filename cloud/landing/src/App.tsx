import { useCallback, useEffect, useState } from 'react';
import {
  MAC_APP_ORDER,
  MAC_DESKTOP_CONTENT,
  type Locale,
  type MacAppId,
} from './data/macDesktopData';
import { MacMenuBar, type ActiveSurfaceKind } from './components/mac/MacMenuBar';
import type {
  MacBrightnessLevel,
  MacWallpaperId,
} from './components/mac/MacControlCenter';
import { useLandingTheme } from './theme/landingTheme';
import { MacDesktopSurface } from './components/mac/MacDesktopSurface';
import { MacWindow } from './components/mac/MacWindow';
import { MacDock } from './components/mac/MacDock';
import { MacLaunchpadModal } from './components/mac/MacLaunchpadModal';
import { MacSpotlightModal } from './components/mac/MacSpotlightModal';
import { MacAboutModal } from './components/mac/MacAboutModal';
import { MacMissionControlModal } from './components/mac/MacMissionControlModal';
import { MacLockScreen } from './components/mac/MacLockScreen';
import { MacContextMenu, type ContextZone } from './components/mac/MacContextMenu';
import { MobileLandingShell } from './components/mobile/MobileLandingShell';
import { OverviewAppView } from './components/apps/OverviewAppView';
import { AuthorsAppView } from './components/apps/AuthorsAppView';
import { FeaturesAiAppView } from './components/apps/FeaturesAiAppView';
import { ArchitectureAppView } from './components/apps/ArchitectureAppView';
import { PrivacyAppView } from './components/apps/PrivacyAppView';
import { PlansAppView } from './components/apps/PlansAppView';
import { JuryFaqAppView } from './components/apps/JuryFaqAppView';
import { MacFinderView } from './components/apps/MacFinderView';
import { MacTrashView } from './components/apps/MacTrashView';

export const KNOWN_ROUTE_SLUGS = [
  'privacy',
  'dpia',
  'security',
  'architecture',
  'plans',
  'features',
  'authors',
  'faq',
] as const;

export type LandingRouteSlug = (typeof KNOWN_ROUTE_SLUGS)[number];

export interface AppProps {
  readonly initialLocale?: Locale;
  readonly initialAppId?: MacAppId;
  readonly initialRouteSlug?: LandingRouteSlug;
}

const WALLPAPER_CLASS_MAP: Record<MacWallpaperId, string> = {
  sequoia: 'macos-wallpaper-sequoia',
  sonoma: 'macos-wallpaper-sonoma',
  monterey: 'macos-wallpaper-monterey',
  midnight: 'macos-wallpaper-midnight',
};

const WALLPAPER_ORDER: readonly MacWallpaperId[] = [
  'sequoia',
  'sonoma',
  'monterey',
  'midnight',
];

export function extractKnownRouteSlug(pathname: string): LandingRouteSlug | null {
  const normalizedPath = pathname
    .replace(/^\/en(?=\/|$)/i, '')
    .replace(/^\/+|\/+$/g, '')
    .toLowerCase();
  if ((KNOWN_ROUTE_SLUGS as readonly string[]).includes(normalizedPath)) {
    return normalizedPath as LandingRouteSlug;
  }
  return null;
}

export function buildLocalizedRoutePath(
  targetLocale: Locale,
  routeSlug?: LandingRouteSlug | null,
): string {
  if (routeSlug) {
    return targetLocale === 'en' ? `/en/${routeSlug}/` : `/${routeSlug}/`;
  }
  return targetLocale === 'en' ? '/en/' : '/';
}

export function parseRouteOrHashAppId(pathname: string, hash: string): MacAppId | null {
  const cleanedHash = hash.replace(/^#/, '').trim().toLowerCase();
  if (cleanedHash === 'dpia' || cleanedHash === 'security') {
    return 'privacy';
  }
  if ((MAC_APP_ORDER as readonly string[]).includes(cleanedHash)) {
    return cleanedHash as MacAppId;
  }

  const normalizedPath = pathname
    .replace(/^\/en(?=\/|$)/i, '')
    .replace(/^\/+|\/+$/g, '')
    .toLowerCase();

  switch (normalizedPath) {
    case 'privacy':
    case 'dpia':
    case 'security':
      return 'privacy';
    case 'architecture':
      return 'architecture';
    case 'plans':
      return 'plans';
    case 'features':
      return 'features';
    case 'authors':
      return 'authors';
    case 'faq':
      return 'faq';
    default:
      return null;
  }
}

function resolveContextZone(x: number, y: number): ContextZone {
  const w = typeof window !== 'undefined' && window.innerWidth > 0 ? window.innerWidth : 1280;
  const h = typeof window !== 'undefined' && window.innerHeight > 0 ? window.innerHeight : 800;
  const col = x < w * 0.34 ? 'l' : x < w * 0.68 ? 'c' : 'r';
  const row = y < h * 0.34 ? 't' : y < h * 0.68 ? 'm' : 'b';
  return `${row}${col}` as ContextZone;
}

export function App({ initialLocale = 'vi', initialAppId, initialRouteSlug }: AppProps) {
  const [locale, setLocale] = useState<Locale>(initialLocale);
  const [routeSlug, setRouteSlug] = useState<LandingRouteSlug | null>(initialRouteSlug ?? null);
  const { theme, preference: themePreference, setTheme, toggleTheme } = useLandingTheme();

  // Clean MacBook Desktop on boot (unless deep-linked via /privacy, /dpia, /security, /architecture, etc.)
  const [openAppIds, setOpenAppIds] = useState<readonly MacAppId[]>(
    initialAppId ? [initialAppId] : [],
  );
  const [minimizedAppIds, setMinimizedAppIds] = useState<readonly MacAppId[]>([]);
  const [isFinderOpen, setIsFinderOpen] = useState<boolean>(false);
  const [isTrashOpen, setIsTrashOpen] = useState<boolean>(false);
  const [focusedSurface, setFocusedSurface] = useState<ActiveSurfaceKind>(initialAppId ?? null);
  const [bouncingId, setBouncingId] = useState<string | null>(null);

  // Fullscreen, responsive Mobile mode (< 768px) & MacBook OS settings
  const [isMobileViewport, setIsMobileViewport] = useState<boolean>(false);
  const [isWindowFullscreen, setIsWindowFullscreen] = useState<boolean>(false);
  const [isBrowserFullscreen, setIsBrowserFullscreen] = useState<boolean>(false);
  const [wallpaper, setWallpaper] = useState<MacWallpaperId>('sequoia');
  const [brightness, setBrightness] = useState<MacBrightnessLevel>('full');
  const [focusModeOn, setFocusModeOn] = useState<boolean>(true);
  const [stageManagerOn, setStageManagerOn] = useState<boolean>(false);

  // macOS System Modals
  const [isLaunchpadOpen, setIsLaunchpadOpen] = useState<boolean>(false);
  const [isSpotlightOpen, setIsSpotlightOpen] = useState<boolean>(false);
  const [isAboutMacOpen, setIsAboutMacOpen] = useState<boolean>(false);
  const [isMissionControlOpen, setIsMissionControlOpen] = useState<boolean>(false);
  const [isLocked, setIsLocked] = useState<boolean>(false);
  const [contextZone, setContextZone] = useState<ContextZone | null>(null);

  const content = MAC_DESKTOP_CONTENT[locale];

  useEffect(() => {
    document.documentElement.lang = locale;
    document.title = content.metaTitle;
  }, [locale, content.metaTitle]);

  const triggerBounce = useCallback((id: string) => {
    setBouncingId(id);
    window.setTimeout(() => {
      setBouncingId((curr) => (curr === id ? null : curr));
    }, 650);
  }, []);

  const handleOpenApp = useCallback(
    (id: MacAppId) => {
      setOpenAppIds((prev) => {
        const without = prev.filter((item) => item !== id);
        if (!prev.includes(id)) {
          triggerBounce(id);
        }
        return [...without, id];
      });
      setMinimizedAppIds((prev) => prev.filter((item) => item !== id));
      setFocusedSurface(id);
      setIsLaunchpadOpen(false);
      setIsSpotlightOpen(false);
      setIsMissionControlOpen(false);
      setContextZone(null);

      if (typeof window !== 'undefined') {
        window.history.replaceState(null, '', `${window.location.pathname}#${id}`);
      }
    },
    [triggerBounce],
  );

  const handleOpenFinder = useCallback(() => {
    if (!isFinderOpen) {
      triggerBounce('finder');
    }
    setIsFinderOpen(true);
    setFocusedSurface('finder');
    setIsLaunchpadOpen(false);
    setIsSpotlightOpen(false);
    setIsMissionControlOpen(false);
    setContextZone(null);
  }, [isFinderOpen, triggerBounce]);

  const handleOpenTrash = useCallback(() => {
    setIsTrashOpen(true);
    setFocusedSurface('trash');
    setIsLaunchpadOpen(false);
    setIsSpotlightOpen(false);
    setIsMissionControlOpen(false);
    setContextZone(null);
  }, []);

  const findNextFocusAfterClosing = useCallback(
    (
      nextOpenApps: readonly MacAppId[],
      nextMinApps: readonly MacAppId[],
      nextFinder: boolean,
      nextTrash: boolean,
    ): ActiveSurfaceKind => {
      const visibleApps = nextOpenApps.filter((a) => !nextMinApps.includes(a));
      if (visibleApps.length > 0) {
        return visibleApps[visibleApps.length - 1];
      }
      if (nextFinder) {
        return 'finder';
      }
      if (nextTrash) {
        return 'trash';
      }
      return null;
    },
    [],
  );

  const handleCloseAppById = useCallback(
    (id: MacAppId) => {
      const nextOpen = openAppIds.filter((item) => item !== id);
      const nextMin = minimizedAppIds.filter((item) => item !== id);
      setOpenAppIds(nextOpen);
      setMinimizedAppIds(nextMin);
      if (focusedSurface === id) {
        const nextFocus = findNextFocusAfterClosing(nextOpen, nextMin, isFinderOpen, isTrashOpen);
        setFocusedSurface(nextFocus);
        if (nextFocus === null) {
          setIsWindowFullscreen(false);
          if (typeof window !== 'undefined') {
            window.history.replaceState(null, '', window.location.pathname);
          }
        }
      }
    },
    [
      findNextFocusAfterClosing,
      focusedSurface,
      isFinderOpen,
      isTrashOpen,
      minimizedAppIds,
      openAppIds,
    ],
  );

  const handleCloseFocusedWindow = useCallback(() => {
    if (focusedSurface === null) {
      return;
    }
    if (focusedSurface === 'finder') {
      setIsFinderOpen(false);
      const next = findNextFocusAfterClosing(openAppIds, minimizedAppIds, false, isTrashOpen);
      setFocusedSurface(next);
      if (next === null) setIsWindowFullscreen(false);
      return;
    }
    if (focusedSurface === 'trash') {
      setIsTrashOpen(false);
      const next = findNextFocusAfterClosing(openAppIds, minimizedAppIds, isFinderOpen, false);
      setFocusedSurface(next);
      if (next === null) setIsWindowFullscreen(false);
      return;
    }
    handleCloseAppById(focusedSurface);
  }, [
    findNextFocusAfterClosing,
    focusedSurface,
    handleCloseAppById,
    isFinderOpen,
    isTrashOpen,
    minimizedAppIds,
    openAppIds,
  ]);

  const handleMinimizeFocusedWindow = useCallback(() => {
    setIsWindowFullscreen(false);
    if (focusedSurface === null) {
      return;
    }
    if (focusedSurface === 'finder') {
      setIsFinderOpen(false);
      setFocusedSurface(
        findNextFocusAfterClosing(openAppIds, minimizedAppIds, false, isTrashOpen),
      );
      return;
    }
    if (focusedSurface === 'trash') {
      setIsTrashOpen(false);
      setFocusedSurface(
        findNextFocusAfterClosing(openAppIds, minimizedAppIds, isFinderOpen, false),
      );
      return;
    }
    const nextMin = minimizedAppIds.includes(focusedSurface)
      ? minimizedAppIds
      : [...minimizedAppIds, focusedSurface];
    setMinimizedAppIds(nextMin);
    setFocusedSurface(
      findNextFocusAfterClosing(openAppIds, nextMin, isFinderOpen, isTrashOpen),
    );
  }, [
    findNextFocusAfterClosing,
    focusedSurface,
    isFinderOpen,
    isTrashOpen,
    minimizedAppIds,
    openAppIds,
  ]);

  const handleCloseAllWindows = useCallback(() => {
    setOpenAppIds([]);
    setMinimizedAppIds([]);
    setIsFinderOpen(false);
    setIsTrashOpen(false);
    setFocusedSurface(null);
    setIsWindowFullscreen(false);
    if (typeof window !== 'undefined') {
      window.history.replaceState(null, '', window.location.pathname);
    }
  }, []);

  const handleToggleBrowserFullscreen = useCallback(() => {
    if (typeof document === 'undefined') {
      return;
    }
    if (!document.fullscreenElement) {
      if (typeof document.documentElement.requestFullscreen === 'function') {
        void document.documentElement
          .requestFullscreen()
          .then(() => setIsBrowserFullscreen(true))
          .catch(() => setIsWindowFullscreen((prev) => !prev));
      } else {
        setIsWindowFullscreen((prev) => !prev);
      }
    } else if (typeof document.exitFullscreen === 'function') {
      void document
        .exitFullscreen()
        .then(() => setIsBrowserFullscreen(false))
        .catch(() => {});
    }
  }, []);

  // Mount-only URL/hash sync, browser fullscreen tracking, and responsive Mobile (<768px) detection
  useEffect(() => {
    if (typeof window === 'undefined') {
      return;
    }

    const syncFromLocation = () => {
      const fromRouteOrHash = parseRouteOrHashAppId(
        window.location.pathname,
        window.location.hash,
      );
      if (fromRouteOrHash) {
        setOpenAppIds((prev) =>
          prev.includes(fromRouteOrHash) ? prev : [...prev, fromRouteOrHash],
        );
        setMinimizedAppIds((prev) => prev.filter((item) => item !== fromRouteOrHash));
        setFocusedSurface(fromRouteOrHash);
      }
    };

    if (!initialAppId) {
      syncFromLocation();
    }

    const syncViewportMode = () => {
      if (window.innerWidth > 0) {
        setIsMobileViewport(window.innerWidth < 768);
      }
    };
    syncViewportMode();

    const handleFullscreenChange = () => {
      setIsBrowserFullscreen(Boolean(document.fullscreenElement));
    };

    document.addEventListener('fullscreenchange', handleFullscreenChange);
    window.addEventListener('resize', syncViewportMode);
    window.addEventListener('popstate', syncFromLocation);
    window.addEventListener('hashchange', syncFromLocation);
    return () => {
      document.removeEventListener('fullscreenchange', handleFullscreenChange);
      window.removeEventListener('resize', syncViewportMode);
      window.removeEventListener('popstate', syncFromLocation);
      window.removeEventListener('hashchange', syncFromLocation);
    };
  }, [initialAppId]);

  // Global keyboard shortcuts & Esc modal dismissal (decoupled from URL/hash sync)
  useEffect(() => {
    if (typeof window === 'undefined') {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (isLocked) {
        return;
      }

      if (event.key === 'Escape') {
        if (contextZone !== null) {
          event.preventDefault();
          setContextZone(null);
          return;
        }
        if (isMissionControlOpen) {
          event.preventDefault();
          setIsMissionControlOpen(false);
          return;
        }
        if (isAboutMacOpen) {
          event.preventDefault();
          setIsAboutMacOpen(false);
          return;
        }
        if (isSpotlightOpen) {
          event.preventDefault();
          setIsSpotlightOpen(false);
          return;
        }
        if (isLaunchpadOpen) {
          event.preventDefault();
          setIsLaunchpadOpen(false);
          return;
        }
        if (isWindowFullscreen) {
          event.preventDefault();
          setIsWindowFullscreen(false);
        }
        return;
      }

      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
        event.preventDefault();
        setIsSpotlightOpen((prev) => !prev);
        setIsLaunchpadOpen(false);
        return;
      }
      if (event.key === 'F4') {
        event.preventDefault();
        setIsLaunchpadOpen((prev) => !prev);
        return;
      }
      if (event.key === 'F3') {
        event.preventDefault();
        setIsMissionControlOpen((prev) => !prev);
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => {
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, [
    contextZone,
    isAboutMacOpen,
    isLaunchpadOpen,
    isLocked,
    isMissionControlOpen,
    isSpotlightOpen,
    isWindowFullscreen,
  ]);

  const handleSelectLocale = useCallback(
    (next: Locale) => {
      if (next === locale) {
        return;
      }
      const nextSlug =
        typeof window !== 'undefined'
          ? (extractKnownRouteSlug(window.location.pathname) ?? routeSlug)
          : routeSlug;
      setLocale(next);
      setRouteSlug(nextSlug);
      if (typeof window !== 'undefined') {
        const targetPath = buildLocalizedRoutePath(next, nextSlug);
        const hash = window.location.hash ?? '';
        window.history.replaceState(null, '', `${targetPath}${hash}`);
      }
    },
    [locale, routeSlug],
  );

  const renderAppBodyById = (appId: MacAppId) => {
    switch (appId) {
      case 'overview':
        return (
          <OverviewAppView
            locale={locale}
            content={content.overviewApp}
            onOpenApp={handleOpenApp}
          />
        );
      case 'authors':
        return <AuthorsAppView content={content.authorsApp} />;
      case 'features':
        return <FeaturesAiAppView content={content.featuresApp} />;
      case 'architecture':
        return <ArchitectureAppView content={content.architectureApp} />;
      case 'privacy':
        return <PrivacyAppView locale={locale} content={content.privacyApp} />;
      case 'plans':
        return <PlansAppView content={content.plansApp} />;
      case 'faq':
        return <JuryFaqAppView content={content.faqApp} />;
    }
  };

  const renderFocusedWindow = () => {
    if (focusedSurface === null) {
      return null;
    }

    const visibleOpenCount =
      openAppIds.filter((id) => !minimizedAppIds.includes(id)).length +
      (isFinderOpen ? 1 : 0) +
      (isTrashOpen ? 1 : 0);

    if (focusedSurface === 'finder') {
      return (
        <MacWindow
          locale={locale}
          windowId="finder"
          windowTitle={
            locale === 'vi'
              ? 'Finder — Macintosh HD ▸ Ứng dụng Đề tài EduFocus'
              : 'Finder — Macintosh HD ▸ EduFocus Applications'
          }
          apps={content.apps}
          showAppSidebar={true}
          isWindowFullscreen={isWindowFullscreen}
          hasBackgroundWindows={visibleOpenCount > 1}
          onSelectApp={handleOpenApp}
          onCloseWindow={handleCloseFocusedWindow}
          onMinimizeWindow={handleMinimizeFocusedWindow}
          onToggleWindowFullscreen={() => setIsWindowFullscreen((prev) => !prev)}
          onOpenLaunchpad={() => setIsLaunchpadOpen(true)}
          onOpenSpotlight={() => setIsSpotlightOpen(true)}
        >
          <MacFinderView
            locale={locale}
            apps={content.apps}
            authors={content.authorsApp.members}
            onOpenApp={handleOpenApp}
          />
        </MacWindow>
      );
    }

    if (focusedSurface === 'trash') {
      return (
        <MacWindow
          locale={locale}
          windowId="trash"
          windowTitle={locale === 'vi' ? 'Thùng rác — macOS Finder' : 'Trash — macOS Finder'}
          apps={content.apps}
          showAppSidebar={false}
          isWindowFullscreen={isWindowFullscreen}
          hasBackgroundWindows={visibleOpenCount > 1}
          onSelectApp={handleOpenApp}
          onCloseWindow={handleCloseFocusedWindow}
          onMinimizeWindow={handleMinimizeFocusedWindow}
          onToggleWindowFullscreen={() => setIsWindowFullscreen((prev) => !prev)}
          onOpenLaunchpad={() => setIsLaunchpadOpen(true)}
          onOpenSpotlight={() => setIsSpotlightOpen(true)}
        >
          <MacTrashView locale={locale} onOpenApp={handleOpenApp} />
        </MacWindow>
      );
    }

    if (minimizedAppIds.includes(focusedSurface)) {
      return null;
    }

    const activeApp =
      content.apps.find((a) => a.id === focusedSurface) ?? content.apps[0];
    const bodyNode = renderAppBodyById(activeApp.id);

    return (
      <MacWindow
        locale={locale}
        windowId={activeApp.id}
        windowTitle={activeApp.windowTitle}
        gradientClass={activeApp.gradientClass}
        apps={content.apps}
        showAppSidebar={true}
        isWindowFullscreen={isWindowFullscreen}
        hasBackgroundWindows={visibleOpenCount > 1}
        onSelectApp={handleOpenApp}
        onCloseWindow={handleCloseFocusedWindow}
        onMinimizeWindow={handleMinimizeFocusedWindow}
        onToggleWindowFullscreen={() => setIsWindowFullscreen((prev) => !prev)}
        onOpenLaunchpad={() => setIsLaunchpadOpen(true)}
        onOpenSpotlight={() => setIsSpotlightOpen(true)}
      >
        {bodyNode}
      </MacWindow>
    );
  };

  const wallpaperClass = WALLPAPER_CLASS_MAP[wallpaper];
  const mobileActiveAppId: MacAppId | null =
    focusedSurface !== null && focusedSurface !== 'finder' && focusedSurface !== 'trash'
      ? focusedSurface
      : null;

  if (isMobileViewport) {
    return (
      <>
        <MobileLandingShell
          locale={locale}
          viLocaleHref={buildLocalizedRoutePath('vi', routeSlug)}
          enLocaleHref={buildLocalizedRoutePath('en', routeSlug)}
          theme={theme}
          wallpaper={wallpaper}
          wallpaperClass={wallpaperClass}
          content={content}
          activeAppId={mobileActiveAppId}
          activeAppNode={mobileActiveAppId ? renderAppBodyById(mobileActiveAppId) : null}
          onSelectApp={handleOpenApp}
          onGoHome={handleCloseAllWindows}
          onToggleTheme={toggleTheme}
          onSelectWallpaper={setWallpaper}
          onSelectLocale={handleSelectLocale}
          onOpenSpotlight={() => setIsSpotlightOpen(true)}
        />
        <MacSpotlightModal
          isOpen={isSpotlightOpen}
          locale={locale}
          data={content}
          onSelectApp={handleOpenApp}
          onClose={() => setIsSpotlightOpen(false)}
        />
      </>
    );
  }

  return (
    <div
      className={`${wallpaperClass} mac-text-primary relative flex h-dvh w-full flex-col justify-between overflow-hidden select-none`}
    >
      {/* Display Brightness Simulation Overlay (Control Center) */}
      {brightness !== 'full' ? (
        <div
          aria-hidden="true"
          className={`pointer-events-none fixed inset-0 z-40 ${
            brightness === 'comfortable' ? 'bg-black/15' : 'bg-black/32'
          }`}
        />
      ) : null}

      <a
        href="#main-content"
        className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-10 focus:z-50 focus:rounded-xl focus:bg-blue-600 focus:px-4 focus:py-2 focus:text-xs focus:font-bold focus:text-white focus:shadow-lg"
      >
        {content.skipLink}
      </a>

      <MacMenuBar
        locale={locale}
        viLocaleHref={buildLocalizedRoutePath('vi', routeSlug)}
        enLocaleHref={buildLocalizedRoutePath('en', routeSlug)}
        theme={theme}
        themePreference={themePreference}
        menuBar={content.menuBar}
        apps={content.apps}
        focusedSurface={focusedSurface}
        openAppIds={openAppIds}
        minimizedAppIds={minimizedAppIds}
        isWindowFullscreen={isWindowFullscreen}
        isBrowserFullscreen={isBrowserFullscreen}
        wallpaper={wallpaper}
        brightness={brightness}
        focusModeOn={focusModeOn}
        stageManagerOn={stageManagerOn}
        onOpenApp={handleOpenApp}
        onOpenFinder={handleOpenFinder}
        onCloseFocused={handleCloseFocusedWindow}
        onCloseAllWindows={handleCloseAllWindows}
        onToggleWindowFullscreen={() => setIsWindowFullscreen((prev) => !prev)}
        onToggleBrowserFullscreen={handleToggleBrowserFullscreen}
        onToggleLaunchpad={() => {
          setIsSpotlightOpen(false);
          setIsLaunchpadOpen((prev) => !prev);
        }}
        onToggleMissionControl={() => {
          setIsLaunchpadOpen(false);
          setIsMissionControlOpen((prev) => !prev);
        }}
        onOpenSpotlight={() => {
          setIsLaunchpadOpen(false);
          setIsSpotlightOpen(true);
        }}
        onOpenAboutMac={() => setIsAboutMacOpen(true)}
        onLockScreen={() => setIsLocked(true)}
        onSelectWallpaper={setWallpaper}
        onSelectBrightness={setBrightness}
        onToggleFocusMode={() => setFocusModeOn((prev) => !prev)}
        onToggleStageManager={() => setStageManagerOn((prev) => !prev)}
        onToggleTheme={toggleTheme}
        onSelectTheme={setTheme}
        onSelectLocale={handleSelectLocale}
      />

      <main id="main-content" className="flex min-h-0 flex-1 flex-col">
        <MacDesktopSurface
          locale={locale}
          apps={content.apps}
          focusedSurface={focusedSurface}
          openAppIds={openAppIds}
          minimizedAppIds={minimizedAppIds}
          stageManagerOn={stageManagerOn}
          isWindowFullscreen={isWindowFullscreen}
          isBrowserFullscreen={isBrowserFullscreen}
          widgets={content.widgets}
          overviewSeoFallback={content.overviewApp}
          authors={content.authorsApp.members}
          onOpenApp={handleOpenApp}
          onOpenFinder={handleOpenFinder}
          onOpenLaunchpad={() => setIsLaunchpadOpen(true)}
          onToggleBrowserFullscreen={handleToggleBrowserFullscreen}
          onContextMenuDesktop={(x, y) => setContextZone(resolveContextZone(x, y))}
          windowElement={renderFocusedWindow()}
        />
      </main>

      <MacDock
        locale={locale}
        apps={content.apps}
        focusedSurface={focusedSurface}
        openAppIds={openAppIds}
        minimizedAppIds={minimizedAppIds}
        bouncingId={bouncingId}
        isFinderOpen={isFinderOpen}
        isTrashOpen={isTrashOpen}
        isLaunchpadOpen={isLaunchpadOpen}
        isWindowFullscreen={isWindowFullscreen}
        launchpadLabel={content.menuBar.launchpadLabel}
        tooltipSuffix={content.dockTooltipSuffix}
        onOpenApp={handleOpenApp}
        onOpenFinder={handleOpenFinder}
        onOpenTrash={handleOpenTrash}
        onToggleLaunchpad={() => {
          setIsSpotlightOpen(false);
          setIsLaunchpadOpen((prev) => !prev);
        }}
      />

      {/* Right-Click Desktop Context Menu */}
      <MacContextMenu
        zone={contextZone}
        locale={locale}
        theme={theme}
        isBrowserFullscreen={isBrowserFullscreen}
        onOpenApp={handleOpenApp}
        onOpenFinder={handleOpenFinder}
        onOpenLaunchpad={() => setIsLaunchpadOpen(true)}
        onOpenAboutMac={() => setIsAboutMacOpen(true)}
        onToggleBrowserFullscreen={handleToggleBrowserFullscreen}
        onToggleTheme={toggleTheme}
        onCycleWallpaper={() => {
          const nextIdx = (WALLPAPER_ORDER.indexOf(wallpaper) + 1) % WALLPAPER_ORDER.length;
          setWallpaper(WALLPAPER_ORDER[nextIdx]);
        }}
        currentWallpaper={wallpaper}
        onClose={() => setContextZone(null)}
      />

      {/* Launchpad Full-Screen App Grid */}
      <MacLaunchpadModal
        isOpen={isLaunchpadOpen}
        heading={content.launchpadHeading}
        subheading={content.launchpadSubheading}
        closeLabel={locale === 'vi' ? 'Đóng Launchpad' : 'Close Launchpad'}
        apps={content.apps}
        activeAppId={
          focusedSurface &&
          focusedSurface !== 'finder' &&
          focusedSurface !== 'trash'
            ? focusedSurface
            : 'overview'
        }
        onSelectApp={handleOpenApp}
        onClose={() => setIsLaunchpadOpen(false)}
      />

      {/* Spotlight Search (⌘K / Ctrl+K) */}
      <MacSpotlightModal
        isOpen={isSpotlightOpen}
        locale={locale}
        data={content}
        onSelectApp={handleOpenApp}
        onClose={() => setIsSpotlightOpen(false)}
      />

      {/* About This MacBook Dialog */}
      <MacAboutModal
        isOpen={isAboutMacOpen}
        locale={locale}
        onOpenApp={handleOpenApp}
        onClose={() => setIsAboutMacOpen(false)}
      />

      {/* Mission Control Exposé (F3) */}
      <MacMissionControlModal
        isOpen={isMissionControlOpen}
        locale={locale}
        apps={content.apps}
        openAppIds={openAppIds}
        onSelectApp={handleOpenApp}
        onCloseApp={handleCloseAppById}
        onClose={() => setIsMissionControlOpen(false)}
      />

      {/* macOS Sonoma / Sequoia Touch ID Lock Screen */}
      <MacLockScreen
        isLocked={isLocked}
        locale={locale}
        wallpaperClass={wallpaperClass}
        onUnlock={() => setIsLocked(false)}
      />
    </div>
  );
}
