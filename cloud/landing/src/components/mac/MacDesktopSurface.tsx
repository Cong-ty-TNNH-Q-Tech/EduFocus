import { useEffect, useState, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import {
  ArrowUpRight,
  LayoutGrid,
  Maximize,
  MousePointerClick,
  ShieldCheck,
  Sparkles,
  Users,
} from 'lucide-react';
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
  readonly onOpenLaunchpad: () => void;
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
  onOpenLaunchpad,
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
      className="relative flex min-h-0 flex-1 items-stretch justify-center overflow-hidden px-3 py-2 sm:px-5 sm:py-3"
    >
      {/* Desktop Home Layer: Automatically recedes cleanly when any App Window opens so zero widgets/icons ever overlap! */}
      {!isWindowFullscreen && !hasVisibleWindow ? (
        <div className="macos-scroll mx-auto flex min-h-0 w-full max-w-7xl flex-1 items-center justify-between gap-5 overflow-y-auto py-1 min-[1400px]:max-w-[1440px]">
          {/* Left / Center Balanced macOS Sequoia Interactive Bento Hub (compact rhythm on 13-14" laptops, spacious on 24"+ PCs) */}
          <div
            onClick={(e) => e.stopPropagation()}
            className="mx-auto flex w-full max-w-4xl flex-col gap-2.5 lg:gap-3 min-[1320px]:mx-0 min-[1440px]:max-w-[58rem] min-[1440px]:gap-3.5"
          >
            {/* Top Row: Live Sequoia Clock Widget + Friendly Jury Welcome Card */}
            <div className="grid grid-cols-1 gap-2.5 md:grid-cols-[232px_minmax(0,1fr)] lg:gap-3 min-[1440px]:grid-cols-[252px_minmax(0,1fr)] min-[1440px]:gap-3.5">
              {/* Widget 1: macOS Sequoia Clock & Vault Pill */}
              <div className="macos-widget flex flex-col justify-between rounded-3xl p-4 min-[1440px]:p-5">
                <div>
                  <div className="flex items-center justify-between gap-2">
                    <span className="mac-pill-emerald inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 font-mono text-[10px] font-bold">
                      <ShieldCheck className="h-3 w-3 shrink-0" />
                      <span>SQLCipher</span>
                    </span>
                    <span className="mac-text-muted font-mono text-[10px] font-semibold">
                      macOS v2.8
                    </span>
                  </div>
                  <p className="mac-text-primary mt-2.5 text-4xl font-light tracking-tight min-[1440px]:mt-3 min-[1440px]:text-5xl">
                    {heroClock}
                  </p>
                  <p className="mac-accent-cyan mt-1 text-xs font-semibold capitalize">
                    {heroDate}
                  </p>
                </div>

                {!isBrowserFullscreen ? (
                  <button
                    type="button"
                    onClick={onToggleBrowserFullscreen}
                    className="mac-chip mt-3 inline-flex w-full items-center justify-center gap-1.5 rounded-xl px-3 py-2 text-xs font-semibold min-[1440px]:mt-4"
                  >
                    <Maximize className="mac-accent-cyan h-3.5 w-3.5 shrink-0" />
                    <span>
                      {isVi ? 'Chế độ Toàn màn hình' : 'Enter Full Screen'}
                    </span>
                  </button>
                ) : null}
              </div>

              {/* Widget 2: Welcoming Project Presentation Spotlight */}
              <div className="macos-widget flex flex-col justify-between rounded-3xl p-4 sm:p-5 min-[1440px]:p-6">
                <div>
                  <span className="mac-pill-indigo inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[10.5px] font-bold tracking-wide">
                    <Sparkles className="h-3.5 w-3.5 shrink-0" />
                    <span>
                      {isVi
                        ? 'ĐỀ TÀI KHOA HỌC KỸ THUẬT & CÔNG NGHỆ GIÁO DỤC'
                        : 'STEM & EDUCATIONAL TECHNOLOGY RESEARCH'}
                    </span>
                  </span>

                  <h1 className="mac-text-primary mt-3 text-balance text-xl font-extrabold tracking-tight sm:text-2xl lg:text-[1.65rem] lg:leading-snug">
                    {isVi
                      ? 'EduFocus — Hệ sinh thái Tập trung Học tập Số'
                      : 'EduFocus — Intelligent Study-Focus Ecosystem'}
                  </h1>

                  <p className="mac-text-secondary mt-2 inline-flex items-start gap-2 text-xs leading-relaxed sm:text-sm">
                    <MousePointerClick className="mac-accent-cyan mt-0.5 h-4 w-4 shrink-0" />
                    <span>
                      {isVi
                        ? 'Nhấn vào biểu tượng ứng dụng bất kỳ trên thanh Dock bên dưới hoặc mở nhanh ngay tại đây để khám phá mô phỏng AI, kiến trúc bảo mật và nhóm học sinh thực hiện.'
                        : 'Click any application icon on the Dock below or launch directly here to explore the live AI simulator, security architecture, and student creators.'}
                    </span>
                  </p>
                </div>

                <div className="mt-4 flex flex-wrap items-center gap-2.5">
                  <button
                    type="button"
                    onClick={() => onOpenApp('overview')}
                    className="inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl bg-gradient-to-r from-blue-600 to-indigo-600 px-4 py-2.5 text-xs font-bold text-white shadow-md transition hover:brightness-110 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-400"
                  >
                    <Sparkles className="h-3.5 w-3.5 shrink-0" />
                    <span>
                      {isVi ? 'Mở Tổng quan & Mô phỏng' : 'Open Overview & Demo'}
                    </span>
                  </button>

                  <button
                    type="button"
                    onClick={() => onOpenApp('authors')}
                    className="mac-chip inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-xl px-3.5 py-2.5 text-xs font-semibold"
                  >
                    <Users className="mac-accent-indigo h-3.5 w-3.5 shrink-0" />
                    <span>{isVi ? '2 Học sinh Tác giả' : '2 Student Authors'}</span>
                  </button>

                  <button
                    type="button"
                    onClick={onOpenLaunchpad}
                    className="mac-chip inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-xl px-3.5 py-2.5 text-xs font-semibold"
                  >
                    <LayoutGrid className="mac-accent-violet h-3.5 w-3.5 shrink-0" />
                    <span>{isVi ? 'Tất cả 7 ứng dụng' : 'All 7 Apps'}</span>
                  </button>
                </div>
              </div>
            </div>

            {/* Bottom Row: 2 Student Co-Authors Card + 4 Key Engineering Benchmarks */}
            <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-[minmax(0,1.25fr)_minmax(0,1fr)]">
              {/* Widget 3: Student Co-Authors Spotlight */}
              <div className="macos-widget rounded-3xl p-4 sm:p-5">
                <div className="flex items-center justify-between gap-2">
                  <span className="mac-accent-indigo inline-flex items-center gap-1.5 text-[11px] font-bold tracking-wider uppercase">
                    <Users className="h-3.5 w-3.5 shrink-0" />
                    <span>{widgets.teamWidgetTitle}</span>
                  </span>
                  <button
                    type="button"
                    onClick={() => onOpenApp('authors')}
                    className="mac-accent-blue inline-flex items-center gap-1 text-xs font-semibold hover:underline"
                  >
                    <span>{isVi ? 'Xem hồ sơ' : 'Full profile'}</span>
                    <ArrowUpRight className="h-3.5 w-3.5" />
                  </button>
                </div>

                <div className="mt-3 grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                  {authors.map((member) => (
                    <button
                      key={member.id}
                      type="button"
                      onClick={() => onOpenApp('authors')}
                      className="mac-card-soft group flex items-center gap-3 rounded-2xl p-3 text-left transition hover:-translate-y-0.5"
                    >
                      <span
                        className={`macos-squircle inline-flex h-10 w-10 shrink-0 items-center justify-center text-xs font-extrabold text-white ${
                          member.accent === 'indigo'
                            ? 'bg-gradient-to-br from-indigo-500 to-blue-600'
                            : 'bg-gradient-to-br from-teal-500 to-emerald-600'
                        }`}
                      >
                        {member.initials}
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="mac-text-primary block truncate text-xs font-bold sm:text-[13px]">
                          {member.fullName}
                        </span>
                        <span className="mac-accent-teal mt-0.5 block font-mono text-[10.5px] font-semibold">
                          {member.classLabel} {member.className} · {member.birthDate}
                        </span>
                      </span>
                    </button>
                  ))}
                </div>
              </div>

              {/* Widget 4: 4 Core Engineering & Privacy Metrics */}
              <div className="macos-widget rounded-3xl p-4 sm:p-5">
                <p className="mac-accent-teal text-[11px] font-bold tracking-wider uppercase">
                  {widgets.statsWidgetTitle}
                </p>
                <div className="mt-3 grid grid-cols-2 gap-2.5">
                  {widgets.stats.map((st) => (
                    <button
                      key={st.label}
                      type="button"
                      onClick={() => onOpenApp('architecture')}
                      className="mac-card-soft rounded-2xl px-3 py-2.5 text-left transition hover:-translate-y-0.5"
                    >
                      <span className="mac-text-primary block font-mono text-sm font-extrabold sm:text-base">
                        {st.value}
                      </span>
                      <span className="mac-text-secondary mt-0.5 block truncate text-[11px] font-medium">
                        {st.label}
                      </span>
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </div>

          {/* Right Side: Authentic macOS Finder Desktop Alias Icons (shown on wide laptop/PC screens with compact vertical rhythm) */}
          <div
            aria-label="macOS Desktop Icons"
            onClick={(e) => e.stopPropagation()}
            className="hidden shrink-0 grid-cols-2 content-center gap-x-2.5 gap-y-2 min-[1320px]:grid min-[1536px]:gap-x-3 min-[1536px]:gap-y-3"
          >
            <button
              type="button"
              onClick={() => {
                setSelectedDesktopIcon('macintosh-hd');
                onOpenFinder();
              }}
              className="group flex w-24 flex-col items-center gap-1.5 rounded-2xl p-1.5 text-center focus:outline-none"
            >
              <span
                className={`rounded-2xl p-1.5 transition ${
                  selectedDesktopIcon === 'macintosh-hd'
                    ? 'bg-blue-500/20 ring-2 ring-blue-500'
                    : 'group-hover:bg-black/10'
                }`}
              >
                <MacAppIcon appId="macintosh-hd" size="sm" />
              </span>
              <span
                className={`rounded-md px-2 py-0.5 text-[11px] font-semibold leading-tight ${
                  selectedDesktopIcon === 'macintosh-hd'
                    ? 'bg-blue-600 text-white'
                    : 'macos-icon-label'
                }`}
              >
                Macintosh HD
              </span>
            </button>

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
                  className="group flex w-24 flex-col items-center gap-1.5 rounded-2xl p-1.5 text-center focus:outline-none"
                >
                  <span
                    className={`rounded-2xl p-1.5 transition ${
                      selected
                        ? 'bg-blue-500/20 ring-2 ring-blue-500'
                        : 'group-hover:bg-black/10'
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
                    className={`line-clamp-2 rounded-md px-2 py-0.5 text-[11px] font-semibold leading-tight ${
                      selected ? 'bg-blue-600 text-white' : 'macos-icon-label'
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

      {/* Screen-reader & SEO project summary when no window is open */}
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

      {/* Foreground Layer: Optional Stage Manager Strip + Crisp Centered macOS Window */}
      {hasVisibleWindow ? (
        <div
          onClick={(e) => e.stopPropagation()}
          className="relative z-20 mx-auto flex min-h-0 w-full max-w-7xl flex-1 items-center justify-center gap-3.5 min-[1400px]:max-w-[1440px]"
        >
          {stageManagerOn && !isWindowFullscreen && stageApps.length > 0 ? (
            <aside
              aria-label="Stage Manager"
              className="hidden w-40 shrink-0 flex-col gap-2.5 xl:flex"
            >
              {stageApps.map((stApp) => (
                <button
                  key={stApp.id}
                  type="button"
                  onClick={() => onOpenApp(stApp.id)}
                  className="macos-widget group flex flex-col items-start gap-1.5 rounded-2xl p-3 text-left transition hover:-translate-y-0.5"
                >
                  <div className="flex w-full items-center gap-2">
                    <MacAppIcon
                      appId={stApp.id}
                      gradientClass={stApp.gradientClass}
                      size="xs"
                    />
                    <span className="mac-text-primary truncate text-xs font-bold">
                      {stApp.shortName}
                    </span>
                  </div>
                  <span className="mac-text-secondary line-clamp-2 text-[10.5px]">
                    {stApp.subtitle}
                  </span>
                </button>
              ))}
            </aside>
          ) : null}

          <div className="flex h-full min-h-0 min-w-0 flex-1 items-center justify-center">
            {windowElement}
          </div>
        </div>
      ) : null}
    </div>
  );
}
