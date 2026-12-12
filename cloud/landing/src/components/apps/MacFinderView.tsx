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
        <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-white/10 bg-slate-950/60 px-3.5 py-2.5">
          <div className="flex items-center gap-2 text-xs text-slate-300">
            <HardDrive className="h-4 w-4 text-cyan-300" />
            <span className="font-semibold text-white">Macintosh HD</span>
            <span>▸</span>
            <h1 className="text-xs font-bold text-cyan-200 sm:text-sm">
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
              className={`inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-semibold transition ${
                folder === 'applications'
                  ? 'bg-blue-500 text-white'
                  : 'bg-white/8 text-slate-300 hover:bg-white/15'
              }`}
            >
              <Folder className="h-3.5 w-3.5" />
              <span>{isVi ? 'Ứng dụng (7)' : 'Applications (7)'}</span>
            </button>
            <button
              type="button"
              onClick={() => setFolder('authors')}
              className={`inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-semibold transition ${
                folder === 'authors'
                  ? 'bg-blue-500 text-white'
                  : 'bg-white/8 text-slate-300 hover:bg-white/15'
              }`}
            >
              <Users className="h-3.5 w-3.5" />
              <span>{isVi ? 'Tác giả (2)' : 'Authors (2)'}</span>
            </button>

            <div className="ml-1 inline-flex rounded-lg border border-white/12 bg-slate-900 p-0.5">
              <button
                type="button"
                onClick={() => setViewMode('grid')}
                aria-label="Grid view"
                className={`rounded p-1 ${
                  viewMode === 'grid' ? 'bg-white/20 text-white' : 'text-slate-400'
                }`}
              >
                <LayoutGrid className="h-3.5 w-3.5" />
              </button>
              <button
                type="button"
                onClick={() => setViewMode('list')}
                aria-label="List view"
                className={`rounded p-1 ${
                  viewMode === 'list' ? 'bg-white/20 text-white' : 'text-slate-400'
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
                  className="group flex flex-col items-center rounded-2xl border border-white/10 bg-slate-950/45 p-4 text-center transition hover:-translate-y-1 hover:border-blue-400/45 hover:bg-blue-500/15"
                >
                  <MacAppIcon
                    appId={app.id}
                    gradientClass={app.gradientClass}
                    size="lg"
                    badge={app.badge}
                  />
                  <span className="mt-2.5 text-xs font-bold text-white group-hover:text-cyan-200 sm:text-sm">
                    {app.shortName}.app
                  </span>
                  <span className="mt-1 line-clamp-2 text-[11px] text-slate-300">
                    {app.subtitle}
                  </span>
                </button>
              ))}
            </div>
          ) : (
            <div className="mt-4 overflow-hidden rounded-xl border border-white/10 bg-slate-950/50">
              <div className="divide-y divide-white/8">
                {apps.map((app) => (
                  <button
                    key={app.id}
                    type="button"
                    onClick={() => onOpenApp(app.id)}
                    className="flex w-full items-center justify-between gap-3 px-4 py-2.5 text-left transition hover:bg-blue-500/25"
                  >
                    <span className="flex items-center gap-3">
                      <MacAppIcon appId={app.id} gradientClass={app.gradientClass} size="xs" />
                      <span className="text-xs font-bold text-white">{app.shortName}.app</span>
                    </span>
                    <span className="truncate text-xs text-slate-300">{app.subtitle}</span>
                    <span className="font-mono text-[11px] text-cyan-300">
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
                className="flex items-start gap-3.5 rounded-2xl border border-white/12 bg-slate-950/55 p-4 text-left transition hover:border-cyan-400/45 hover:bg-white/10"
              >
                <span className="macos-squircle flex h-12 w-12 shrink-0 items-center justify-center bg-gradient-to-br from-indigo-500 to-teal-500 text-sm font-extrabold text-white">
                  {member.initials}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block text-sm font-extrabold text-white">
                    {member.fullName}.vcf
                  </span>
                  <span className="mt-0.5 block font-mono text-xs text-cyan-300">
                    {member.classLabel}: {member.className} · {member.birthDate}
                  </span>
                  <span className="mt-1 block text-xs text-slate-300">{member.roleTitle}</span>
                </span>
              </button>
            ))}
          </div>
        )}
      </div>

      {/* macOS Finder Status Footer Bar */}
      <div className="flex items-center justify-between rounded-xl border border-white/10 bg-slate-950/60 px-3.5 py-2 text-[11px] text-slate-300">
        <span>
          {folder === 'applications'
            ? isVi
              ? '7 ứng dụng thuyết trình sẵn sàng — Nhấn vào bất kỳ ứng dụng nào để mở'
              : '7 presentation apps ready — Click any bundle to launch'
            : isVi
              ? '2 học sinh đồng tác giả đề tài'
              : '2 student co-authors'}
        </span>
        <span className="inline-flex items-center gap-1 font-mono text-emerald-300">
          <ShieldCheck className="h-3.5 w-3.5" />
          <span>Macintosh HD · Local-first SQLCipher</span>
        </span>
      </div>
    </div>
  );
}
