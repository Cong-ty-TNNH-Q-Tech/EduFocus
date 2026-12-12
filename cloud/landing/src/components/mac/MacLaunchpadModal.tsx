import { useEffect } from 'react';
import { X } from 'lucide-react';
import type { MacAppDefinition, MacAppId } from '../../data/macDesktopData';
import { MacAppIcon } from './MacAppIcon';

export interface MacLaunchpadModalProps {
  readonly isOpen: boolean;
  readonly heading: string;
  readonly subheading: string;
  readonly closeLabel: string;
  readonly apps: readonly MacAppDefinition[];
  readonly activeAppId: MacAppId;
  readonly onSelectApp: (id: MacAppId) => void;
  readonly onClose: () => void;
}

export function MacLaunchpadModal({
  isOpen,
  heading,
  subheading,
  closeLabel,
  apps,
  activeAppId,
  onSelectApp,
  onClose,
}: MacLaunchpadModalProps) {
  useEffect(() => {
    if (!isOpen) {
      return;
    }
    const handleKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onClose();
      }
    };
    document.addEventListener('keydown', handleKey);
    return () => document.removeEventListener('keydown', handleKey);
  }, [isOpen, onClose]);

  if (!isOpen) {
    return null;
  }

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Launchpad"
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/75 p-4 backdrop-blur-2xl"
      onClick={onClose}
    >
      <div
        className="animate-window-open relative w-full max-w-4xl rounded-3xl border border-white/20 bg-slate-900/75 p-6 shadow-2xl sm:p-10"
        onClick={(e) => e.stopPropagation()}
      >
        <button
          type="button"
          onClick={onClose}
          aria-label={closeLabel}
          className="absolute right-4 top-4 inline-flex h-9 w-9 items-center justify-center rounded-full border border-white/15 bg-white/10 text-slate-200 transition hover:bg-white/20 hover:text-white"
        >
          <X className="h-4 w-4" />
        </button>

        <div className="mx-auto max-w-2xl text-center">
          <p className="font-mono text-xs font-semibold tracking-widest text-fuchsia-300">
            MACOS LAUNCHPAD
          </p>
          <h2 className="mt-1.5 text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
            {heading}
          </h2>
          <p className="mt-2 text-sm text-slate-300">{subheading}</p>
        </div>

        <div className="mt-8 grid grid-cols-2 gap-4 sm:grid-cols-3 md:grid-cols-4">
          {apps.map((app) => {
            const isCurrent = app.id === activeAppId;
            return (
              <button
                key={app.id}
                type="button"
                onClick={() => {
                  onSelectApp(app.id);
                  onClose();
                }}
                className={`group flex flex-col items-center rounded-2xl border p-4 text-center transition hover:-translate-y-1.5 ${
                  isCurrent
                    ? 'border-cyan-400/50 bg-indigo-500/25 ring-1 ring-cyan-300/40'
                    : 'border-white/10 bg-white/5 hover:border-white/25 hover:bg-white/12'
                }`}
              >
                <MacAppIcon
                  appId={app.id}
                  gradientClass={app.gradientClass}
                  size="xl"
                  badge={app.badge}
                />
                <span className="mt-3 text-sm font-bold text-white group-hover:text-cyan-200">
                  {app.shortName}
                </span>
                <span className="mt-1 line-clamp-2 text-xs text-slate-300">{app.subtitle}</span>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}
