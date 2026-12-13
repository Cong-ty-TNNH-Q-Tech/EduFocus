import { AppWindow, X } from 'lucide-react';
import type { Locale, MacAppDefinition, MacAppId } from '../../data/macDesktopData';
import { MacAppIcon } from './MacAppIcon';

export interface MacMissionControlModalProps {
  readonly isOpen: boolean;
  readonly locale: Locale;
  readonly apps: readonly MacAppDefinition[];
  readonly openAppIds: readonly MacAppId[];
  readonly onSelectApp: (id: MacAppId) => void;
  readonly onCloseApp: (id: MacAppId) => void;
  readonly onClose: () => void;
}

export function MacMissionControlModal({
  isOpen,
  locale,
  apps,
  openAppIds,
  onSelectApp,
  onCloseApp,
  onClose,
}: MacMissionControlModalProps) {
  if (!isOpen) {
    return null;
  }

  const isVi = locale === 'vi';
  const openApps = apps.filter((a) => openAppIds.includes(a.id));

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Mission Control"
      onClick={onClose}
      className="mac-modal-backdrop fixed inset-0 z-50 flex flex-col justify-between p-6"
    >
      {/* Top macOS Spaces Strip */}
      <div
        onClick={(e) => e.stopPropagation()}
        className="macos-popover mx-auto flex items-center gap-3 rounded-2xl px-4 py-2"
      >
        <AppWindow className="mac-accent-blue h-4 w-4 shrink-0" />
        <span className="mac-text-primary text-xs font-bold">
          Desktop 1 — EduFocus MacBook Workspace
        </span>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close Mission Control"
          className="mac-chip ml-2 rounded-full p-1"
        >
          <X className="h-3.5 w-3.5" />
        </button>
      </div>

      {/* Center Exposé Open Windows Grid */}
      <div
        onClick={(e) => e.stopPropagation()}
        className="mx-auto my-auto w-full max-w-5xl"
      >
        {openApps.length === 0 ? (
          <div className="macos-window mx-auto max-w-3xl rounded-3xl p-6 text-center sm:p-8">
            <p className="mac-text-primary text-lg font-extrabold">
              {isVi
                ? 'Hiện chưa có cửa sổ nào đang mở trên Desktop'
                : 'No Open Windows on Desktop'}
            </p>
            <p className="mac-text-secondary mt-1 text-xs sm:text-sm">
              {isVi
                ? 'Chọn nhanh một ứng dụng bên dưới để mở cửa sổ thuyết trình:'
                : 'Click any application below to launch a presentation window:'}
            </p>
            <div className="mt-6 grid grid-cols-2 gap-3 sm:grid-cols-4">
              {apps.map((app) => (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => {
                    onSelectApp(app.id);
                    onClose();
                  }}
                  className="mac-card flex flex-col items-center gap-2 rounded-2xl p-4 transition hover:-translate-y-1 hover:border-blue-500/40"
                >
                  <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="lg" />
                  <span className="mac-text-primary text-xs font-bold">{app.shortName}</span>
                </button>
              ))}
            </div>
          </div>
        ) : (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {openApps.map((app) => (
              <div
                key={app.id}
                className="macos-window group relative flex flex-col justify-between rounded-2xl p-5 transition hover:-translate-y-1"
              >
                <button
                  type="button"
                  onClick={() => onCloseApp(app.id)}
                  aria-label={`Close ${app.shortName}`}
                  className="mac-card mac-text-primary absolute -left-2 -top-2 inline-flex h-6 w-6 items-center justify-center rounded-full opacity-100 shadow-lg transition hover:bg-rose-600 hover:text-white focus-visible:opacity-100 sm:opacity-0 sm:group-hover:opacity-100"
                >
                  <X className="h-3.5 w-3.5" />
                </button>

                <button
                  type="button"
                  onClick={() => {
                    onSelectApp(app.id);
                    onClose();
                  }}
                  className="flex flex-col items-start text-left"
                >
                  <div className="flex items-center gap-2.5">
                    <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="sm" />
                    <div>
                      <p className="mac-text-primary text-sm font-extrabold">{app.shortName}</p>
                      <p className="mac-accent-blue text-[11px] font-semibold">{app.subtitle}</p>
                    </div>
                  </div>
                  <p className="mac-text-secondary mt-3 line-clamp-2 text-xs">
                    {app.windowTitle}
                  </p>
                </button>
              </div>
            ))}
          </div>
        )}
      </div>

      <div className="mx-auto">
        <p className="macos-popover mac-text-secondary rounded-full px-4 py-1.5 text-center text-xs font-medium">
          {isVi
            ? 'Nhấn vào vùng trống hoặc phím Esc để quay về màn hình MacBook'
            : 'Click empty space or press Esc to return to desktop'}
        </p>
      </div>
    </div>
  );
}
