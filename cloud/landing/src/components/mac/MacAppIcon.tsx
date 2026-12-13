import {
  BookOpenCheck,
  Building2,
  GraduationCap,
  HardDrive,
  Layers,
  ScanEye,
  Search,
  ShieldCheck,
  SlidersHorizontal,
  Trash2,
  Users,
} from 'lucide-react';
import type { MacAppId } from '../../data/macDesktopData';

export type SpecialMacIconId =
  | 'finder'
  | 'launchpad'
  | 'spotlight'
  | 'settings'
  | 'trash'
  | 'macintosh-hd';

export type AnyMacIconId = MacAppId | SpecialMacIconId;

export type MacIconSize = 'xs' | 'sm' | 'md' | 'lg' | 'xl';

export interface MacAppIconProps {
  readonly appId: AnyMacIconId;
  readonly gradientClass?: string;
  readonly size?: MacIconSize;
  readonly badge?: string;
}

const SIZE_CLASSES: Record<
  MacIconSize,
  { readonly box: string; readonly icon: string; readonly badge: string }
> = {
  xs: {
    box: 'h-6 w-6',
    icon: 'h-3.5 w-3.5',
    badge: 'hidden',
  },
  sm: {
    box: 'h-11 w-11',
    icon: 'h-5 w-5',
    badge: '-right-1.5 -top-1 px-1.5 py-0.5 text-[8px]',
  },
  md: {
    box: 'h-11 w-11 sm:h-12 sm:w-12',
    icon: 'h-5 w-5 sm:h-6 sm:w-6',
    badge: '-right-1.5 -top-1 px-1.5 py-0.5 text-[9px]',
  },
  lg: {
    box: 'h-14 w-14',
    icon: 'h-7 w-7',
    badge: '-right-1.5 -top-1 px-1.5 py-0.5 text-[9px]',
  },
  xl: {
    box: 'h-16 w-16 sm:h-20 sm:w-20',
    icon: 'h-8 w-8 sm:h-10 sm:w-10',
    badge: '-right-2 -top-1 px-2 py-0.5 text-[10px]',
  },
};

export function MacAppIcon({
  appId,
  gradientClass = 'from-indigo-500 via-indigo-600 to-teal-500',
  size = 'md',
  badge,
}: MacAppIconProps) {
  const dims = SIZE_CLASSES[size];

  // Authentic macOS Finder two-tone smiling icon
  if (appId === 'finder') {
    return (
      <span className="relative inline-flex select-none items-center justify-center">
        <span
          className={`macos-squircle relative inline-flex ${dims.box} items-center justify-center overflow-hidden bg-gradient-to-b from-sky-300 via-sky-500 to-blue-700`}
        >
          <span
            aria-hidden="true"
            className="pointer-events-none absolute inset-y-0 left-0 w-1/2 bg-gradient-to-b from-sky-400 to-blue-600"
          />
          <span
            aria-hidden="true"
            className="pointer-events-none absolute inset-y-0 right-0 w-1/2 bg-gradient-to-b from-sky-100 to-sky-300"
          />
          <svg
            viewBox="0 0 36 36"
            className="relative z-10 h-4/5 w-4/5"
            fill="none"
            aria-hidden="true"
          >
            <path
              d="M19 6 C17.5 13, 16.5 17, 15.5 21 L20 21"
              stroke="#0F172A"
              strokeWidth="2.2"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
            <circle cx="11.5" cy="14" r="1.7" fill="#0F172A" />
            <circle cx="24.5" cy="14" r="1.7" fill="#0F172A" />
            <path
              d="M10.5 24.5 C14.5 29, 21.5 29, 25.5 24.5"
              stroke="#0F172A"
              strokeWidth="2.3"
              strokeLinecap="round"
            />
          </svg>
        </span>
      </span>
    );
  }

  // Authentic macOS Launchpad 3x3 colorful app grid icon
  if (appId === 'launchpad') {
    return (
      <span className="relative inline-flex select-none items-center justify-center">
        <span
          className={`macos-squircle relative inline-flex ${dims.box} items-center justify-center overflow-hidden bg-gradient-to-br from-slate-100 via-slate-200 to-slate-300 p-2`}
        >
          <span className="grid h-full w-full grid-cols-3 gap-1">
            <span className="rounded-[3px] bg-rose-500" />
            <span className="rounded-[3px] bg-amber-400" />
            <span className="rounded-[3px] bg-emerald-500" />
            <span className="rounded-[3px] bg-sky-500" />
            <span className="rounded-[3px] bg-indigo-500" />
            <span className="rounded-[3px] bg-fuchsia-500" />
            <span className="rounded-[3px] bg-teal-500" />
            <span className="rounded-[3px] bg-orange-500" />
            <span className="rounded-[3px] bg-violet-600" />
          </span>
        </span>
      </span>
    );
  }

  const resolvedGradient =
    appId === 'spotlight'
      ? 'from-slate-600 via-slate-700 to-slate-900'
      : appId === 'settings'
        ? 'from-slate-500 via-slate-600 to-slate-800'
        : appId === 'trash'
          ? 'from-slate-100 via-slate-200 to-slate-400'
          : appId === 'macintosh-hd'
            ? 'from-slate-100 via-slate-300 to-slate-500'
            : gradientClass;

  const textTone =
    appId === 'trash' || appId === 'macintosh-hd' ? 'text-slate-800' : 'text-white';

  return (
    <span className="relative inline-flex select-none items-center justify-center">
      <span
        className={`macos-squircle relative inline-flex ${dims.box} items-center justify-center overflow-hidden bg-gradient-to-br ${resolvedGradient} ${textTone}`}
      >
        <span
          aria-hidden="true"
          className="pointer-events-none absolute inset-x-0 top-0 h-1/2 bg-gradient-to-b from-white/35 to-transparent"
        />
        {renderGlyph(appId, dims.icon)}
      </span>
      {badge ? (
        <span
          className={`pointer-events-none absolute ${dims.badge} whitespace-nowrap rounded-full border border-white/50 bg-rose-600 font-mono leading-none font-bold tracking-tight text-white shadow-md`}
        >
          {badge}
        </span>
      ) : null}
    </span>
  );
}

function renderGlyph(appId: Exclude<AnyMacIconId, 'finder' | 'launchpad'>, iconClass: string) {
  switch (appId) {
    case 'overview':
      return <GraduationCap className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'authors':
      return <Users className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'features':
      return <ScanEye className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'architecture':
      return <Layers className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'privacy':
      return <ShieldCheck className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'plans':
      return <Building2 className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'faq':
      return <BookOpenCheck className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'spotlight':
      return <Search className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'settings':
      return <SlidersHorizontal className={`${iconClass} relative z-10 drop-shadow`} strokeWidth={2.1} />;
    case 'trash':
      return <Trash2 className={`${iconClass} relative z-10`} strokeWidth={2} />;
    case 'macintosh-hd':
      return <HardDrive className={`${iconClass} relative z-10`} strokeWidth={2} />;
  }
}
