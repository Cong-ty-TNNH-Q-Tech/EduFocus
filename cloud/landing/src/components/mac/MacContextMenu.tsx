import {
  FolderOpen,
  Info,
  LayoutGrid,
  Maximize,
  Moon,
  Sparkles,
  Sun,
  Users,
} from 'lucide-react';
import type { Locale, MacAppId } from '../../data/macDesktopData';
import type { LandingTheme } from '../../theme/landingTheme';
import type { MacWallpaperId } from './MacControlCenter';

export type ContextZone =
  | 'tl'
  | 'tc'
  | 'tr'
  | 'ml'
  | 'mc'
  | 'mr'
  | 'bl'
  | 'bc'
  | 'br';

export interface MacContextMenuProps {
  readonly zone: ContextZone | null;
  readonly locale: Locale;
  readonly theme: LandingTheme;
  readonly isBrowserFullscreen: boolean;
  readonly onOpenApp: (id: MacAppId) => void;
  readonly onOpenFinder: () => void;
  readonly onOpenLaunchpad: () => void;
  readonly onOpenAboutMac: () => void;
  readonly onToggleBrowserFullscreen: () => void;
  readonly onToggleTheme: () => void;
  readonly onCycleWallpaper: () => void;
  readonly currentWallpaper: MacWallpaperId;
  readonly onClose: () => void;
}

const ZONE_POSITION_CLASSES: Record<ContextZone, string> = {
  tl: 'left-6 top-11',
  tc: 'left-1/3 top-11',
  tr: 'right-6 top-11',
  ml: 'left-6 top-1/3',
  mc: 'left-1/3 top-1/3',
  mr: 'right-6 top-1/3',
  bl: 'left-6 bottom-24',
  bc: 'left-1/3 bottom-24',
  br: 'right-6 bottom-24',
};

export function MacContextMenu({
  zone,
  locale,
  theme,
  isBrowserFullscreen,
  onOpenApp,
  onOpenFinder,
  onOpenLaunchpad,
  onOpenAboutMac,
  onToggleBrowserFullscreen,
  onToggleTheme,
  onCycleWallpaper,
  currentWallpaper,
  onClose,
}: MacContextMenuProps) {
  if (!zone) {
    return null;
  }

  const isVi = locale === 'vi';
  const posClass = ZONE_POSITION_CLASSES[zone];

  return (
    <div
      className="fixed inset-0 z-50"
      onClick={onClose}
      onContextMenu={(e) => {
        e.preventDefault();
        onClose();
      }}
    >
      <div
        role="menu"
        aria-label="Desktop Context Menu"
        onClick={(e) => e.stopPropagation()}
        className={`macos-popover animate-window-open fixed ${posClass} w-64 rounded-xl p-1.5 text-left text-xs text-slate-100`}
      >
        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenApp('overview');
            onClose();
          }}
          className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <Sparkles className="h-3.5 w-3.5 text-cyan-300" />
          <span>{isVi ? 'Mở Tổng quan Đề tài EduFocus' : 'Open EduFocus Overview'}</span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenApp('authors');
            onClose();
          }}
          className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <Users className="h-3.5 w-3.5 text-indigo-300" />
          <span>{isVi ? 'Mở Hồ sơ 2 Học sinh Tác giả' : 'Open 2 Student Authors'}</span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenFinder();
            onClose();
          }}
          className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <FolderOpen className="h-3.5 w-3.5 text-sky-300" />
          <span>{isVi ? 'Mở Thư mục Finder' : 'Open Finder Folder'}</span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenLaunchpad();
            onClose();
          }}
          className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <LayoutGrid className="h-3.5 w-3.5 text-fuchsia-300" />
          <span>{isVi ? 'Mở Bảng ứng dụng Launchpad' : 'Open Launchpad'}</span>
        </button>

        <div className="my-1 h-px bg-white/12" />

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onToggleBrowserFullscreen();
            onClose();
          }}
          className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <Maximize className="h-3.5 w-3.5 text-emerald-300" />
          <span>
            {isBrowserFullscreen
              ? isVi
                ? 'Thoát Chế độ Toàn màn hình'
                : 'Exit Full Screen'
              : isVi
                ? 'Chế độ Toàn màn hình (Full Screen)'
                : 'Enter Full Screen Mode'}
          </span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onToggleTheme();
            onClose();
          }}
          className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <span className="inline-flex items-center gap-2.5">
            {theme === 'dark' ? (
              <Sun className="h-3.5 w-3.5 text-amber-300" />
            ) : (
              <Moon className="h-3.5 w-3.5 text-indigo-300" />
            )}
            <span>
              {theme === 'dark'
                ? isVi
                  ? 'Chuyển sang Chế độ Sáng'
                  : 'Switch to Light Mode'
                : isVi
                  ? 'Chuyển sang Chế độ Tối'
                  : 'Switch to Dark Mode'}
            </span>
          </span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onCycleWallpaper();
            onClose();
          }}
          className="flex w-full items-center justify-between rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <span>{isVi ? 'Đổi Hình nền macOS' : 'Switch macOS Wallpaper'}</span>
          <span className="font-mono text-[10px] capitalize opacity-75">{currentWallpaper}</span>
        </button>

        <div className="my-1 h-px bg-white/12" />

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenAboutMac();
            onClose();
          }}
          className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-1.5 transition hover:bg-blue-500"
        >
          <Info className="h-3.5 w-3.5 text-slate-300" />
          <span>{isVi ? 'Giới thiệu về MacBook này...' : 'About This MacBook...'}</span>
        </button>
      </div>
    </div>
  );
}
