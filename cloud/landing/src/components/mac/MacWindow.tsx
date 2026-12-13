import type { ReactNode } from 'react';
import {
  ChevronLeft,
  ChevronRight,
  LayoutGrid,
  Maximize2,
  Minimize2,
  Minus,
  Search,
  X,
} from 'lucide-react';
import {
  MAC_APP_ORDER,
  type Locale,
  type MacAppDefinition,
  type MacAppId,
} from '../../data/macDesktopData';
import { MacAppIcon, type AnyMacIconId } from './MacAppIcon';

export interface MacWindowProps {
  readonly locale: Locale;
  readonly windowId: AnyMacIconId;
  readonly windowTitle: string;
  readonly gradientClass?: string;
  readonly apps: readonly MacAppDefinition[];
  readonly showAppSidebar?: boolean;
  readonly isWindowFullscreen: boolean;
  readonly hasBackgroundWindows?: boolean;
  readonly onSelectApp: (id: MacAppId) => void;
  readonly onCloseWindow: () => void;
  readonly onMinimizeWindow: () => void;
  readonly onToggleWindowFullscreen: () => void;
  readonly onOpenLaunchpad: () => void;
  readonly onOpenSpotlight?: () => void;
  readonly children: ReactNode;
}

export function MacWindow({
  locale,
  windowId,
  windowTitle,
  gradientClass,
  apps,
  showAppSidebar = true,
  isWindowFullscreen,
  hasBackgroundWindows = false,
  onSelectApp,
  onCloseWindow,
  onMinimizeWindow,
  onToggleWindowFullscreen,
  onOpenLaunchpad,
  onOpenSpotlight,
  children,
}: MacWindowProps) {
  const isVi = locale === 'vi';
  const currentIndex = (MAC_APP_ORDER as readonly string[]).indexOf(windowId);
  const hasPrevNext = currentIndex >= 0;
  const prevId = hasPrevNext
    ? MAC_APP_ORDER[(currentIndex - 1 + MAC_APP_ORDER.length) % MAC_APP_ORDER.length]
    : 'overview';
  const nextId = hasPrevNext
    ? MAC_APP_ORDER[(currentIndex + 1) % MAC_APP_ORDER.length]
    : 'authors';
  const prevApp = apps.find((a) => a.id === prevId);
  const nextApp = apps.find((a) => a.id === nextId);

  const closeLabel = isVi ? 'Đóng cửa sổ' : 'Close window';
  const minimizeLabel = isVi ? 'Thu nhỏ cửa sổ xuống thanh Dock' : 'Minimize window to Dock';
  const maximizeLabel = isWindowFullscreen
    ? isVi
      ? 'Thu về kích thước cửa sổ chuẩn'
      : 'Exit window full screen'
    : isVi
      ? 'Phóng to cửa sổ toàn màn hình'
      : 'Enter window full screen';

  return (
    <div className="relative flex h-full w-full items-center justify-center">
      <section
        key={windowId}
        aria-label={windowTitle}
        data-background-windows={hasBackgroundWindows ? 'true' : undefined}
        className={`macos-window animate-window-open relative z-10 flex w-full flex-col overflow-hidden ${
          isWindowFullscreen
            ? 'fixed bottom-0 left-0 right-0 top-8 z-30 h-[calc(100dvh-2rem)] max-w-none rounded-none'
            : 'h-full max-h-[47rem] max-w-6xl rounded-xl min-[1400px]:max-w-7xl'
        }`}
      >
        {/* macOS Unified Title Bar / Toolbar */}
        <div
          onDoubleClick={onToggleWindowFullscreen}
          className="macos-window-titlebar flex h-11 shrink-0 select-none items-center justify-between gap-2 px-3.5 sm:px-4 lg:h-12"
        >
          {/* Left: Authentic macOS Traffic Lights + Back/Forward Chevrons */}
          <div className="flex shrink-0 items-center gap-4">
            <div className="group flex items-center gap-2" role="group" aria-label="Window controls">
              <button
                type="button"
                onClick={onCloseWindow}
                title={closeLabel}
                aria-label={closeLabel}
                className="inline-flex h-3 w-3 items-center justify-center rounded-full border-[0.5px] border-black/20 bg-[#FF5F57] text-[#4D0000] focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-400"
              >
                <X className="h-2 w-2 opacity-0 transition group-hover:opacity-100" strokeWidth={3} />
              </button>
              <button
                type="button"
                onClick={onMinimizeWindow}
                title={minimizeLabel}
                aria-label={minimizeLabel}
                className="inline-flex h-3 w-3 items-center justify-center rounded-full border-[0.5px] border-black/20 bg-[#FEBC2E] text-[#5C3B00] focus:outline-none focus-visible:ring-2 focus-visible:ring-amber-400"
              >
                <Minus className="h-2 w-2 opacity-0 transition group-hover:opacity-100" strokeWidth={3} />
              </button>
              <button
                type="button"
                onClick={onToggleWindowFullscreen}
                title={maximizeLabel}
                aria-label={maximizeLabel}
                className="inline-flex h-3 w-3 items-center justify-center rounded-full border-[0.5px] border-black/20 bg-[#28C840] text-[#004D0E] focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-400"
              >
                {isWindowFullscreen ? (
                  <Minimize2
                    className="h-[7px] w-[7px] opacity-0 transition group-hover:opacity-100"
                    strokeWidth={3}
                  />
                ) : (
                  <Maximize2
                    className="h-[7px] w-[7px] opacity-0 transition group-hover:opacity-100"
                    strokeWidth={3}
                  />
                )}
              </button>
            </div>

            {hasPrevNext ? (
              <div className="hidden items-center gap-0.5 sm:flex">
                <button
                  type="button"
                  onClick={() => onSelectApp(prevId)}
                  aria-label={isVi ? 'Ứng dụng trước' : 'Previous app'}
                  className="mac-menubar-btn mac-text-secondary inline-flex h-7 w-7 items-center justify-center rounded-md"
                >
                  <ChevronLeft className="h-4 w-4" />
                </button>
                <button
                  type="button"
                  onClick={() => onSelectApp(nextId)}
                  aria-label={isVi ? 'Ứng dụng tiếp theo' : 'Next app'}
                  className="mac-menubar-btn mac-text-secondary inline-flex h-7 w-7 items-center justify-center rounded-md"
                >
                  <ChevronRight className="h-4 w-4" />
                </button>
              </div>
            ) : null}
          </div>

          {/* Center Window Title */}
          <div className="flex min-w-0 items-center gap-2">
            <MacAppIcon appId={windowId} gradientClass={gradientClass} size="xs" />
            <span className="mac-text-primary truncate text-[13px] font-semibold">
              {windowTitle}
            </span>
          </div>

          {/* Right Toolbar Actions */}
          <div className="flex shrink-0 items-center gap-1.5">
            {isWindowFullscreen ? (
              <button
                type="button"
                onClick={onToggleWindowFullscreen}
                className="mac-pill-emerald inline-flex items-center gap-1 rounded-lg px-2.5 py-1 text-[11px] font-semibold"
              >
                <Minimize2 className="h-3 w-3" />
                <span className="hidden sm:inline">
                  {isVi ? 'Thu nhỏ khung' : 'Restore Window'}
                </span>
              </button>
            ) : null}

            {onOpenSpotlight ? (
              <button
                type="button"
                onClick={onOpenSpotlight}
                className="mac-chip hidden items-center gap-1 rounded-lg px-2.5 py-1 text-[11px] font-medium md:inline-flex"
              >
                <Search className="mac-accent-cyan h-3 w-3" />
                <span>⌘K</span>
              </button>
            ) : null}

            <button
              type="button"
              onClick={onOpenLaunchpad}
              className="mac-chip inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-[11px] font-semibold"
            >
              <LayoutGrid className="mac-accent-violet h-3 w-3" />
              <span className="hidden sm:inline">Launchpad</span>
            </button>
          </div>
        </div>

        {/* Compact / Tablet Horizontal App Switcher Bar (< 1024px) */}
        {showAppSidebar ? (
          <div className="macos-scroll mac-divider flex shrink-0 items-center gap-1.5 overflow-x-auto border-b px-3 py-2 lg:hidden">
            {apps.map((app) => {
              const selected = app.id === windowId;
              return (
                <button
                  key={`mobile-tab-${app.id}`}
                  type="button"
                  onClick={() => onSelectApp(app.id)}
                  className={`inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-md px-2.5 py-1 text-xs font-medium ${
                    selected ? 'mac-sidebar-item-active' : 'mac-chip'
                  }`}
                >
                  <span>{app.shortName}</span>
                </button>
              );
            })}
          </div>
        ) : null}

        {/* Workspace Body: Vibrancy Sidebar + Scrollable App Content */}
        <div className="flex min-h-0 flex-1 flex-col lg:flex-row">
          {showAppSidebar ? (
            <aside
              aria-label={isVi ? 'Danh sách ứng dụng' : 'Applications'}
              className="macos-window-sidebar hidden w-56 shrink-0 flex-col justify-between p-2.5 lg:flex"
            >
              <div className="macos-scroll overflow-y-auto">
                <p className="mac-text-muted px-2 pt-1 text-[11px] font-semibold">
                  {isVi ? 'Ứng dụng Đề tài' : 'Applications'}
                </p>
                <div className="mt-1.5 flex flex-col gap-0.5">
                  {apps.map((app) => {
                    const selected = app.id === windowId;
                    return (
                      <button
                        key={app.id}
                        type="button"
                        onClick={() => onSelectApp(app.id)}
                        aria-current={selected ? 'page' : undefined}
                        className={`flex items-center gap-2.5 rounded-md px-2 py-1.5 text-left ${
                          selected ? 'mac-sidebar-item-active' : 'mac-sidebar-item'
                        }`}
                      >
                        <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                        <span className="min-w-0 flex-1 truncate text-[13px] font-medium">
                          {app.shortName}
                        </span>
                      </button>
                    );
                  })}
                </div>
              </div>

              <div className="mac-card-soft mt-3 rounded-lg p-2.5 text-[11px]">
                <p className="mac-text-muted font-semibold">
                  {isVi ? 'Nhóm tác giả' : 'Student Authors'}
                </p>
                <p className="mac-text-primary mt-1 font-medium">Đào Duy Hưng · 11B5</p>
                <p className="mac-text-primary font-medium">Nguyễn Trường Giang · 10C1</p>
              </div>
            </aside>
          ) : null}

          <div className="flex min-h-0 min-w-0 flex-1 flex-col">
            <div className="macos-scroll min-h-0 min-w-0 flex-1 overflow-y-auto select-text p-4 sm:p-6">
              {children}
            </div>

            {/* Guided macOS Window Footer Navigation */}
            {hasPrevNext ? (
              <div className="macos-window-footer flex shrink-0 items-center justify-between gap-2 px-4 py-2 text-xs">
                <button
                  type="button"
                  onClick={() => onSelectApp(prevId)}
                  className="mac-text-secondary inline-flex items-center gap-1 font-medium transition hover:underline"
                >
                  <ChevronLeft className="h-3.5 w-3.5" />
                  <span className="truncate">{prevApp?.shortName}</span>
                </button>
                <span className="mac-text-muted hidden font-mono text-[10.5px] sm:inline">
                  {currentIndex + 1} / {MAC_APP_ORDER.length} · ⌘K {isVi ? 'Tìm nhanh' : 'Spotlight'}
                </span>
                <button
                  type="button"
                  onClick={() => onSelectApp(nextId)}
                  className="mac-accent-blue inline-flex items-center gap-1 font-semibold hover:underline"
                >
                  <span className="truncate">{nextApp?.shortName}</span>
                  <ChevronRight className="h-3.5 w-3.5" />
                </button>
              </div>
            ) : null}
          </div>
        </div>
      </section>
    </div>
  );
}
