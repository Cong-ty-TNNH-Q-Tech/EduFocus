import { useState } from 'react';
import {
  BarChart3,
  CheckCircle2,
  Lock,
  MonitorSmartphone,
  ScanEye,
  ShieldAlert,
  Sparkles,
} from 'lucide-react';
import type { FeatureModuleItem, MacLocaleData } from '../../data/macDesktopData';

export interface FeaturesAiAppViewProps {
  readonly content: MacLocaleData['featuresApp'];
}

type CategoryFilter = 'all' | FeatureModuleItem['category'];

export function FeaturesAiAppView({ content }: FeaturesAiAppViewProps) {
  const [filter, setFilter] = useState<CategoryFilter>('all');

  const visibleItems =
    filter === 'all'
      ? content.items
      : content.items.filter((item) => item.category === filter);

  return (
    <div className="space-y-5">
      {/* Header & Category Filter Toolbar */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-teal-300">
          <Sparkles className="h-4 w-4" />
          <span>{content.headerKicker}</span>
        </p>
        <h1 className="mt-2 text-balance text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mt-2 max-w-4xl text-sm leading-relaxed text-slate-300">
          {content.headerDesc}
        </p>

        {/* macOS Segmented Filter Pills */}
        <div className="mt-4 flex flex-wrap gap-2">
          {content.filterTabs.map((tab) => {
            const active = filter === tab.id;
            return (
              <button
                key={tab.id}
                type="button"
                onClick={() => setFilter(tab.id)}
                aria-pressed={active}
                className={`rounded-xl px-3.5 py-1.5 text-xs font-semibold transition ${
                  active
                    ? 'bg-teal-500/30 text-teal-100 ring-1 ring-teal-400/50'
                    : 'border border-white/10 bg-white/6 text-slate-300 hover:bg-white/12 hover:text-white'
                }`}
              >
                {tab.label}
              </button>
            );
          })}
        </div>
      </div>

      {/* Bento Grid of Capabilities */}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-2">
        {visibleItems.map((item) => (
          <article
            key={item.id}
            className="flex flex-col justify-between rounded-2xl border border-white/12 bg-slate-950/60 p-5 transition hover:border-cyan-400/35"
          >
            <div>
              <div className="flex items-center justify-between gap-2">
                <span className="inline-flex items-center gap-1.5 rounded-full border border-cyan-400/30 bg-cyan-500/15 px-2.5 py-0.5 font-mono text-[10px] font-bold text-cyan-200">
                  {renderCategoryIcon(item.id)}
                  <span>{item.badge}</span>
                </span>
              </div>

              <h2 className="mt-3 text-lg font-extrabold tracking-tight text-white">
                {item.title}
              </h2>
              <p className="mt-2 text-xs leading-relaxed text-slate-300 sm:text-sm">
                {item.summary}
              </p>

              <ul className="mt-3.5 space-y-2">
                {item.highlights.map((hl) => (
                  <li
                    key={hl}
                    className="flex items-start gap-2 text-xs leading-relaxed text-slate-200"
                  >
                    <CheckCircle2 className="mt-0.5 h-3.5 w-3.5 shrink-0 text-teal-300" />
                    <span>{hl}</span>
                  </li>
                ))}
              </ul>
            </div>

            <div className="mt-4 border-t border-white/10 pt-3">
              <span className="inline-block rounded-lg bg-slate-900/90 px-2.5 py-1 font-mono text-[11px] font-semibold text-indigo-200">
                {item.metricTag}
              </span>
            </div>
          </article>
        ))}
      </div>
    </div>
  );
}

function renderCategoryIcon(id: string) {
  switch (id) {
    case 'gaze-yawn-ai':
      return <ScanEye className="h-3.5 w-3.5 text-teal-300" />;
    case 'live-snapshot-e2ee':
      return <MonitorSmartphone className="h-3.5 w-3.5 text-cyan-300" />;
    case 'chatbot-shield':
      return <ShieldAlert className="h-3.5 w-3.5 text-indigo-300" />;
    case 'service-pin':
      return <Lock className="h-3.5 w-3.5 text-amber-300" />;
    default:
      return <BarChart3 className="h-3.5 w-3.5 text-emerald-300" />;
  }
}
