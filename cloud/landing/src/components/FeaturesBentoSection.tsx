import { useState } from 'react';
import {
  BarChart3,
  CheckCircle2,
  Clock,
  Eye,
  Fingerprint,
  KeyRound,
  ShieldAlert,
  ShieldBan,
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

function renderVisualWidget(id: string) {
  if (id === 'chatbot-blocker') {
    return (
      <div className="mt-5 space-y-2 rounded-2xl border border-white/[0.07] bg-[#070B18] p-3.5 font-mono text-xs">
        <div className="flex items-center justify-between text-amber-300">
          <span className="flex items-center gap-2">
            <ShieldBan className="h-3.5 w-3.5" aria-hidden="true" />
            <span>chatgpt.com · claude.ai</span>
          </span>
          <span className="rounded bg-amber-500/15 px-2 py-0.5 text-[10.5px] font-bold">
            127.0.0.1 · HTTPS CA
          </span>
        </div>
        <div className="flex items-center justify-between text-emerald-300">
          <span className="flex items-center gap-2">
            <CheckCircle2 className="h-3.5 w-3.5" aria-hidden="true" />
            <span>meet.google.com · zoom.us</span>
          </span>
          <span className="rounded bg-emerald-500/15 px-2 py-0.5 text-[10.5px] font-bold">
            ALLOWLISTED
          </span>
        </div>
      </div>
    );
  }

  if (id === 'ram-attention') {
    return (
      <div className="mt-5 grid grid-cols-3 gap-2 rounded-2xl border border-white/[0.07] bg-[#070B18] p-3.5 text-center font-mono text-[11px]">
        <div className="rounded-xl bg-white/[0.04] p-2.5">
          <p className="text-slate-400">Webcam</p>
          <p className="mt-0.5 font-bold text-white">1.5 FPS</p>
        </div>
        <div className="rounded-xl bg-teal-500/12 p-2.5 ring-1 ring-teal-400/25">
          <p className="text-teal-300">ONNX RAM</p>
          <p className="mt-0.5 font-bold text-white">14 ms</p>
        </div>
        <div className="rounded-xl bg-emerald-500/12 p-2.5 ring-1 ring-emerald-400/25">
          <p className="text-emerald-300">Disk Write</p>
          <p className="mt-0.5 font-bold text-white">0 Bytes</p>
        </div>
      </div>
    );
  }

  if (id === 'analytics-csv') {
    const heights = ['h-6', 'h-9', 'h-7', 'h-12', 'h-10', 'h-5', 'h-11'] as const;
    return (
      <div className="mt-5 flex items-end justify-between gap-2 rounded-2xl border border-white/[0.07] bg-[#070B18] px-4 py-3.5">
        <div className="flex flex-1 items-end gap-1.5">
          {heights.map((h, i) => (
            <div
              key={i}
              className={`w-full rounded-t-md ${h} ${
                i === 3
                  ? 'bg-gradient-to-t from-indigo-500 to-teal-300'
                  : 'bg-indigo-400/25'
              }`}
            />
          ))}
        </div>
        <span className="shrink-0 rounded-lg bg-indigo-500/15 px-2.5 py-1 font-mono text-[10.5px] font-bold text-indigo-200">
          CSV UTF-8
        </span>
      </div>
    );
  }

  if (id === 'mobile-companion') {
    return (
      <div className="mt-5 flex items-center justify-between gap-3 rounded-2xl border border-white/[0.07] bg-[#070B18] px-4 py-3">
        <span className="flex items-center gap-2 font-mono text-xs font-semibold text-teal-300">
          <span className="h-2 w-2 rounded-full bg-emerald-400" aria-hidden="true" />
          WSS /v1/push/stream
        </span>
        <span className="inline-flex items-center gap-1.5 rounded-lg bg-white/[0.06] px-2.5 py-1 font-mono text-[11px] font-bold text-white">
          <Fingerprint className="h-3.5 w-3.5 text-indigo-300" aria-hidden="true" />
          TTL 05:00
        </span>
      </div>
    );
  }

  if (id === 'pin-security') {
    return (
      <div className="mt-5 flex items-center justify-between rounded-2xl border border-white/[0.07] bg-[#070B18] px-4 py-3 font-mono text-xs">
        <div className="flex items-center gap-1.5" aria-hidden="true">
          {[0, 1, 2, 3, 4, 5].map((dot) => (
            <span
              key={dot}
              className="h-2.5 w-2.5 rounded-full bg-indigo-400 shadow-[0_0_8px_rgba(129,140,248,0.8)]"
            />
          ))}
        </div>
        <span className="rounded bg-indigo-500/15 px-2 py-0.5 text-[10.5px] font-bold text-indigo-200">
          PBKDF2 600K
        </span>
      </div>
    );
  }

  if (id === 'allowlist') {
    return (
      <div className="mt-5 flex items-center justify-between rounded-2xl border border-white/[0.07] bg-[#070B18] px-4 py-3 font-mono text-xs">
        <span className="truncate text-slate-200">wikipedia.org</span>
        <span className="shrink-0 rounded bg-amber-500/15 px-2 py-0.5 text-[10.5px] font-bold text-amber-300">
          29:45 TEMP
        </span>
      </div>
    );
  }

  if (id === 'schedule-service') {
    const days = ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'] as const;
    return (
      <div className="mt-5 flex items-center justify-between gap-1 rounded-2xl border border-white/[0.07] bg-[#070B18] px-3 py-3 font-mono text-[10.5px]">
        {days.map((d, idx) => (
          <span
            key={d}
            className={`flex h-7 w-7 items-center justify-center rounded-lg font-bold ${
              idx < 5
                ? 'bg-teal-500/20 text-teal-200 ring-1 ring-teal-400/30'
                : 'bg-white/[0.04] text-slate-500'
            }`}
          >
            {d}
          </span>
        ))}
      </div>
    );
  }

  return null;
}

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
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="flex flex-col justify-between gap-6 lg:flex-row lg:items-end">
          <div className="max-w-3xl">
            <div className="inline-flex items-center gap-2 rounded-full border border-indigo-400/30 bg-indigo-500/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-indigo-300">
              <Sparkles className="h-3.5 w-3.5" aria-hidden="true" />
              <span>{content.kicker}</span>
            </div>
            <h2
              id="features-heading"
              className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
            >
              {content.heading}
            </h2>
            <p className="mt-4 text-base leading-relaxed text-slate-300 sm:text-lg">
              {content.description}
            </p>
          </div>

          {/* Interactive Category Filter */}
          <div
            role="group"
            aria-label="Filter capabilities"
            className="flex flex-wrap gap-1.5 self-start rounded-2xl border border-white/10 bg-[#0B1022] p-1.5 lg:self-auto"
          >
            {content.filters.map((tab) => {
              const active = filter === tab.id;
              return (
                <button
                  key={tab.id}
                  type="button"
                  aria-pressed={active}
                  onClick={() => setFilter(tab.id)}
                  className={`rounded-xl px-4 py-2 text-xs font-bold transition-all ${
                    active
                      ? 'bg-gradient-to-r from-indigo-500 to-indigo-600 text-white shadow-md shadow-indigo-500/30'
                      : 'text-slate-400 hover:bg-white/[0.06] hover:text-white'
                  }`}
                >
                  {tab.label}
                </button>
              );
            })}
          </div>
        </div>

        {/* Asymmetric 6-Column Visual Bento Grid */}
        <div className="mt-12 grid gap-5 md:grid-cols-6">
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
                ? 'bg-teal-500/15 text-teal-300 ring-1 ring-teal-400/30'
                : item.accent === 'amber'
                  ? 'bg-amber-500/15 text-amber-300 ring-1 ring-amber-400/30'
                  : 'bg-indigo-500/15 text-indigo-300 ring-1 ring-indigo-400/30';

            return (
              <article
                key={item.id}
                className={`${spanClass} glass-surface glass-surface-hover flex flex-col justify-between rounded-3xl p-7`}
              >
                <div>
                  <div className="flex items-center justify-between gap-3">
                    <span
                      className={`inline-flex h-12 w-12 items-center justify-center rounded-2xl ${iconTheme}`}
                    >
                      <Icon className="h-5 w-5" aria-hidden="true" />
                    </span>
                    <span className="rounded-full border border-white/10 bg-white/[0.04] px-3 py-1 font-mono text-xs font-semibold text-slate-300">
                      {item.tag}
                    </span>
                  </div>

                  <h3 className="mt-5 text-xl font-extrabold tracking-tight text-white">
                    {item.title}
                  </h3>
                  <p className="mt-2.5 text-[15px] leading-relaxed text-slate-300">
                    {item.description}
                  </p>

                  {renderVisualWidget(item.id)}
                </div>

                <div className="mt-6 border-t border-white/[0.08] pt-4 font-mono text-xs font-medium text-slate-400">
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
