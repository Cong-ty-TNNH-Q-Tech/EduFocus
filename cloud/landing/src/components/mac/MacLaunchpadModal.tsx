import { useEffect } from 'react';
import { LayoutGrid, X } from 'lucide-react';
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
      className="mac-modal-backdrop fixed inset-0 z-50 flex items-center justify-center p-4"
      onClick={onClose}
    >
      <div
        className="macos-window animate-window-open relative max-h-[90vh] w-full max-w-4xl overflow-y-auto rounded-3xl p-6 sm:p-9"
        onClick={(e) => e.stopPropagation()}
      >
        <button
          type="button"
          onClick={onClose}
          aria-label={closeLabel}
          className="mac-chip absolute right-4 top-4 inline-flex h-9 w-9 items-center justify-center rounded-full"
        >
          <X className="h-4 w-4" />
        </button>

        <div className="mx-auto max-w-2xl text-center">
          <span className="mac-pill-violet inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
            <LayoutGrid className="h-3.5 w-3.5 shrink-0" />
            <span>MACOS LAUNCHPAD</span>
          </span>
          <h2 className="mac-text-primary mt-2.5 text-2xl font-extrabold tracking-tight sm:text-3xl">
            {heading}
          </h2>
          <p className="mac-text-secondary mt-1.5 text-sm">{subheading}</p>
        </div>

        <div className="mt-7 grid grid-cols-2 gap-3.5 sm:grid-cols-3 md:grid-cols-4">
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
                className={`group flex flex-col items-center rounded-2xl p-4 text-center transition hover:-translate-y-1 ${
                  isCurrent
                    ? 'mac-indigo-card ring-2 ring-blue-500/45'
                    : 'mac-card hover:border-blue-500/40'
                }`}
              >
                <MacAppIcon
                  appId={app.id}
                  gradientClass={app.gradientClass}
                  size="xl"
                  badge={app.badge}
                />
                <span className="mac-text-primary mt-3 text-sm font-bold group-hover:text-blue-600">
                  {app.shortName}
                </span>
                <span className="mac-text-secondary mt-1 line-clamp-2 text-xs">
                  {app.subtitle}
                </span>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}
