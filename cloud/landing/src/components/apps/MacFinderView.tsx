import { useState } from 'react';
import { Folder, HardDrive, LayoutGrid, List, ShieldCheck, Users } from 'lucide-react';
import type {
  Locale,
  MacAppDefinition,
  MacAppId,
  StudentAuthorProfile,
} from '../../data/macDesktopData';
import { MacAppIcon } from '../mac/MacAppIcon';

export interface MacFinderViewProps {
  readonly locale: Locale;
  readonly apps: readonly MacAppDefinition[];
  readonly authors: readonly StudentAuthorProfile[];
  readonly onOpenApp: (id: MacAppId) => void;
}

type FinderFolder = 'applications' | 'authors';
type FinderViewMode = 'grid' | 'list';

export function MacFinderView({
  locale,
  apps,
  authors,
  onOpenApp,
}: MacFinderViewProps) {
  const [folder, setFolder] = useState<FinderFolder>('applications');
  const [viewMode, setViewMode] = useState<FinderViewMode>('grid');
  const isVi = locale === 'vi';

  return (
    <div className="flex h-full flex-col justify-between space-y-4">
      <div>
        {/* Finder Path & View Toolbar */}
        <div className="mac-card flex flex-wrap items-center justify-between gap-2 rounded-2xl px-4 py-2.5">
          <div className="mac-text-secondary flex items-center gap-2 text-xs">
            <HardDrive className="mac-accent-blue h-4 w-4 shrink-0" />
            <span className="mac-text-primary font-semibold">Macintosh HD</span>
            <span>▸</span>
            <h1 className="mac-accent-blue text-xs font-bold sm:text-sm">
              {folder === 'applications'
                ? isVi
                  ? 'Ứng dụng Đề tài (Applications)'
                  : 'Project Applications'
                : isVi
                  ? 'Hồ sơ 2 Học sinh Tác giả'
                  : 'Student Author Profiles'}
            </h1>
          </div>

          <div className="flex items-center gap-1.5">
            <button
              type="button"
              onClick={() => setFolder('applications')}
              className={`inline-flex items-center gap-1.5 rounded-xl px-2.5 py-1.5 text-xs font-semibold transition ${
                folder === 'applications'
                  ? 'bg-blue-600 text-white shadow-sm'
                  : 'mac-chip'
              }`}
            >
              <Folder className="h-3.5 w-3.5 shrink-0" />
              <span>{isVi ? 'Ứng dụng (7)' : 'Applications (7)'}</span>
            </button>
            <button
              type="button"
              onClick={() => setFolder('authors')}
              className={`inline-flex items-center gap-1.5 rounded-xl px-2.5 py-1.5 text-xs font-semibold transition ${
                folder === 'authors'
                  ? 'bg-blue-600 text-white shadow-sm'
                  : 'mac-chip'
              }`}
            >
              <Users className="h-3.5 w-3.5 shrink-0" />
              <span>{isVi ? 'Tác giả (2)' : 'Authors (2)'}</span>
            </button>

            <div className="mac-segmented ml-1 inline-flex rounded-xl p-0.5">
              <button
                type="button"
                onClick={() => setViewMode('grid')}
                aria-label="Grid view"
                className={`rounded-lg p-1.5 ${
                  viewMode === 'grid' ? 'mac-segmented-item-active' : 'mac-segmented-item'
                }`}
              >
                <LayoutGrid className="h-3.5 w-3.5" />
              </button>
              <button
                type="button"
                onClick={() => setViewMode('list')}
                aria-label="List view"
                className={`rounded-lg p-1.5 ${
                  viewMode === 'list' ? 'mac-segmented-item-active' : 'mac-segmented-item'
                }`}
              >
                <List className="h-3.5 w-3.5" />
              </button>
            </div>
          </div>
        </div>

        {/* Applications Folder Contents */}
        {folder === 'applications' ? (
          viewMode === 'grid' ? (
            <div className="mt-4 grid grid-cols-2 gap-3.5 sm:grid-cols-3 lg:grid-cols-4">
              {apps.map((app) => (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => onOpenApp(app.id)}
                  className="mac-card group flex flex-col items-center rounded-2xl p-4 text-center transition hover:-translate-y-1 hover:border-blue-500/40"
                >
                  <MacAppIcon
                    appId={app.id}
                    gradientClass={app.gradientClass}
                    size="lg"
                    badge={app.badge}
                  />
                  <span className="mac-text-primary mt-2.5 text-xs font-bold group-hover:text-blue-600 sm:text-sm">
                    {app.shortName}.app
                  </span>
                  <span className="mac-text-secondary mt-1 line-clamp-2 text-[11px]">
                    {app.subtitle}
                  </span>
                </button>
              ))}
            </div>
          ) : (
            <div className="mac-card mt-4 overflow-hidden rounded-2xl">
              <div>
                {apps.map((app) => (
                  <button
                    key={app.id}
                    type="button"
                    onClick={() => onOpenApp(app.id)}
                    className="mac-divider flex w-full items-center justify-between gap-3 border-b px-4 py-2.5 text-left transition last:border-b-0 hover:bg-blue-600/10"
                  >
                    <span className="flex items-center gap-3">
                      <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                      <span className="mac-text-primary text-xs font-bold">
                        {app.shortName}.app
                      </span>
                    </span>
                    <span className="mac-text-secondary truncate text-xs">{app.subtitle}</span>
                    <span className="mac-accent-blue font-mono text-[11px] font-semibold">
                      {isVi ? 'Ứng dụng macOS' : 'Application'}
                    </span>
                  </button>
                ))}
              </div>
            </div>
          )
        ) : (
          <div className="mt-4 grid grid-cols-1 gap-4 md:grid-cols-2">
            {authors.map((member) => (
              <button
                key={member.id}
                type="button"
                onClick={() => onOpenApp('authors')}
                className="mac-card flex items-start gap-3.5 rounded-2xl p-4 text-left transition hover:-translate-y-0.5 hover:border-blue-500/40"
              >
                <span className="macos-squircle flex h-12 w-12 shrink-0 items-center justify-center bg-gradient-to-br from-indigo-500 to-teal-500 text-sm font-extrabold text-white">
                  {member.initials}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="mac-text-primary block text-sm font-extrabold">
                    {member.fullName}.vcf
                  </span>
                  <span className="mac-accent-teal mt-0.5 block font-mono text-xs font-semibold">
                    {member.classLabel}: {member.className} · {member.birthDate}
                  </span>
                  <span className="mac-text-secondary mt-1 block text-xs">{member.roleTitle}</span>
                </span>
              </button>
            ))}
          </div>
        )}
      </div>

      {/* macOS Finder Status Footer Bar */}
      <div className="mac-card-soft mac-text-secondary flex flex-wrap items-center justify-between gap-2 rounded-2xl px-4 py-2.5 text-[11px]">
        <span>
          {folder === 'applications'
            ? isVi
              ? '7 ứng dụng thuyết trình sẵn sàng — Nhấn vào bất kỳ ứng dụng nào để mở'
              : '7 presentation apps ready — Click any bundle to launch'
            : isVi
              ? '2 học sinh đồng tác giả đề tài'
              : '2 student co-authors'}
        </span>
        <span className="mac-accent-emerald inline-flex items-center gap-1 font-mono font-semibold">
          <ShieldCheck className="h-3.5 w-3.5 shrink-0" />
          <span>Macintosh HD · Local-first SQLCipher</span>
        </span>
      </div>
    </div>
  );
}
