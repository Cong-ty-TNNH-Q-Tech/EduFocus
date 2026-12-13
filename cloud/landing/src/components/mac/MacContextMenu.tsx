import {
  FolderOpen,
  Info,
  LayoutGrid,
  Maximize,
  Moon,
  Palette,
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
        className={`macos-popover animate-window-open fixed ${posClass} w-64 rounded-2xl p-1.5 text-left text-xs font-medium`}
      >
        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenApp('overview');
            onClose();
          }}
          className="mac-menu-item flex w-full items-center gap-2.5 rounded-xl px-2.5 py-1.5"
        >
          <Sparkles className="mac-accent-cyan h-3.5 w-3.5 shrink-0" />
          <span>{isVi ? 'Mở Tổng quan Đề tài EduFocus' : 'Open EduFocus Overview'}</span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenApp('authors');
            onClose();
          }}
          className="mac-menu-item flex w-full items-center gap-2.5 rounded-xl px-2.5 py-1.5"
        >
          <Users className="mac-accent-indigo h-3.5 w-3.5 shrink-0" />
          <span>{isVi ? 'Mở Hồ sơ 2 Học sinh Tác giả' : 'Open 2 Student Authors'}</span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenFinder();
            onClose();
          }}
          className="mac-menu-item flex w-full items-center gap-2.5 rounded-xl px-2.5 py-1.5"
        >
          <FolderOpen className="mac-accent-blue h-3.5 w-3.5 shrink-0" />
          <span>{isVi ? 'Mở Thư mục Finder' : 'Open Finder Folder'}</span>
        </button>

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenLaunchpad();
            onClose();
          }}
          className="mac-menu-item flex w-full items-center gap-2.5 rounded-xl px-2.5 py-1.5"
        >
          <LayoutGrid className="mac-accent-violet h-3.5 w-3.5 shrink-0" />
          <span>{isVi ? 'Mở Bảng ứng dụng Launchpad' : 'Open Launchpad'}</span>
        </button>

        <div className="mac-hr my-1 h-px" />

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onToggleBrowserFullscreen();
            onClose();
          }}
          className="mac-menu-item flex w-full items-center gap-2.5 rounded-xl px-2.5 py-1.5"
        >
          <Maximize className="mac-accent-emerald h-3.5 w-3.5 shrink-0" />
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
          className="mac-menu-item flex w-full items-center justify-between rounded-xl px-2.5 py-1.5"
        >
          <span className="inline-flex items-center gap-2.5">
            {theme === 'dark' ? (
              <Sun className="mac-accent-amber h-3.5 w-3.5 shrink-0" />
            ) : (
              <Moon className="mac-accent-indigo h-3.5 w-3.5 shrink-0" />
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
          className="mac-menu-item flex w-full items-center justify-between rounded-xl px-2.5 py-1.5"
        >
          <span className="inline-flex items-center gap-2.5">
            <Palette className="mac-accent-teal h-3.5 w-3.5 shrink-0" />
            <span>{isVi ? 'Đổi Hình nền macOS' : 'Switch macOS Wallpaper'}</span>
          </span>
          <span className="mac-text-muted font-mono text-[10px] capitalize">{currentWallpaper}</span>
        </button>

        <div className="mac-hr my-1 h-px" />

        <button
          type="button"
          role="menuitem"
          onClick={() => {
            onOpenAboutMac();
            onClose();
          }}
          className="mac-menu-item flex w-full items-center gap-2.5 rounded-xl px-2.5 py-1.5"
        >
          <Info className="mac-text-muted h-3.5 w-3.5 shrink-0" />
          <span>{isVi ? 'Giới thiệu về MacBook này...' : 'About This MacBook...'}</span>
        </button>
      </div>
    </div>
  );
}
