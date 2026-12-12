import { useEffect, useState, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import { Maximize, MousePointerClick, ShieldCheck, Users } from 'lucide-react';
import type {
  Locale,
  MacAppDefinition,
  MacAppId,
  MacLocaleData,
  StudentAuthorProfile,
} from '../../data/macDesktopData';
import { MacAppIcon } from './MacAppIcon';
import type { ActiveSurfaceKind } from './MacMenuBar';

export interface MacDesktopSurfaceProps {
  readonly locale: Locale;
  readonly apps: readonly MacAppDefinition[];
  readonly focusedSurface: ActiveSurfaceKind;
  readonly openAppIds: readonly MacAppId[];
  readonly minimizedAppIds: readonly MacAppId[];
  readonly stageManagerOn: boolean;
  readonly isWindowFullscreen: boolean;
  readonly isBrowserFullscreen: boolean;
  readonly widgets: MacLocaleData['widgets'];
  readonly overviewSeoFallback: MacLocaleData['overviewApp'];
  readonly authors: readonly StudentAuthorProfile[];
  readonly onOpenApp: (id: MacAppId) => void;
  readonly onOpenFinder: () => void;
  readonly onToggleBrowserFullscreen: () => void;
  readonly onContextMenuDesktop: (x: number, y: number) => void;
  readonly windowElement: ReactNode | null;
}

export function MacDesktopSurface({
  locale,
  apps,
  focusedSurface,
  openAppIds,
  minimizedAppIds,
  stageManagerOn,
  isWindowFullscreen,
  isBrowserFullscreen,
  widgets,
  overviewSeoFallback,
  authors,
  onOpenApp,
  onOpenFinder,
  onToggleBrowserFullscreen,
  onContextMenuDesktop,
  windowElement,
}: MacDesktopSurfaceProps) {
  const [selectedDesktopIcon, setSelectedDesktopIcon] = useState<string | null>(null);
  const [heroClock, setHeroClock] = useState<string>('20:00');
  const [heroDate, setHeroDate] = useState<string>(
    locale === 'vi' ? 'Thứ Sáu, 11 tháng 12' : 'Friday, December 11',
  );
  const isVi = locale === 'vi';
  const hasVisibleWindow = windowElement !== null;

  useEffect(() => {
    const tick = () => {
      try {
        const now = new Date();
        setHeroClock(
          new Intl.DateTimeFormat(locale === 'vi' ? 'vi-VN' : 'en-US', {
            hour: '2-digit',
            minute: '2-digit',
            hour12: false,
          }).format(now),
        );
        setHeroDate(
          new Intl.DateTimeFormat(locale === 'vi' ? 'vi-VN' : 'en-US', {
            weekday: 'long',
            day: 'numeric',
            month: 'long',
          }).format(now),
        );
      } catch {
        setHeroClock('20:00');
      }
    };
    tick();
    const id = window.setInterval(tick, 15_000);
    return () => window.clearInterval(id);
  }, [locale]);

  const handleDesktopRightClick = (event: ReactMouseEvent<HTMLDivElement>) => {
    event.preventDefault();
    onContextMenuDesktop(event.clientX, event.clientY);
  };

  // Other open (non-minimized, non-focused) apps for Stage Manager side strip
  const stageApps = apps.filter(
    (a) =>
      openAppIds.includes(a.id) &&
      !minimizedAppIds.includes(a.id) &&
      focusedSurface !== a.id,
  );

  return (
    <div
      onContextMenu={handleDesktopRightClick}
      onClick={() => setSelectedDesktopIcon(null)}
      className="relative flex min-h-0 flex-1 items-stretch justify-between overflow-hidden px-3 py-2.5 sm:px-5 sm:py-3"
    >
      {/* Background Layer: Sonoma Desktop Widgets (Left) + macOS Desktop Alias Icons (Right) */}
      {!isWindowFullscreen ? (
        <div className="pointer-events-none absolute inset-0 flex justify-between p-3.5 sm:p-5">
          {/* Top-Left macOS Sonoma Glass Desktop Widgets */}
          <div className="pointer-events-auto flex w-72 flex-col gap-3 sm:w-80">
            {/* Widget 1: Sonoma Clock + Project Crest Widget */}
            <div
              onClick={(e) => e.stopPropagation()}
              className="macos-widget rounded-3xl p-4"
            >
              <div className="flex items-baseline justify-between">
                <span className="text-4xl font-extralight tracking-tight text-white">
                  {heroClock}
                </span>
                <span className="inline-flex items-center gap-1 rounded-full border border-emerald-400/30 bg-emerald-500/15 px-2 py-0.5 font-mono text-[10px] font-semibold text-emerald-200">
                  <ShieldCheck className="h-3 w-3 text-emerald-300" />
                  <span>SQLCipher</span>
                </span>
              </div>
              <p className="mt-0.5 text-xs font-medium capitalize text-cyan-200">{heroDate}</p>

              <div className="mt-3 border-t border-white/12 pt-2.5">
                {!hasVisibleWindow ? (
                  <h1 className="text-balance text-sm font-extrabold tracking-tight text-white">
                    {isVi
                      ? 'EduFocus — Hệ sinh thái Tập trung Học tập Số'
                      : 'EduFocus — Intelligent Study-Focus Ecosystem'}
                  </h1>
                ) : (
                  <p className="text-balance text-sm font-extrabold tracking-tight text-white">
                    {isVi
                      ? 'EduFocus — Hệ sinh thái Tập trung Học tập Số'
                      : 'EduFocus — Intelligent Study-Focus Ecosystem'}
                  </p>
                )}
                <p className="mt-1 inline-flex items-center gap-1.5 text-[11px] leading-snug text-slate-200">
                  <MousePointerClick className="h-3.5 w-3.5 shrink-0 text-cyan-300" />
                  <span>
                    {isVi
                      ? 'Nhấn vào các biểu tượng ứng dụng trên Dock hoặc màn hình phải để mở thông tin'
                      : 'Click any app icon on the Dock or right Desktop to open a window'}
                  </span>
                </p>

                {!isBrowserFullscreen ? (
                  <button
                    type="button"
                    onClick={onToggleBrowserFullscreen}
                    className="mt-2.5 inline-flex w-full items-center justify-center gap-1.5 rounded-xl border border-cyan-300/35 bg-cyan-500/20 px-3 py-1.5 text-[11px] font-bold text-cyan-100 transition hover:bg-cyan-500/35"
                  >
                    <Maximize className="h-3.5 w-3.5 text-cyan-200" />
                    <span>
                      {isVi
                        ? 'Trải nghiệm Toàn màn hình MacBook (Full Screen)'
                        : 'Enter True MacBook Full Screen'}
                    </span>
                  </button>
                ) : null}
              </div>
            </div>

            {/* Widget 2: Compact 2-Student Author Sonoma Widget */}
            <div
              onClick={(e) => e.stopPropagation()}
              className="macos-widget hidden rounded-3xl p-3.5 sm:block"
            >
              <div className="flex items-center justify-between">
                <span className="inline-flex items-center gap-1.5 text-[10px] font-bold tracking-widest text-cyan-300">
                  <Users className="h-3.5 w-3.5" />
                  <span>{widgets.teamWidgetTitle}</span>
                </span>
                <button
                  type="button"
                  onClick={() => onOpenApp('authors')}
                  className="text-[11px] font-semibold text-indigo-200 underline-offset-2 hover:text-white hover:underline"
                >
                  {isVi ? 'Mở app ↗' : 'Open app ↗'}
                </button>
              </div>

              <div className="mt-2.5 space-y-2">
                {authors.map((member) => (
                  <button
                    key={member.id}
                    type="button"
                    onClick={() => onOpenApp('authors')}
                    className="group flex w-full items-center gap-2.5 rounded-2xl border border-white/10 bg-slate-950/45 p-2 text-left transition hover:border-cyan-300/45 hover:bg-white/12"
                  >
                    <span
                      className={`inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-xl text-xs font-extrabold text-white shadow ${
                        member.accent === 'indigo'
                          ? 'bg-gradient-to-br from-indigo-500 to-blue-600'
                          : 'bg-gradient-to-br from-teal-500 to-emerald-600'
                      }`}
                    >
                      {member.initials}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-xs font-bold text-white group-hover:text-cyan-200">
                        {member.fullName}
                      </span>
                      <span className="block font-mono text-[10px] text-cyan-300">
                        {member.classLabel} {member.className} · {member.birthDate}
                      </span>
                    </span>
                  </button>
                ))}
              </div>
            </div>
          </div>

          {/* Right Side: Authentic macOS Finder Desktop Icons (Macintosh HD + 7 Apps) */}
          <div
            aria-label="macOS Desktop Icons"
            onClick={(e) => e.stopPropagation()}
            className="pointer-events-auto hidden grid-cols-2 content-start gap-x-2 gap-y-2.5 md:grid"
          >
            {/* Macintosh HD Drive Icon */}
            <button
              type="button"
              onClick={() => {
                setSelectedDesktopIcon('macintosh-hd');
                onOpenFinder();
              }}
              className="group flex w-22 flex-col items-center gap-1 rounded-xl p-1.5 text-center focus:outline-none"
            >
              <span
                className={`rounded-xl p-1 transition ${
                  selectedDesktopIcon === 'macintosh-hd'
                    ? 'bg-white/22 ring-1 ring-white/40'
                    : 'group-hover:bg-white/12'
                }`}
              >
                <MacAppIcon appId="macintosh-hd" size="sm" />
              </span>
              <span
                className={`rounded px-1.5 py-0.5 text-[11px] font-semibold leading-tight text-white ${
                  selectedDesktopIcon === 'macintosh-hd'
                    ? 'bg-blue-600'
                    : 'macos-icon-label'
                }`}
              >
                Macintosh HD
              </span>
            </button>

            {/* All 7 Project Application Icons on Desktop */}
            {apps.map((app) => {
              const selected = selectedDesktopIcon === app.id;
              return (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => {
                    setSelectedDesktopIcon(app.id);
                    onOpenApp(app.id);
                  }}
                  className="group flex w-22 flex-col items-center gap-1 rounded-xl p-1.5 text-center focus:outline-none"
                >
                  <span
                    className={`rounded-xl p-1 transition ${
                      selected
                        ? 'bg-white/22 ring-1 ring-white/40'
                        : 'group-hover:bg-white/12'
                    }`}
                  >
                    <MacAppIcon
                      appId={app.id}
                      gradientClass={app.gradientClass}
                      size="sm"
                      badge={app.badge}
                    />
                  </span>
                  <span
                    className={`line-clamp-2 rounded px-1.5 py-0.5 text-[11px] font-semibold leading-tight text-white ${
                      selected ? 'bg-blue-600' : 'macos-icon-label'
                    }`}
                  >
                    {app.shortName}
                  </span>
                </button>
              );
            })}
          </div>
        </div>
      ) : null}

      {/* Screen-reader & SEO project summary when no window is open (keeps visual desktop 100% pure!) */}
      {!hasVisibleWindow ? (
        <section aria-label="Project Summary" className="sr-only">
          <p>{overviewSeoFallback.lead}</p>
          <p>
            Local-first · SQLCipher · WSS · Windows 11 ·{' '}
            {overviewSeoFallback.studentSim.metrics.map((m) => `${m.label} ${m.sub}`).join(' · ')}
          </p>
          <p>{overviewSeoFallback.syntheticNote}</p>
        </section>
      ) : null}

      {/* Foreground Layer: Stage Manager Strip (optional) + Active Floating macOS Window */}
      {hasVisibleWindow ? (
        <div
          onClick={(e) => e.stopPropagation()}
          className="relative z-20 mx-auto flex w-full max-w-7xl flex-1 items-center justify-center gap-3 min-[1400px]:max-w-[1440px]"
        >
          {/* macOS Stage Manager Side Strip */}
          {stageManagerOn && !isWindowFullscreen && stageApps.length > 0 ? (
            <aside
              aria-label="Stage Manager"
              className="hidden w-36 shrink-0 flex-col gap-2.5 lg:flex"
            >
              {stageApps.map((stApp) => (
                <button
                  key={stApp.id}
                  type="button"
                  onClick={() => onOpenApp(stApp.id)}
                  className="macos-widget group flex flex-col items-start gap-1.5 rounded-2xl p-2.5 text-left transition hover:scale-105 hover:border-cyan-300/50"
                >
                  <div className="flex items-center gap-2">
                    <MacAppIcon
                      appId={stApp.id}
                      gradientClass={stApp.gradientClass}
                      size="xs"
                    />
                    <span className="truncate text-xs font-bold text-white group-hover:text-cyan-200">
                      {stApp.shortName}
                    </span>
                  </div>
                  <span className="line-clamp-2 text-[10px] text-slate-300">
                    {stApp.subtitle}
                  </span>
                </button>
              ))}
            </aside>
          ) : null}

          <div className="flex min-w-0 flex-1 items-center justify-center">
            {windowElement}
          </div>
        </div>
      ) : null}
    </div>
  );
}
