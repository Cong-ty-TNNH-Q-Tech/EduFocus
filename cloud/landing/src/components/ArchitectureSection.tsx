import { useState } from 'react';
import { ArrowRight, CheckCircle2, Cpu, Eye, Layers, Lock, Radio } from 'lucide-react';
import type { LandingLocaleContent, Locale } from '../data/landingContent';

interface ArchitectureSectionProps {
  readonly locale: Locale;
  readonly content: LandingLocaleContent['architecture'];
}

export function ArchitectureSection({ locale, content }: ArchitectureSectionProps) {
  const [selectedIndex, setSelectedIndex] = useState(0);
  const activeLayer = content.layers[selectedIndex] ?? content.layers[0];
  const layerIcons = [Cpu, Eye, Lock, Radio] as const;

  const topologyNodes =
    locale === 'vi'
      ? [
          { tag: '01 · OS Core', name: 'EduFocusProtection Service' },
          { tag: '02 · Edge AI', name: 'In-RAM ONNX Vision (0B Disk)' },
          { tag: '03 · Crypto Vault', name: 'SQLCipher AES-256 + DPAPI' },
          { tag: '04 · Optional Sync', name: 'WSS Stream & MAUI Android' },
        ]
      : [
          { tag: '01 · OS Core', name: 'EduFocusProtection Service' },
          { tag: '02 · Edge AI', name: 'In-RAM ONNX Vision (0B Disk)' },
          { tag: '03 · Crypto Vault', name: 'SQLCipher AES-256 + DPAPI' },
          { tag: '04 · Optional Sync', name: 'WSS Stream & MAUI Android' },
        ];

  return (
    <section
      id="kien-truc"
      aria-labelledby="architecture-heading"
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full border border-teal-400/30 bg-teal-500/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-teal-300">
            <Layers className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="architecture-heading"
            className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
          >
            {content.heading}
          </h2>
          <p className="mt-4 text-base leading-relaxed text-slate-300 sm:text-lg">
            {content.description}
          </p>
        </div>

        {/* Visual Data-Flow Topology Pipeline */}
        <div
          aria-hidden="true"
          className="mt-10 hidden items-center justify-between gap-2 rounded-2xl border border-white/[0.08] bg-[#080C1B] px-5 py-3.5 lg:flex"
        >
          {topologyNodes.map((node, idx) => {
            const active = idx === selectedIndex;
            return (
              <div key={node.tag} className="flex flex-1 items-center gap-2">
                <div
                  className={`flex-1 rounded-xl border px-3.5 py-2 transition-all ${
                    active
                      ? 'border-teal-400/50 bg-teal-500/12 text-white shadow-[0_0_20px_-6px_rgba(45,212,191,0.45)]'
                      : 'border-white/[0.06] bg-white/[0.02] text-slate-400'
                  }`}
                >
                  <p className="font-mono text-[10.5px] font-bold text-teal-300">
                    {node.tag}
                  </p>
                  <p className="mt-0.5 truncate text-xs font-bold">{node.name}</p>
                </div>
                {idx < topologyNodes.length - 1 && (
                  <span className="font-mono text-sm font-bold text-indigo-400/70">
                    ⇄
                  </span>
                )}
              </div>
            );
          })}
        </div>

        {/* Interactive 4-Node Horizontal Architecture Selector */}
        <div
          role="tablist"
          aria-label="System Architecture Subsystems"
          className="mt-6 grid gap-3 sm:grid-cols-2 lg:grid-cols-4"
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
                className={`group relative flex flex-col justify-between rounded-2xl border p-5 text-left transition-all ${
                  selected
                    ? 'border-indigo-400/60 bg-gradient-to-br from-indigo-500/22 via-[#151D3D] to-teal-500/18 shadow-[0_0_40px_-10px_rgba(99,102,241,0.45)]'
                    : 'border-white/[0.08] bg-[#0B1022]/85 hover:border-white/25 hover:bg-[#111833]'
                }`}
              >
                <div>
                  <div className="flex items-center justify-between gap-2">
                    <span
                      className={`flex h-11 w-11 items-center justify-center rounded-xl transition-colors ${
                        selected
                          ? 'bg-indigo-500 text-white shadow-md shadow-indigo-500/35'
                          : 'bg-white/[0.06] text-slate-300 group-hover:text-white'
                      }`}
                    >
                      <Icon className="h-5 w-5" aria-hidden="true" />
                    </span>
                    <span className="font-mono text-xs font-bold text-teal-300">
                      {layer.code}
                    </span>
                  </div>

                  <h3 className="mt-4 text-base font-extrabold leading-snug text-white">
                    {layer.title}
                  </h3>
                </div>

                <div className="mt-4 flex items-center gap-1.5 font-mono text-xs font-semibold text-indigo-300">
                  <span>
                    {locale === 'vi' ? 'Xem bản thiết kế' : 'Inspect Blueprint'}
                  </span>
                  <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
                </div>
              </button>
            );
          })}
        </div>

        {/* Active Subsystem Schematic Blueprint */}
        {activeLayer && (
          <div
            role="tabpanel"
            className="stage-frame bg-dot-matrix mt-6 rounded-3xl p-7 sm:p-10"
          >
            <div className="grid gap-8 lg:grid-cols-12">
              <div className="lg:col-span-6">
                <span className="inline-block rounded-full border border-indigo-400/30 bg-indigo-500/15 px-3.5 py-1 font-mono text-xs font-bold text-indigo-200">
                  {activeLayer.code}
                </span>
                <h3 className="mt-4 text-2xl font-extrabold text-white sm:text-3xl">
                  {activeLayer.title}
                </h3>
                <p className="mt-2 font-mono text-xs font-semibold text-teal-300">
                  {activeLayer.subtitle}
                </p>
                <p className="mt-5 text-base leading-relaxed text-slate-200">
                  {activeLayer.description}
                </p>

                <div className="mt-6 space-y-3 border-t border-white/10 pt-5">
                  {activeLayer.highlights.map((hl) => (
                    <p
                      key={hl}
                      className="flex items-start gap-3 text-sm leading-relaxed text-slate-200"
                    >
                      <CheckCircle2
                        className="mt-0.5 h-4 w-4 shrink-0 text-teal-300"
                        aria-hidden="true"
                      />
                      <span>{hl}</span>
                    </p>
                  ))}
                </div>
              </div>

              <dl className="grid gap-4 self-center sm:grid-cols-2 lg:col-span-6">
                {activeLayer.specs.map((spec) => (
                  <div
                    key={spec.label}
                    className="rounded-2xl border border-white/10 bg-[#070B18]/90 p-5"
                  >
                    <dt className="font-mono text-xs font-semibold uppercase tracking-wider text-slate-400">
                      {spec.label}
                    </dt>
                    <dd className="mt-2 text-sm font-bold leading-relaxed text-white">
                      {spec.value}
                    </dd>
                  </div>
                ))}
              </dl>
            </div>
          </div>
        )}
      </div>
    </section>
  );
}
