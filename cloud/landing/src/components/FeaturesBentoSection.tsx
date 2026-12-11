import { useState } from 'react';
import {
  BarChart3,
  Clock,
  Eye,
  KeyRound,
  ShieldAlert,
  SlidersHorizontal,
  Smartphone,
  Sparkles,
} from 'lucide-react';
import type {
  FeatureCategory,
  FeatureItem,
  LandingLocaleContent,
} from '../data/landingContent';

interface FeaturesBentoSectionProps {
  readonly content: LandingLocaleContent['features'];
}

const ICON_MAP: Record<FeatureItem['iconName'], typeof ShieldAlert> = {
  shield: ShieldAlert,
  eye: Eye,
  key: KeyRound,
  sliders: SlidersHorizontal,
  clock: Clock,
  barChart: BarChart3,
  smartphone: Smartphone,
};

export function FeaturesBentoSection({ content }: FeaturesBentoSectionProps) {
  const [filter, setFilter] = useState<FeatureCategory>('all');

  const visibleItems =
    filter === 'all'
      ? content.items
      : content.items.filter((item) => item.category === filter);

  return (
    <section
      id="tinh-nang"
      aria-labelledby="features-heading"
      className="bg-white py-20 sm:py-24"
    >
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="flex flex-col justify-between gap-6 lg:flex-row lg:items-end">
          <div className="max-w-3xl">
            <div className="inline-flex items-center gap-2 rounded-full bg-[#EEEEFF] px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#3F40B8]">
              <Sparkles className="h-3.5 w-3.5" aria-hidden="true" />
              <span>{content.kicker}</span>
            </div>
            <h2
              id="features-heading"
              className="mt-4 text-2xl font-extrabold tracking-tight text-[#141827] sm:text-4xl"
            >
              {content.heading}
            </h2>
            <p className="mt-3 text-base leading-relaxed text-[#525A72]">
              {content.description}
            </p>
          </div>

          {/* Interactive Category Filter */}
          <div
            role="group"
            aria-label="Filter capabilities"
            className="flex flex-wrap gap-1.5 rounded-2xl border border-[#E2E6F3] bg-[#F5F7FC] p-1.5"
          >
            {content.filters.map((tab) => {
              const active = filter === tab.id;
              return (
                <button
                  key={tab.id}
                  type="button"
                  aria-pressed={active}
                  onClick={() => setFilter(tab.id)}
                  className={`rounded-xl px-3.5 py-2 text-xs font-bold transition-all ${
                    active
                      ? 'bg-[#5B5CE2] text-white shadow-sm'
                      : 'text-[#525A72] hover:bg-white hover:text-[#141827]'
                  }`}
                >
                  {tab.label}
                </button>
              );
            })}
          </div>
        </div>

        {/* Asymmetric 6-Column Bento Grid */}
        <div className="mt-10 grid gap-5 md:grid-cols-6">
          {visibleItems.map((item) => {
            const Icon = ICON_MAP[item.iconName];
            const spanClass =
              filter === 'all' && item.span === 'wide'
                ? 'md:col-span-3'
                : filter === 'all'
                  ? 'md:col-span-2'
                  : 'md:col-span-3';

            const iconTheme =
              item.accent === 'teal'
                ? 'bg-[#E6FAF8] text-[#0D8A89]'
                : item.accent === 'amber'
                  ? 'bg-[#FFF4E5] text-[#B54708]'
                  : 'bg-[#EEEEFF] text-[#4546C9]';

            return (
              <article
                key={item.id}
                className={`${spanClass} shadow-card-subtle flex flex-col justify-between rounded-3xl border border-[#E3E7F4] bg-[#FAFBFD] p-6 transition-all duration-200 hover:-translate-y-0.5 hover:border-[#C7CFEF] hover:bg-white`}
              >
                <div>
                  <div className="flex items-center justify-between gap-3">
                    <span
                      className={`inline-flex h-11 w-11 items-center justify-center rounded-2xl ${iconTheme}`}
                    >
                      <Icon className="h-5 w-5" aria-hidden="true" />
                    </span>
                    <span className="rounded-full border border-[#E3E7F3] bg-white px-3 py-1 font-mono text-[10.5px] font-bold text-[#535B75]">
                      {item.tag}
                    </span>
                  </div>

                  <h3 className="mt-5 text-lg font-extrabold tracking-tight text-[#151A2E]">
                    {item.title}
                  </h3>
                  <p className="mt-2.5 text-sm leading-relaxed text-[#505872]">
                    {item.description}
                  </p>
                </div>

                <div className="mt-6 border-t border-[#ECEFF8] pt-3.5 font-mono text-[11px] font-semibold text-[#5E6680]">
                  {item.footer}
                </div>
              </article>
            );
          })}
        </div>
      </div>
    </section>
  );
}
