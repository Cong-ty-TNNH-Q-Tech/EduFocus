import { useState } from 'react';
import type { Locale, MacAppDefinition, MacAppId } from '../../data/macDesktopData';
import { MacAppIcon } from './MacAppIcon';
import type { ActiveSurfaceKind } from './MacMenuBar';

export interface MacDockProps {
  readonly locale: Locale;
  readonly apps: readonly MacAppDefinition[];
  readonly focusedSurface: ActiveSurfaceKind;
  readonly openAppIds: readonly MacAppId[];
  readonly minimizedAppIds: readonly MacAppId[];
  readonly bouncingId: string | null;
  readonly isFinderOpen: boolean;
  readonly isTrashOpen: boolean;
  readonly isLaunchpadOpen: boolean;
  readonly isWindowFullscreen: boolean;
  readonly launchpadLabel: string;
  readonly tooltipSuffix: string;
  readonly onOpenApp: (id: MacAppId) => void;
  readonly onOpenFinder: () => void;
  readonly onOpenTrash: () => void;
  readonly onToggleLaunchpad: () => void;
}

function getFisheyeScaleClass(index: number, hoveredIndex: number | null): string {
  if (hoveredIndex === null) {
    return 'translate-y-0 scale-100';
  }
  const distance = Math.abs(index - hoveredIndex);
  if (distance === 0) {
    return '-translate-y-3.5 scale-125 z-20';
  }
  if (distance === 1) {
    return '-translate-y-2 scale-110 z-10';
  }
  if (distance === 2) {
    return '-translate-y-1 scale-105';
  }
  return 'translate-y-0 scale-100';
}

export function MacDock({
  locale,
  apps,
  focusedSurface,
  openAppIds,
  minimizedAppIds,
  bouncingId,
  isFinderOpen,
  isTrashOpen,
  isLaunchpadOpen,
  isWindowFullscreen,
  launchpadLabel,
  tooltipSuffix,
  onOpenApp,
  onOpenFinder,
  onOpenTrash,
  onToggleLaunchpad,
}: MacDockProps) {
  const [hoveredIdx, setHoveredIdx] = useState<number | null>(null);
  const isVi = locale === 'vi';

  const minimizedApps = apps.filter((a) => minimizedAppIds.includes(a.id));

  return (
    <nav
      aria-label="macOS Application Dock"
      onMouseLeave={() => setHoveredIdx(null)}
      className={`z-40 mx-auto flex w-full max-w-full justify-center px-2 pb-2 pt-1 transition ${
        isWindowFullscreen ? 'fixed bottom-0 inset-x-0 opacity-0 hover:opacity-100 focus-within:opacity-100' : 'relative'
      }`}
    >
      <div className="macos-dock flex max-w-full items-end gap-1.5 rounded-[24px] px-3 pb-1.5 pt-2 sm:gap-2 sm:px-3.5">
        {/* Index 0: Authentic macOS Finder (Always has active dot in macOS!) */}
        <button
          type="button"
          onClick={onOpenFinder}
          onMouseEnter={() => setHoveredIdx(0)}
          className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 focus:outline-none ${getFisheyeScaleClass(0, hoveredIdx)} ${
            bouncingId === 'finder' ? 'animate-dock-bounce' : ''
          }`}
        >
          <span className="pointer-events-none absolute -top-9 z-30 hidden whitespace-nowrap rounded-lg border border-white/20 bg-slate-950/92 px-2.5 py-1 text-[11px] font-medium text-white shadow-xl group-hover:block group-focus-visible:block">
            Finder
          </span>
          <MacAppIcon appId="finder" size="md" />
          <span
            aria-hidden="true"
            className={`h-1 w-1 rounded-full ${
              isFinderOpen || focusedSurface === null
                ? 'bg-white/90 shadow-[0_0_6px_#ffffff]'
                : 'bg-white/65'
            }`}
          />
        </button>

        {/* Index 1: macOS Launchpad */}
        <button
          type="button"
          onClick={onToggleLaunchpad}
          onMouseEnter={() => setHoveredIdx(1)}
          aria-pressed={isLaunchpadOpen}
          className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 focus:outline-none ${getFisheyeScaleClass(1, hoveredIdx)}`}
        >
          <span className="pointer-events-none absolute -top-9 z-30 hidden whitespace-nowrap rounded-lg border border-white/20 bg-slate-950/92 px-2.5 py-1 text-[11px] font-medium text-white shadow-xl group-hover:block group-focus-visible:block">
            Launchpad · {launchpadLabel}
          </span>
          <MacAppIcon appId="launchpad" size="md" />
          <span
            aria-hidden="true"
            className={`h-1 w-1 rounded-full transition ${
              isLaunchpadOpen ? 'bg-white shadow-[0_0_6px_#ffffff]' : 'bg-transparent'
            }`}
          />
        </button>

        {/* Left Glass Divider */}
        <div aria-hidden="true" className="mx-0.5 mb-2.5 h-10 w-px shrink-0 bg-white/22" />

        {/* Indices 2..8: All 7 EduFocus Project & Author macOS Applications */}
        {apps.map((app, i) => {
          const dockIdx = i + 2;
          const isOpen = openAppIds.includes(app.id);
          const isFocused = focusedSurface === app.id && !minimizedAppIds.includes(app.id);
          return (
            <button
              key={app.id}
              type="button"
              onClick={() => onOpenApp(app.id)}
              onMouseEnter={() => setHoveredIdx(dockIdx)}
              aria-label={`${app.shortName} — ${app.subtitle}`}
              aria-current={isFocused ? 'true' : undefined}
              className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 focus:outline-none ${getFisheyeScaleClass(dockIdx, hoveredIdx)} ${
                bouncingId === app.id ? 'animate-dock-bounce' : ''
              }`}
            >
              {/* macOS Frosted Pill Tooltip above Dock Icon */}
              <span className="pointer-events-none absolute -top-10 z-30 hidden whitespace-nowrap rounded-lg border border-white/22 bg-slate-950/92 px-2.5 py-1 text-[11px] font-medium text-white shadow-xl group-hover:block group-focus-visible:block">
                <strong className="text-cyan-300">{app.shortName}</strong> ·{' '}
                {app.subtitle || tooltipSuffix}
              </span>

              <MacAppIcon
                appId={app.id}
                gradientClass={app.gradientClass}
                size="md"
                badge={app.badge}
              />

              {/* Authentic macOS Running Indicator Dot (ONLY lit when app is actually open!) */}
              <span
                aria-hidden="true"
                className={`h-1 w-1 rounded-full transition ${
                  isFocused
                    ? 'bg-cyan-300 shadow-[0_0_8px_#67e8f9]'
                    : isOpen
                      ? 'bg-white/85'
                      : 'bg-transparent'
                }`}
              />
            </button>
          );
        })}

        {/* Right Glass Divider (Minimized Windows Stack + Trash, just like real macOS Dock!) */}
        <div aria-hidden="true" className="mx-0.5 mb-2.5 h-10 w-px shrink-0 bg-white/22" />

        {/* Minimized Windows Stack (appears dynamically when user clicks Yellow Minimize 🟡) */}
        {minimizedApps.map((minApp, j) => {
          const idx = apps.length + 2 + j;
          return (
            <button
              key={`min-${minApp.id}`}
              type="button"
              onClick={() => onOpenApp(minApp.id)}
              onMouseEnter={() => setHoveredIdx(idx)}
              title={
                isVi
                  ? `Khôi phục cửa sổ ${minApp.shortName}`
                  : `Restore ${minApp.shortName} window`
              }
              className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 opacity-85 hover:opacity-100 focus:outline-none ${getFisheyeScaleClass(idx, hoveredIdx)}`}
            >
              <span className="pointer-events-none absolute -top-9 z-30 hidden whitespace-nowrap rounded-lg border border-amber-300/30 bg-slate-950/92 px-2.5 py-1 text-[11px] font-medium text-amber-200 shadow-xl group-hover:block">
                {isVi ? `Đã thu nhỏ: ${minApp.shortName}` : `Minimized: ${minApp.shortName}`}
              </span>
              <MacAppIcon
                appId={minApp.id}
                gradientClass={minApp.gradientClass}
                size="sm"
              />
              <span aria-hidden="true" className="h-1 w-1 rounded-full bg-amber-300" />
            </button>
          );
        })}

        {/* Trash / Bin Icon */}
        <button
          type="button"
          onClick={onOpenTrash}
          onMouseEnter={() => setHoveredIdx(apps.length + 2 + minimizedApps.length)}
          aria-label={isVi ? 'Thùng rác' : 'Trash'}
          className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 focus:outline-none ${getFisheyeScaleClass(
            apps.length + 2 + minimizedApps.length,
            hoveredIdx,
          )}`}
        >
          <span className="pointer-events-none absolute -top-9 z-30 hidden whitespace-nowrap rounded-lg border border-white/20 bg-slate-950/92 px-2.5 py-1 text-[11px] font-medium text-white shadow-xl group-hover:block group-focus-visible:block">
            {isVi ? 'Thùng rác' : 'Trash'}
          </span>
          <MacAppIcon appId="trash" size="md" />
          <span
            aria-hidden="true"
            className={`h-1 w-1 rounded-full ${
              isTrashOpen ? 'bg-white/90' : 'bg-transparent'
            }`}
          />
        </button>
      </div>
    </nav>
  );
}
