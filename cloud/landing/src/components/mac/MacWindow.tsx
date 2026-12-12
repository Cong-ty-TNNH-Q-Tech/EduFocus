import type { ReactNode } from 'react';
import {
  ChevronLeft,
  ChevronRight,
  LayoutGrid,
  Maximize2,
  Minimize2,
  Minus,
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
    <div className="relative flex w-full items-center justify-center">
      {/* Subtle stacked background window card cue when multiple apps are open */}
      {hasBackgroundWindows && !isWindowFullscreen ? (
        <div
          aria-hidden="true"
          className="pointer-events-none absolute -top-2.5 h-full w-[96%] rounded-2xl border border-white/12 bg-slate-900/45 shadow-xl backdrop-blur-md"
        />
      ) : null}

      <section
        key={windowId}
        aria-label={windowTitle}
        className={`macos-window animate-window-open relative z-10 flex w-full flex-col overflow-hidden ${
          isWindowFullscreen
            ? 'fixed bottom-0 left-0 right-0 top-8 z-30 h-[calc(100vh-2rem)] max-w-none rounded-none'
            : 'h-[calc(100vh-8.4rem)] max-h-[46rem] max-w-6xl rounded-2xl min-[1400px]:max-w-7xl'
        }`}
      >
        {/* macOS Translucent Window Title Bar (Double-click toggles full screen like real macOS!) */}
        <div
          onDoubleClick={onToggleWindowFullscreen}
          className="flex h-11 shrink-0 select-none items-center justify-between gap-2 border-b border-white/12 bg-slate-950/50 px-3.5 sm:px-4"
        >
          {/* Left: Authentic macOS Traffic Lights + History Chevrons */}
          <div className="flex items-center gap-3">
            <div className="group flex items-center gap-2" role="group" aria-label="Window controls">
              <button
                type="button"
                onClick={onCloseWindow}
                title={closeLabel}
                aria-label={closeLabel}
                className="inline-flex h-3.5 w-3.5 items-center justify-center rounded-full border border-[#E0443E] bg-[#FF5F57] text-[#4D0000] transition hover:brightness-110 focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-300"
              >
                <X className="h-2.5 w-2.5 opacity-0 transition group-hover:opacity-100" strokeWidth={3} />
              </button>
              <button
                type="button"
                onClick={onMinimizeWindow}
                title={minimizeLabel}
                aria-label={minimizeLabel}
                className="inline-flex h-3.5 w-3.5 items-center justify-center rounded-full border border-[#D89E24] bg-[#FEBC2E] text-[#5C3B00] transition hover:brightness-110 focus:outline-none focus-visible:ring-2 focus-visible:ring-amber-200"
              >
                <Minus
                  className="h-2.5 w-2.5 opacity-0 transition group-hover:opacity-100"
                  strokeWidth={3}
                />
              </button>
              <button
                type="button"
                onClick={onToggleWindowFullscreen}
                title={maximizeLabel}
                aria-label={maximizeLabel}
                className="inline-flex h-3.5 w-3.5 items-center justify-center rounded-full border border-[#1AAB29] bg-[#28C840] text-[#004D0E] transition hover:brightness-110 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-200"
              >
                {isWindowFullscreen ? (
                  <Minimize2
                    className="h-2 w-2 opacity-0 transition group-hover:opacity-100"
                    strokeWidth={3}
                  />
                ) : (
                  <Maximize2
                    className="h-2 w-2 opacity-0 transition group-hover:opacity-100"
                    strokeWidth={3}
                  />
                )}
              </button>
            </div>

            {hasPrevNext ? (
              <div className="hidden items-center gap-1 sm:flex">
                <button
                  type="button"
                  onClick={() => onSelectApp(prevId)}
                  aria-label={isVi ? 'Ứng dụng trước' : 'Previous app'}
                  className="inline-flex h-6.5 w-6.5 items-center justify-center rounded-md border border-white/10 bg-white/6 text-slate-300 transition hover:bg-white/15 hover:text-white"
                >
                  <ChevronLeft className="h-3.5 w-3.5" />
                </button>
                <button
                  type="button"
                  onClick={() => onSelectApp(nextId)}
                  aria-label={isVi ? 'Ứng dụng tiếp theo' : 'Next app'}
                  className="inline-flex h-6.5 w-6.5 items-center justify-center rounded-md border border-white/10 bg-white/6 text-slate-300 transition hover:bg-white/15 hover:text-white"
                >
                  <ChevronRight className="h-3.5 w-3.5" />
                </button>
              </div>
            ) : null}
          </div>

          {/* Center Window Title */}
          <div className="flex min-w-0 items-center gap-2">
            <MacAppIcon appId={windowId} gradientClass={gradientClass} size="xs" />
            <span className="truncate text-xs font-semibold tracking-tight text-slate-100 sm:text-[13px]">
              {windowTitle}
            </span>
          </div>

          {/* Right Toolbar Actions */}
          <div className="flex items-center gap-1.5">
            {isWindowFullscreen ? (
              <button
                type="button"
                onClick={onToggleWindowFullscreen}
                className="inline-flex items-center gap-1 rounded-md border border-emerald-400/35 bg-emerald-500/20 px-2 py-0.5 text-[11px] font-semibold text-emerald-100 transition hover:bg-emerald-500/35"
              >
                <Minimize2 className="h-3 w-3" />
                <span className="hidden sm:inline">
                  {isVi ? 'Thu nhỏ khung' : 'Restore Window'}
                </span>
              </button>
            ) : null}

            <button
              type="button"
              onClick={onOpenLaunchpad}
              className="inline-flex items-center gap-1.5 rounded-md border border-white/12 bg-white/8 px-2 py-0.5 text-[11px] font-medium text-slate-200 transition hover:bg-white/16 hover:text-white"
            >
              <LayoutGrid className="h-3 w-3 text-fuchsia-300" />
              <span className="hidden md:inline">Launchpad</span>
            </button>
          </div>
        </div>

        {/* Workspace Body: Vibrancy Sidebar + Scrollable App Content */}
        <div className="flex min-h-0 flex-1 flex-col lg:flex-row">
          {showAppSidebar ? (
            <aside
              aria-label={isVi ? 'Danh sách ứng dụng' : 'Applications'}
              className="macos-window-sidebar hidden w-52 shrink-0 flex-col justify-between p-2.5 lg:flex"
            >
              <div className="macos-scroll overflow-y-auto">
                <p className="px-2 text-[10px] font-bold tracking-widest text-slate-400">
                  {isVi ? 'ỨNG DỤNG ĐỀ TÀI' : 'APPLICATIONS'}
                </p>
                <div className="mt-2 flex flex-col gap-0.5">
                  {apps.map((app) => {
                    const selected = app.id === windowId;
                    return (
                      <button
                        key={app.id}
                        type="button"
                        onClick={() => onSelectApp(app.id)}
                        className={`flex items-center gap-2 rounded-lg px-2 py-1.5 text-left transition ${
                          selected
                            ? 'bg-blue-500/45 text-white ring-1 ring-blue-400/50'
                            : 'text-slate-300 hover:bg-white/8 hover:text-white'
                        }`}
                      >
                        <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                        <span className="min-w-0 flex-1 truncate text-xs font-medium">
                          {app.shortName}
                        </span>
                      </button>
                    );
                  })}
                </div>
              </div>

              <div className="mt-3 rounded-xl border border-white/10 bg-white/5 p-2.5 text-[11px] text-slate-300">
                <p className="font-semibold text-cyan-300">
                  {isVi ? '2 Học sinh Thực hiện' : '2 Student Authors'}
                </p>
                <p className="mt-1 text-slate-200">Đào Duy Hưng · 11B5</p>
                <p className="text-slate-200">Nguyễn Trường Giang · 10C1</p>
              </div>
            </aside>
          ) : null}

          <div className="macos-scroll min-h-0 min-w-0 flex-1 overflow-y-auto select-text p-4 sm:p-6">
            {children}
          </div>
        </div>
      </section>
    </div>
  );
}
