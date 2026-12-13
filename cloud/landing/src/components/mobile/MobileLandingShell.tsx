import { useState, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import {
  ArrowLeft,
  ArrowUpRight,
  ChevronLeft,
  ChevronRight,
  Home,
  LayoutGrid,
  Moon,
  Palette,
  ScanEye,
  Search,
  ShieldCheck,
  Sparkles,
  Sun,
  Users,
  X,
} from 'lucide-react';
import {
  MAC_APP_ORDER,
  type Locale,
  type MacAppId,
  type MacLocaleData,
} from '../../data/macDesktopData';
import type { LandingTheme } from '../../theme/landingTheme';
import type { MacWallpaperId } from '../mac/MacControlCenter';
import { MacAppIcon } from '../mac/MacAppIcon';

export interface MobileLandingShellProps {
  readonly locale: Locale;
  readonly viLocaleHref: string;
  readonly enLocaleHref: string;
  readonly theme: LandingTheme;
  readonly wallpaper: MacWallpaperId;
  readonly wallpaperClass: string;
  readonly content: MacLocaleData;
  readonly activeAppId: MacAppId | null;
  readonly activeAppNode: ReactNode | null;
  readonly onSelectApp: (id: MacAppId) => void;
  readonly onGoHome: () => void;
  readonly onToggleTheme: () => void;
  readonly onSelectWallpaper: (wp: MacWallpaperId) => void;
  readonly onSelectLocale: (locale: Locale) => void;
  readonly onOpenSpotlight: () => void;
}

const MOBILE_WALLPAPERS: readonly {
  readonly id: MacWallpaperId;
  readonly label: string;
  readonly swatchClass: string;
}[] = [
  { id: 'sequoia', label: 'Sequoia', swatchClass: 'from-blue-500 via-purple-600 to-orange-400' },
  { id: 'sonoma', label: 'Sonoma', swatchClass: 'from-indigo-500 via-teal-500 to-cyan-400' },
  { id: 'monterey', label: 'Monterey', swatchClass: 'from-purple-500 via-fuchsia-500 to-indigo-700' },
  { id: 'midnight', label: 'Midnight', swatchClass: 'from-slate-600 via-blue-900 to-slate-950' },
];

export function MobileLandingShell({
  locale,
  viLocaleHref,
  enLocaleHref,
  theme,
  wallpaper,
  wallpaperClass,
  content,
  activeAppId,
  activeAppNode,
  onSelectApp,
  onGoHome,
  onToggleTheme,
  onSelectWallpaper,
  onSelectLocale,
  onOpenSpotlight,
}: MobileLandingShellProps) {
  const [isDrawerOpen, setIsDrawerOpen] = useState<boolean>(false);
  const isVi = locale === 'vi';

  const currentIdx = activeAppId ? MAC_APP_ORDER.indexOf(activeAppId) : -1;
  const prevAppId =
    currentIdx >= 0
      ? MAC_APP_ORDER[(currentIdx - 1 + MAC_APP_ORDER.length) % MAC_APP_ORDER.length]
      : null;
  const nextAppId =
    currentIdx >= 0 ? MAC_APP_ORDER[(currentIdx + 1) % MAC_APP_ORDER.length] : null;
  const prevApp = prevAppId ? content.apps.find((a) => a.id === prevAppId) : null;
  const nextApp = nextAppId ? content.apps.find((a) => a.id === nextAppId) : null;
  const currentApp = activeAppId ? content.apps.find((a) => a.id === activeAppId) : null;

  const handleLocaleLinkClick =
    (target: Locale) => (event: ReactMouseEvent<HTMLAnchorElement>) => {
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

  const navigateToSection = (id: MacAppId | null) => {
    setIsDrawerOpen(false);
    if (id === null) {
      onGoHome();
    } else {
      onSelectApp(id);
    }
    if (typeof window !== 'undefined') {
      window.scrollTo({ top: 0, behavior: 'smooth' });
    }
  };

  return (
    <div
      data-testid="mobile-friendly-shell"
      className={`${wallpaperClass} mac-text-primary relative flex min-h-dvh w-full flex-col`}
    >
      <a
        href="#main-content"
        className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-50 focus:rounded-xl focus:bg-blue-600 focus:px-4 focus:py-2 focus:text-xs focus:font-bold focus:text-white focus:shadow-lg"
      >
        {content.skipLink}
      </a>

      {/* Sticky Touch-First Glass Top Bar */}
      <header className="macos-menubar sticky top-0 z-40 w-full">
        <div className="mx-auto flex h-14 max-w-2xl items-center justify-between gap-2 px-3.5">
          <button
            type="button"
            onClick={() => navigateToSection(null)}
            className="flex min-w-0 items-center gap-2.5 rounded-xl py-1 pr-2 text-left focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
          >
            <MacAppIcon appId="overview" size="xs" />
            <span className="min-w-0">
              <span className="mac-text-primary block truncate text-sm font-extrabold tracking-tight">
                EduFocus
              </span>
              <span className="mac-accent-cyan block truncate font-mono text-[10px] font-semibold">
                {isVi ? 'KHKT · 11B5 & 10C1' : 'STEM · 11B5 & 10C1'}
              </span>
            </span>
          </button>

          <div className="flex shrink-0 items-center gap-1.5">
            <button
              type="button"
              onClick={onOpenSpotlight}
              aria-label={content.menuBar.spotlightHint}
              className="mac-chip inline-flex h-9 w-9 items-center justify-center rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
            >
              <Search className="h-4 w-4 shrink-0" />
            </button>

            <button
              type="button"
              data-testid="mobile-theme-toggle"
              onClick={onToggleTheme}
              aria-label={
                theme === 'dark'
                  ? content.menuBar.themeSwitchToLight
                  : content.menuBar.themeSwitchToDark
              }
              className="mac-chip inline-flex h-9 w-9 items-center justify-center rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-blue-500"
            >
              {theme === 'dark' ? (
                <Sun className="mac-accent-amber h-4 w-4 shrink-0" />
              ) : (
                <Moon className="mac-accent-indigo h-4 w-4 shrink-0" />
              )}
            </button>

            <div
              role="group"
              aria-label="Language switcher"
              className="mac-segmented inline-flex shrink-0 items-center whitespace-nowrap rounded-xl p-1 text-[11px] font-bold"
            >
              <a
                href={viLocaleHref}
                onClick={handleLocaleLinkClick('vi')}
                aria-current={locale === 'vi' ? 'page' : undefined}
                className={`shrink-0 whitespace-nowrap rounded-lg px-2 py-1 transition ${
                  locale === 'vi' ? 'macos-segment-active' : 'mac-text-secondary'
                }`}
              >
                VI
              </a>
              <a
                href={enLocaleHref}
                onClick={handleLocaleLinkClick('en')}
                aria-current={locale === 'en' ? 'page' : undefined}
                className={`shrink-0 whitespace-nowrap rounded-lg px-2 py-1 transition ${
                  locale === 'en' ? 'macos-segment-active' : 'mac-text-secondary'
                }`}
              >
                EN
              </a>
            </div>
          </div>
        </div>

        {/* Horizontal Labeled Touch Section Pills */}
        <nav
          aria-label={isVi ? 'Chuyên mục dự án' : 'Project sections'}
          className="no-scrollbar mac-divider flex items-center gap-1.5 overflow-x-auto border-t px-3.5 py-2"
        >
          <button
            type="button"
            onClick={() => navigateToSection(null)}
            aria-current={activeAppId === null ? 'page' : undefined}
            className={`inline-flex min-h-9 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-xl px-3 py-1.5 text-xs font-bold transition ${
              activeAppId === null
                ? 'bg-blue-600 text-white shadow-sm'
                : 'mac-chip'
            }`}
          >
            <Home className="h-3.5 w-3.5 shrink-0" />
            <span>{isVi ? 'Trang chính' : 'Home'}</span>
          </button>

          {content.apps.map((app) => {
            const active = activeAppId === app.id;
            return (
              <button
                key={app.id}
                type="button"
                onClick={() => navigateToSection(app.id)}
                aria-current={active ? 'page' : undefined}
                className={`inline-flex min-h-9 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-xl px-3 py-1.5 text-xs font-semibold transition ${
                  active ? 'bg-blue-600 text-white shadow-sm' : 'mac-chip'
                }`}
              >
                <span>{app.shortName}</span>
              </button>
            );
          })}
        </nav>
      </header>

      {/* Main Natural Single-Page Scrollable Mobile Content */}
      <main
        id="main-content"
        className="mobile-content-bottom-pad mx-auto w-full max-w-2xl flex-1 px-3.5 pt-4"
      >
        {activeAppId === null ? (
          <div className="space-y-4">
            {/* Mobile Hero Card (Single h1) */}
            <section className="macos-widget rounded-3xl p-5">
              <div className="flex flex-wrap items-center gap-1.5">
                <span className="mac-pill-indigo inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 font-mono text-[10px] font-bold">
                  <Sparkles className="h-3 w-3 shrink-0" />
                  <span>
                    {isVi
                      ? 'ĐỀ TÀI KHOA HỌC KỸ THUẬT & CÔNG NGHỆ GIÁO DỤC'
                      : 'STEM & EDUCATIONAL TECHNOLOGY RESEARCH'}
                  </span>
                </span>
                <span className="mac-pill-emerald inline-flex items-center gap-1 rounded-full px-2.5 py-1 font-mono text-[10px] font-bold">
                  <ShieldCheck className="h-3 w-3 shrink-0" />
                  <span>Local-first · SQLCipher · E2EE</span>
                </span>
              </div>

              <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold leading-tight tracking-tight">
                {isVi
                  ? 'EduFocus — Hệ sinh thái Tập trung Học tập Số'
                  : 'EduFocus — Intelligent Study-Focus Ecosystem'}
              </h1>

              <p className="mac-text-secondary mt-2.5 text-sm leading-relaxed">
                {content.overviewApp.lead}
              </p>

              <div className="mt-4 grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                <button
                  type="button"
                  onClick={() => navigateToSection('overview')}
                  className="inline-flex min-h-12 items-center justify-center gap-2 rounded-2xl bg-gradient-to-r from-blue-600 to-indigo-600 px-4 py-3 text-sm font-bold text-white shadow-md transition active:scale-[0.99]"
                >
                  <Sparkles className="h-4 w-4 shrink-0" />
                  <span>
                    {isVi ? 'Mở Tổng quan & Mô phỏng AI' : 'Open Overview & Live Demo'}
                  </span>
                </button>

                <button
                  type="button"
                  onClick={() => navigateToSection('authors')}
                  className="mac-chip inline-flex min-h-12 items-center justify-center gap-2 rounded-2xl px-4 py-3 text-sm font-bold"
                >
                  <Users className="mac-accent-indigo h-4 w-4 shrink-0" />
                  <span>{isVi ? 'Hồ sơ 2 Học sinh Tác giả' : '2 Student Co-Authors'}</span>
                </button>
              </div>
            </section>

            {/* 2 Student Co-Authors Mobile Card */}
            <section className="macos-widget rounded-3xl p-4">
              <div className="flex items-center justify-between gap-2">
                <span className="mac-accent-indigo inline-flex items-center gap-1.5 text-xs font-bold tracking-wider uppercase">
                  <Users className="h-3.5 w-3.5 shrink-0" />
                  <span>{content.widgets.teamWidgetTitle}</span>
                </span>
                <button
                  type="button"
                  onClick={() => navigateToSection('authors')}
                  className="mac-accent-blue inline-flex items-center gap-1 text-xs font-bold"
                >
                  <span>{isVi ? 'Chi tiết' : 'Profile'}</span>
                  <ArrowUpRight className="h-3.5 w-3.5" />
                </button>
              </div>

              <div className="mt-3 space-y-2.5">
                {content.authorsApp.members.map((member) => (
                  <button
                    key={member.id}
                    type="button"
                    onClick={() => navigateToSection('authors')}
                    className="mac-card-soft flex w-full items-center gap-3.5 rounded-2xl p-3.5 text-left transition active:scale-[0.99]"
                  >
                    <span
                      className={`macos-squircle inline-flex h-12 w-12 shrink-0 items-center justify-center text-sm font-extrabold text-white ${
                        member.accent === 'indigo'
                          ? 'bg-gradient-to-br from-indigo-500 to-blue-600'
                          : 'bg-gradient-to-br from-teal-500 to-emerald-600'
                      }`}
                    >
                      {member.initials}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="mac-text-primary block text-sm font-extrabold">
                        {member.fullName}
                      </span>
                      <span className="mac-accent-teal mt-0.5 block font-mono text-xs font-semibold">
                        {member.classLabel} {member.className} · {member.birthDate}
                      </span>
                      <span className="mac-text-secondary mt-0.5 block truncate text-xs">
                        {member.roleTitle}
                      </span>
                    </span>
                    <ChevronRight className="mac-text-muted h-4 w-4 shrink-0" />
                  </button>
                ))}
              </div>
            </section>

            {/* 4 Key Engineering Benchmarks (2x2) */}
            <section className="macos-widget rounded-3xl p-4">
              <p className="mac-accent-teal text-xs font-bold tracking-wider uppercase">
                {content.widgets.statsWidgetTitle}
              </p>
              <div className="mt-3 grid grid-cols-2 gap-2.5">
                {content.widgets.stats.map((st) => (
                  <button
                    key={st.label}
                    type="button"
                    onClick={() => navigateToSection('architecture')}
                    className="mac-card-soft rounded-2xl p-3.5 text-left"
                  >
                    <span className="mac-text-primary block font-mono text-base font-extrabold">
                      {st.value}
                    </span>
                    <span className="mac-text-secondary mt-0.5 block text-xs font-medium">
                      {st.label}
                    </span>
                  </button>
                ))}
              </div>
            </section>

            {/* Full 7-Section Touch Directory */}
            <section className="macos-widget rounded-3xl p-4">
              <p className="mac-text-primary text-xs font-bold tracking-wider uppercase">
                {isVi ? 'Khám phá toàn bộ 7 chuyên mục đề tài' : 'Explore All 7 Project Sections'}
              </p>
              <div className="mt-3 space-y-2">
                {content.apps.map((app) => (
                  <button
                    key={app.id}
                    type="button"
                    onClick={() => navigateToSection(app.id)}
                    className="mac-card-soft flex w-full items-center gap-3.5 rounded-2xl p-3 text-left transition active:scale-[0.99]"
                  >
                    <MacAppIcon
                      appId={app.id}
                      gradientClass={app.gradientClass}
                      size="sm"
                      badge={app.badge}
                    />
                    <span className="min-w-0 flex-1">
                      <span className="mac-text-primary block text-sm font-extrabold">
                        {app.shortName}
                      </span>
                      <span className="mac-text-secondary mt-0.5 block text-xs">
                        {app.subtitle}
                      </span>
                    </span>
                    <ChevronRight className="mac-text-muted h-4 w-4 shrink-0" />
                  </button>
                ))}
              </div>
            </section>
          </div>
        ) : (
          <div className="space-y-4">
            {/* Back to Mobile Home + Current Section Pill */}
            <div className="macos-widget flex items-center justify-between gap-2 rounded-2xl px-3.5 py-2.5">
              <button
                type="button"
                onClick={() => navigateToSection(null)}
                className="mac-accent-blue inline-flex min-h-9 items-center gap-1.5 text-xs font-bold"
              >
                <ArrowLeft className="h-4 w-4 shrink-0" />
                <span>{isVi ? 'Về Trang chính' : 'Back to Home'}</span>
              </button>
              {currentApp ? (
                <span className="mac-pill-indigo truncate rounded-full px-2.5 py-1 font-mono text-[10.5px] font-bold">
                  {currentIdx + 1}/{MAC_APP_ORDER.length} · {currentApp.shortName}
                </span>
              ) : null}
            </div>

            {/* Active Section Full-Width Mobile Document */}
            <div className="select-text">{activeAppNode}</div>

            {/* Guided Prev / Next Touch Cards */}
            {prevApp && nextApp && prevAppId && nextAppId ? (
              <div className="grid grid-cols-2 gap-2.5 pt-1">
                <button
                  type="button"
                  onClick={() => navigateToSection(prevAppId)}
                  className="macos-widget flex min-h-14 items-center gap-2 rounded-2xl p-3 text-left"
                >
                  <ChevronLeft className="mac-text-muted h-4 w-4 shrink-0" />
                  <span className="min-w-0">
                    <span className="mac-text-muted block text-[10px] font-semibold">
                      {isVi ? 'Trước đó' : 'Previous'}
                    </span>
                    <span className="mac-text-primary block truncate text-xs font-bold">
                      {prevApp.shortName}
                    </span>
                  </span>
                </button>

                <button
                  type="button"
                  onClick={() => navigateToSection(nextAppId)}
                  className="macos-widget flex min-h-14 items-center justify-end gap-2 rounded-2xl p-3 text-right"
                >
                  <span className="min-w-0">
                    <span className="mac-accent-blue block text-[10px] font-semibold">
                      {isVi ? 'Tiếp theo' : 'Next'}
                    </span>
                    <span className="mac-text-primary block truncate text-xs font-bold">
                      {nextApp.shortName}
                    </span>
                  </span>
                  <ChevronRight className="mac-accent-blue h-4 w-4 shrink-0" />
                </button>
              </div>
            ) : null}
          </div>
        )}
      </main>

      {/* Fixed Thumb-Reachable Bottom Tab Bar */}
      <nav
        aria-label={isVi ? 'Thanh điều hướng di động' : 'Mobile bottom navigation'}
        className="macos-menubar mobile-safe-bottom fixed inset-x-0 bottom-0 z-40 border-t px-2 pt-1.5"
      >
        <div className="mx-auto grid max-w-md grid-cols-5 gap-1">
          <button
            type="button"
            onClick={() => navigateToSection(null)}
            className={`flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-xl px-1 py-1 text-[10.5px] font-bold transition ${
              activeAppId === null ? 'mac-pill-indigo' : 'mac-text-secondary'
            }`}
          >
            <Home className="h-4 w-4 shrink-0" />
            <span className="truncate">{isVi ? 'Trang chính' : 'Home'}</span>
          </button>

          <button
            type="button"
            onClick={() => navigateToSection('overview')}
            className={`flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-xl px-1 py-1 text-[10.5px] font-bold transition ${
              activeAppId === 'overview' ? 'mac-pill-indigo' : 'mac-text-secondary'
            }`}
          >
            <Sparkles className="h-4 w-4 shrink-0" />
            <span className="truncate">{isVi ? 'Mô phỏng' : 'Demo'}</span>
          </button>

          <button
            type="button"
            onClick={() => navigateToSection('authors')}
            className={`flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-xl px-1 py-1 text-[10.5px] font-bold transition ${
              activeAppId === 'authors' ? 'mac-pill-indigo' : 'mac-text-secondary'
            }`}
          >
            <Users className="h-4 w-4 shrink-0" />
            <span className="truncate">{isVi ? 'Tác giả' : 'Authors'}</span>
          </button>

          <button
            type="button"
            onClick={() => navigateToSection('features')}
            className={`flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-xl px-1 py-1 text-[10.5px] font-bold transition ${
              activeAppId === 'features' ? 'mac-pill-indigo' : 'mac-text-secondary'
            }`}
          >
            <ScanEye className="h-4 w-4 shrink-0" />
            <span className="truncate">{isVi ? 'AI & Tính năng' : 'AI & Apps'}</span>
          </button>

          <button
            type="button"
            onClick={() => setIsDrawerOpen((v) => !v)}
            aria-expanded={isDrawerOpen}
            className={`flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-xl px-1 py-1 text-[10.5px] font-bold transition ${
              isDrawerOpen ||
              activeAppId === 'architecture' ||
              activeAppId === 'privacy' ||
              activeAppId === 'plans' ||
              activeAppId === 'faq'
                ? 'mac-pill-indigo'
                : 'mac-text-secondary'
            }`}
          >
            <LayoutGrid className="h-4 w-4 shrink-0" />
            <span className="truncate">{isVi ? 'Danh mục' : 'More'}</span>
          </button>
        </div>
      </nav>

      {/* Mobile Bottom Sheet Drawer for All 7 Sections & Appearance */}
      {isDrawerOpen ? (
        <div
          role="dialog"
          aria-modal="true"
          aria-label={isVi ? 'Danh mục chuyên mục' : 'All project sections'}
          onClick={() => setIsDrawerOpen(false)}
          className="mac-modal-backdrop fixed inset-0 z-50 flex items-end justify-center"
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="macos-popover mobile-safe-bottom max-h-[85dvh] w-full max-w-lg overflow-y-auto rounded-t-3xl p-4"
          >
            <div className="flex items-center justify-between gap-2 pb-3">
              <span className="mac-text-primary text-sm font-extrabold">
                {isVi ? 'Tất cả chuyên mục & Giao diện' : 'All Sections & Appearance'}
              </span>
              <button
                type="button"
                onClick={() => setIsDrawerOpen(false)}
                aria-label={isVi ? 'Đóng danh mục' : 'Close menu'}
                className="mac-chip inline-flex h-8 w-8 items-center justify-center rounded-full"
              >
                <X className="h-4 w-4" />
              </button>
            </div>

            <div className="grid grid-cols-1 gap-2">
              {content.apps.map((app) => {
                const selected = activeAppId === app.id;
                return (
                  <button
                    key={`sheet-${app.id}`}
                    type="button"
                    onClick={() => navigateToSection(app.id)}
                    className={`flex items-center gap-3 rounded-2xl p-3 text-left transition ${
                      selected ? 'mac-indigo-card ring-1 ring-indigo-400/50' : 'mac-card-soft'
                    }`}
                  >
                    <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                    <span className="min-w-0 flex-1">
                      <span className="mac-text-primary block text-xs font-bold">
                        {app.shortName}
                      </span>
                      <span className="mac-text-secondary block truncate text-[11px]">
                        {app.subtitle}
                      </span>
                    </span>
                    <ChevronRight className="mac-text-muted h-4 w-4 shrink-0" />
                  </button>
                );
              })}
            </div>

            {/* Wallpaper & Theme Quick Picker */}
            <div className="mac-card-soft mt-3 rounded-2xl p-3">
              <div className="flex items-center justify-between gap-2">
                <span className="mac-text-primary inline-flex items-center gap-1.5 text-xs font-bold">
                  <Palette className="mac-accent-violet h-3.5 w-3.5" />
                  <span>{isVi ? 'Tông nền hiển thị' : 'Background Theme'}</span>
                </span>
                <button
                  type="button"
                  onClick={onToggleTheme}
                  className="mac-chip inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-[11px] font-bold"
                >
                  {theme === 'dark' ? (
                    <Sun className="mac-accent-amber h-3.5 w-3.5" />
                  ) : (
                    <Moon className="mac-accent-indigo h-3.5 w-3.5" />
                  )}
                  <span>
                    {theme === 'dark'
                      ? content.menuBar.themeLightLabel
                      : content.menuBar.themeDarkLabel}
                  </span>
                </button>
              </div>

              <div className="mt-2.5 grid grid-cols-4 gap-2">
                {MOBILE_WALLPAPERS.map((wp) => (
                  <button
                    key={wp.id}
                    type="button"
                    onClick={() => onSelectWallpaper(wp.id)}
                    className={`flex flex-col items-center gap-1 rounded-xl p-1.5 ${
                      wallpaper === wp.id ? 'mac-chip ring-2 ring-blue-500' : ''
                    }`}
                  >
                    <span className={`h-6 w-full rounded-md bg-gradient-to-br ${wp.swatchClass}`} />
                    <span className="mac-text-secondary text-[10px] font-semibold">{wp.label}</span>
                  </button>
                ))}
              </div>
            </div>
          </div>
        </div>
      ) : null}
    </div>
  );
}
