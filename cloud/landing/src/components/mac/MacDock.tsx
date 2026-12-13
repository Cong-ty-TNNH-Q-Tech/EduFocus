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
    return 'sm:-translate-y-3 sm:scale-120 z-20';
  }
  if (distance === 1) {
    return 'sm:-translate-y-1.5 sm:scale-108 z-10';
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
        isWindowFullscreen
          ? 'fixed inset-x-0 bottom-0 opacity-0 focus-within:opacity-100 hover:opacity-100'
          : 'relative'
      }`}
    >
      <div className="macos-dock macos-scroll flex max-w-full items-end gap-1.5 overflow-x-auto rounded-[22px] px-2.5 pb-1.5 pt-2.5 sm:gap-2 lg:overflow-visible lg:px-3.5">
        {/* Index 0: Authentic macOS Finder */}
        <button
          type="button"
          onClick={onOpenFinder}
          onMouseEnter={() => setHoveredIdx(0)}
          className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 focus:outline-none ${getFisheyeScaleClass(0, hoveredIdx)} ${
            bouncingId === 'finder' ? 'animate-dock-bounce' : ''
          }`}
        >
          <span className="mac-dock-tooltip pointer-events-none absolute -top-10 z-30 hidden whitespace-nowrap rounded-lg px-2.5 py-1 text-[11px] font-semibold group-hover:block group-focus-visible:block">
            Finder
          </span>
          <MacAppIcon appId="finder" size="md" />
          <span
            aria-hidden="true"
            className={`h-1 w-1 rounded-full ${
              isFinderOpen || focusedSurface === null ? 'mac-dock-dot-active' : 'mac-dock-dot opacity-60'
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
          <span className="mac-dock-tooltip pointer-events-none absolute -top-10 z-30 hidden whitespace-nowrap rounded-lg px-2.5 py-1 text-[11px] font-semibold group-hover:block group-focus-visible:block">
            Launchpad · {launchpadLabel}
          </span>
          <MacAppIcon appId="launchpad" size="md" />
          <span
            aria-hidden="true"
            className={`h-1 w-1 rounded-full transition ${
              isLaunchpadOpen ? 'mac-dock-dot-active' : 'bg-transparent'
            }`}
          />
        </button>

        {/* Left Glass Divider */}
        <div aria-hidden="true" className="mac-dock-divider mx-0.5 mb-2.5 h-9 w-px shrink-0" />

        {/* Indices 2..8: All 7 EduFocus Project & Author Applications */}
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
              <span className="mac-dock-tooltip pointer-events-none absolute -top-10 z-30 hidden whitespace-nowrap rounded-lg px-2.5 py-1 text-[11px] font-medium group-hover:block group-focus-visible:block">
                <strong className="mac-accent-indigo font-bold">{app.shortName}</strong> ·{' '}
                {app.subtitle || tooltipSuffix}
              </span>

              <MacAppIcon
                appId={app.id}
                gradientClass={app.gradientClass}
                size="md"
                badge={app.badge}
              />

              <span
                aria-hidden="true"
                className={`h-1 w-1 rounded-full transition ${
                  isFocused
                    ? 'mac-dock-dot-active'
                    : isOpen
                      ? 'mac-dock-dot'
                      : 'bg-transparent'
                }`}
              />
            </button>
          );
        })}

        {/* Right Glass Divider */}
        <div aria-hidden="true" className="mac-dock-divider mx-0.5 mb-2.5 h-9 w-px shrink-0" />

        {/* Minimized Windows Stack */}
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
              className={`dock-item-transition group relative flex shrink-0 flex-col items-center gap-1 px-0.5 opacity-90 hover:opacity-100 focus:outline-none ${getFisheyeScaleClass(idx, hoveredIdx)}`}
            >
              <span className="mac-dock-tooltip pointer-events-none absolute -top-10 z-30 hidden whitespace-nowrap rounded-lg px-2.5 py-1 text-[11px] font-semibold group-hover:block">
                {isVi ? `Đã thu nhỏ: ${minApp.shortName}` : `Minimized: ${minApp.shortName}`}
              </span>
              <MacAppIcon
                appId={minApp.id}
                gradientClass={minApp.gradientClass}
                size="sm"
              />
              <span aria-hidden="true" className="h-1 w-1 rounded-full bg-amber-500" />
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
          <span className="mac-dock-tooltip pointer-events-none absolute -top-10 z-30 hidden whitespace-nowrap rounded-lg px-2.5 py-1 text-[11px] font-semibold group-hover:block group-focus-visible:block">
            {isVi ? 'Thùng rác' : 'Trash'}
          </span>
          <MacAppIcon appId="trash" size="md" />
          <span
            aria-hidden="true"
            className={`h-1 w-1 rounded-full ${
              isTrashOpen ? 'mac-dock-dot-active' : 'bg-transparent'
            }`}
          />
        </button>
      </div>
    </nav>
  );
}
