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
      <div className="mac-card rounded-3xl p-5 sm:p-6">
        <span className="mac-pill-teal inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
          <Sparkles className="h-3.5 w-3.5 shrink-0" />
          <span>{content.headerKicker}</span>
        </span>
        <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold tracking-tight sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mac-text-secondary mt-2 max-w-4xl text-sm leading-relaxed">
          {content.headerDesc}
        </p>

        {/* macOS Segmented Filter Pills */}
        <div className="mac-segmented mt-4 inline-flex flex-wrap gap-1 rounded-2xl p-1.5">
          {content.filterTabs.map((tab) => {
            const active = filter === tab.id;
            return (
              <button
                key={tab.id}
                type="button"
                onClick={() => setFilter(tab.id)}
                aria-pressed={active}
                className={`rounded-xl px-3.5 py-1.5 text-xs font-semibold ${
                  active ? 'mac-segmented-item-active' : 'mac-segmented-item'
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
            className="mac-card flex flex-col justify-between rounded-3xl p-5 transition hover:-translate-y-0.5 hover:border-blue-500/35"
          >
            <div>
              <div className="flex items-center justify-between gap-2">
                <span className="mac-pill-cyan inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 font-mono text-[10px] font-bold">
                  {renderCategoryIcon(item.id)}
                  <span>{item.badge}</span>
                </span>
              </div>

              <h2 className="mac-text-primary mt-3 text-lg font-extrabold tracking-tight">
                {item.title}
              </h2>
              <p className="mac-text-secondary mt-2 text-xs leading-relaxed sm:text-sm">
                {item.summary}
              </p>

              <ul className="mt-3.5 space-y-2">
                {item.highlights.map((hl) => (
                  <li
                    key={hl}
                    className="mac-text-secondary flex items-start gap-2 text-xs leading-relaxed"
                  >
                    <CheckCircle2 className="mac-accent-teal mt-0.5 h-3.5 w-3.5 shrink-0" />
                    <span>{hl}</span>
                  </li>
                ))}
              </ul>
            </div>

            <div className="mac-divider mt-4 border-t pt-3">
              <span className="mac-pill-indigo inline-block rounded-lg px-2.5 py-1 font-mono text-[11px] font-semibold">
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
      return <ScanEye className="h-3.5 w-3.5 shrink-0" />;
    case 'live-snapshot-e2ee':
      return <MonitorSmartphone className="h-3.5 w-3.5 shrink-0" />;
    case 'chatbot-shield':
      return <ShieldAlert className="h-3.5 w-3.5 shrink-0" />;
    case 'service-pin':
      return <Lock className="h-3.5 w-3.5 shrink-0" />;
    default:
      return <BarChart3 className="h-3.5 w-3.5 shrink-0" />;
  }
}
