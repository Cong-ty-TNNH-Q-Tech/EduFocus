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
      className="fixed inset-0 z-50 flex flex-col justify-between bg-slate-950/75 p-6 backdrop-blur-2xl"
    >
      {/* Top macOS Spaces Strip */}
      <div
        onClick={(e) => e.stopPropagation()}
        className="mx-auto flex items-center gap-3 rounded-2xl border border-white/20 bg-slate-900/75 px-4 py-2"
      >
        <AppWindow className="h-4 w-4 text-cyan-300" />
        <span className="text-xs font-bold text-white">
          Desktop 1 — EduFocus MacBook Workspace
        </span>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close Mission Control"
          className="ml-2 rounded-full bg-white/10 p-1 text-slate-300 hover:bg-white/20 hover:text-white"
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
          <div className="text-center">
            <p className="text-lg font-bold text-white">
              {isVi
                ? 'Hiện chưa có cửa sổ nào đang mở trên Desktop'
                : 'No Open Windows on Desktop'}
            </p>
            <p className="mt-1 text-xs text-slate-300">
              {isVi
                ? 'Chọn nhanh một ứng dụng bên dưới để mở cửa sổ:'
                : 'Click any application below to launch a window:'}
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
                  className="macos-widget flex flex-col items-center gap-2 rounded-2xl p-4 transition hover:scale-105 hover:border-cyan-300/50"
                >
                  <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="lg" />
                  <span className="text-xs font-bold text-white">{app.shortName}</span>
                </button>
              ))}
            </div>
          </div>
        ) : (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {openApps.map((app) => (
              <div
                key={app.id}
                className="macos-window group relative flex flex-col justify-between rounded-2xl p-5 transition hover:scale-[1.03] hover:border-cyan-300/60"
              >
                <button
                  type="button"
                  onClick={() => onCloseApp(app.id)}
                  aria-label={`Close ${app.shortName}`}
                  className="absolute -left-2 -top-2 inline-flex h-6 w-6 items-center justify-center rounded-full border border-white/30 bg-slate-900 text-slate-200 opacity-0 shadow-lg transition group-hover:opacity-100 hover:bg-rose-600 hover:text-white"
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
                      <p className="text-sm font-extrabold text-white">{app.shortName}</p>
                      <p className="text-[11px] text-cyan-300">{app.subtitle}</p>
                    </div>
                  </div>
                  <p className="mt-3 line-clamp-2 text-xs text-slate-300">{app.windowTitle}</p>
                </button>
              </div>
            ))}
          </div>
        )}
      </div>

      <p className="text-center text-xs text-slate-400">
        {isVi
          ? 'Nhấn vào vùng trống hoặc phím Esc để quay về màn hình MacBook'
          : 'Click empty space or press Esc to return to desktop'}
      </p>
    </div>
  );
}
