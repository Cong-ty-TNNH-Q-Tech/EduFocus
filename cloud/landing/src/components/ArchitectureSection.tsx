import { useState } from 'react';
import { CheckCircle2, Cpu, Eye, Layers, Lock, Radio } from 'lucide-react';
import type { LandingLocaleContent } from '../data/landingContent';

interface ArchitectureSectionProps {
  readonly content: LandingLocaleContent['architecture'];
}

export function ArchitectureSection({ content }: ArchitectureSectionProps) {
  const [selectedIndex, setSelectedIndex] = useState(0);
  const activeLayer = content.layers[selectedIndex] ?? content.layers[0];
  const layerIcons = [Cpu, Eye, Lock, Radio] as const;

  return (
    <section
      id="kien-truc"
      aria-labelledby="architecture-heading"
      className="bg-obsidian-mesh relative overflow-hidden py-20 text-white sm:py-24"
    >
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full border border-white/15 bg-white/8 px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#7EEAE0]">
            <Layers className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="architecture-heading"
            className="mt-4 text-2xl font-extrabold tracking-tight text-white sm:text-4xl"
          >
            {content.heading}
          </h2>
          <p className="mt-3 text-base leading-relaxed text-white/75">
            {content.description}
          </p>
        </div>

        <div className="mt-12 grid gap-6 lg:grid-cols-12">
          {/* Left Layer Selector */}
          <div
            role="tablist"
            aria-label="System Architecture Subsystems"
            className="flex flex-col gap-3 lg:col-span-5"
          >
            {content.layers.map((layer, index) => {
              const selected = index === selectedIndex;
              const Icon = layerIcons[index] ?? Cpu;
              return (
                <button
                  key={layer.id}
                  type="button"
                  role="tab"
                  aria-selected={selected}
                  onClick={() => setSelectedIndex(index)}
                  className={`group rounded-2xl border p-4 text-left transition-all sm:p-5 ${
                    selected
                      ? 'border-[#7C83FF]/60 bg-gradient-to-r from-[#232A54] to-[#1A3548] shadow-lg shadow-black/25'
                      : 'border-white/10 bg-white/[0.04] hover:border-white/25 hover:bg-white/[0.07]'
                  }`}
                >
                  <div className="flex items-start gap-3.5">
                    <span
                      className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${
                        selected
                          ? 'bg-[#5B5CE2] text-white'
                          : 'bg-white/10 text-white/75 group-hover:text-white'
                      }`}
                    >
                      <Icon className="h-5 w-5" aria-hidden="true" />
                    </span>
                    <div className="min-w-0 flex-1">
                      <span className="font-mono text-[10.5px] font-bold tracking-wider text-[#7EEAE0]">
                        {layer.code}
                      </span>
                      <h3 className="mt-0.5 text-sm font-extrabold text-white sm:text-[15px]">
                        {layer.title}
                      </h3>
                      <p className="mt-1 line-clamp-2 text-xs text-white/65">
                        {layer.subtitle}
                      </p>
                    </div>
                  </div>
                </button>
              );
            })}
          </div>

          {/* Right Detailed Technical Blueprint Panel */}
          {activeLayer && (
            <div
              role="tabpanel"
              className="flex flex-col justify-between rounded-3xl border border-white/14 bg-white/[0.06] p-6 backdrop-blur-md sm:p-8 lg:col-span-7"
            >
              <div>
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="rounded-full bg-[#5B5CE2]/30 px-3 py-1 font-mono text-xs font-bold text-[#C7D2FE]">
                    {activeLayer.code}
                  </span>
                </div>

                <h3 className="mt-4 text-xl font-extrabold text-white sm:text-2xl">
                  {activeLayer.title}
                </h3>
                <p className="mt-1 font-mono text-xs font-medium text-[#7EEAE0]">
                  {activeLayer.subtitle}
                </p>

                <p className="mt-4 text-sm leading-relaxed text-white/82">
                  {activeLayer.description}
                </p>

                {/* Technical Specs Grid */}
                <dl className="mt-6 grid gap-3 sm:grid-cols-2">
                  {activeLayer.specs.map((spec) => (
                    <div
                      key={spec.label}
                      className="rounded-2xl border border-white/10 bg-[#0A0E1D]/70 p-3.5"
                    >
                      <dt className="font-mono text-[10.5px] font-semibold uppercase tracking-wider text-white/55">
                        {spec.label}
                      </dt>
                      <dd className="mt-1 text-xs font-bold leading-snug text-white">
                        {spec.value}
                      </dd>
                    </div>
                  ))}
                </dl>
              </div>

              {/* Engineering Highlights */}
              <div className="mt-6 space-y-2.5 border-t border-white/12 pt-5">
                {activeLayer.highlights.map((hl) => (
                  <p
                    key={hl}
                    className="flex items-start gap-2.5 text-xs leading-relaxed text-white/85"
                  >
                    <CheckCircle2
                      className="mt-0.5 h-4 w-4 shrink-0 text-[#5EEAD4]"
                      aria-hidden="true"
                    />
                    <span>{hl}</span>
                  </p>
                ))}
              </div>
            </div>
          )}
        </div>
      </div>
    </section>
  );
}
