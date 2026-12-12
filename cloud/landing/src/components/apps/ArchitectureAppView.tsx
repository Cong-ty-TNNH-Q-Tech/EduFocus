import { useState } from 'react';
import { CheckCircle2, Cpu, GitCompareArrows, Layers, Workflow } from 'lucide-react';
import type { MacLocaleData } from '../../data/macDesktopData';

export interface ArchitectureAppViewProps {
  readonly content: MacLocaleData['architectureApp'];
}

export function ArchitectureAppView({ content }: ArchitectureAppViewProps) {
  const [selectedId, setSelectedId] = useState<string>(content.subsystems[0]?.id ?? 'os-service');
  const activeSub =
    content.subsystems.find((s) => s.id === selectedId) ?? content.subsystems[0];

  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-violet-300">
          <Layers className="h-4 w-4" />
          <span>{content.headerKicker}</span>
        </p>
        <h1 className="mt-2 text-balance text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mt-2 max-w-4xl text-sm leading-relaxed text-slate-300">
          {content.headerDesc}
        </p>
      </div>

      {/* Interactive 4-Subsystem Blueprint Explorer */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/60 p-5">
        <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 xl:grid-cols-4">
          {content.subsystems.map((sub) => {
            const active = sub.id === activeSub.id;
            return (
              <button
                key={sub.id}
                type="button"
                onClick={() => setSelectedId(sub.id)}
                aria-pressed={active}
                className={`rounded-xl border p-3.5 text-left transition ${
                  active
                    ? 'border-violet-400/50 bg-violet-500/25 text-white shadow-lg'
                    : 'border-white/10 bg-slate-900/70 text-slate-300 hover:border-white/25 hover:bg-white/10'
                }`}
              >
                <span className="font-mono text-[10px] font-bold text-cyan-300">{sub.code}</span>
                <p className="mt-1 text-xs font-bold text-white sm:text-sm">{sub.title}</p>
              </button>
            );
          })}
        </div>

        {/* Active Subsystem Inspector */}
        {activeSub ? (
          <div className="mt-4 rounded-xl border border-white/10 bg-slate-900/80 p-4 sm:p-5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <span className="font-mono text-xs font-bold text-violet-300">
                  {activeSub.code}
                </span>
                <h2 className="mt-0.5 text-lg font-extrabold text-white">{activeSub.title}</h2>
              </div>
              <span className="inline-flex items-center gap-1.5 rounded-lg border border-cyan-400/30 bg-cyan-500/10 px-3 py-1 font-mono text-[11px] font-semibold text-cyan-200">
                <Cpu className="h-3.5 w-3.5" />
                <span>{activeSub.techLine}</span>
              </span>
            </div>

            <p className="mt-2.5 text-xs leading-relaxed text-slate-200 sm:text-sm">
              {activeSub.overview}
            </p>

            <div className="mt-4 grid grid-cols-1 gap-2.5 sm:grid-cols-2">
              {activeSub.specs.map((spec) => (
                <div
                  key={spec.label}
                  className="rounded-xl border border-white/10 bg-slate-950/65 p-3"
                >
                  <p className="font-mono text-[10px] font-bold uppercase tracking-wider text-slate-400">
                    {spec.label}
                  </p>
                  <p className="mt-1 text-xs font-semibold text-white">{spec.value}</p>
                </div>
              ))}
            </div>

            <div className="mt-4 space-y-1.5 border-t border-white/10 pt-3.5">
              {activeSub.guarantees.map((g) => (
                <p key={g} className="flex items-start gap-2 text-xs text-emerald-200">
                  <CheckCircle2 className="mt-0.5 h-3.5 w-3.5 shrink-0 text-emerald-300" />
                  <span>{g}</span>
                </p>
              ))}
            </div>
          </div>
        ) : null}
      </div>

      {/* Comparative Scientific Novelty Matrix */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/60 p-5">
        <h2 className="inline-flex items-center gap-2 text-base font-bold text-white sm:text-lg">
          <GitCompareArrows className="h-5 w-5 text-cyan-300" />
          <span>{content.comparisonTitle}</span>
        </h2>

        <div className="macos-scroll mt-3.5 overflow-x-auto">
          <table className="w-full min-w-[640px] border-collapse text-left text-xs">
            <thead>
              <tr className="border-b border-white/15 text-[11px] uppercase tracking-wider text-slate-300">
                <th className="py-2.5 pr-3 font-bold">{content.comparisonCols[0]}</th>
                <th className="px-3 py-2.5 font-semibold text-slate-400">
                  {content.comparisonCols[1]}
                </th>
                <th className="px-3 py-2.5 font-semibold text-slate-400">
                  {content.comparisonCols[2]}
                </th>
                <th className="rounded-t-xl bg-indigo-500/20 px-3.5 py-2.5 font-bold text-cyan-200">
                  {content.comparisonCols[3]}
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-white/10">
              {content.comparisonRows.map((row) => (
                <tr key={row[0]}>
                  <td className="py-3 pr-3 font-semibold text-white">{row[0]}</td>
                  <td className="px-3 py-3 text-slate-400">{row[1]}</td>
                  <td className="px-3 py-3 text-slate-400">{row[2]}</td>
                  <td className="bg-indigo-500/12 px-3.5 py-3 font-semibold text-emerald-200">
                    {row[3]}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {/* 5-Step Consensus Workflow */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/60 p-5">
        <h2 className="inline-flex items-center gap-2 text-base font-bold text-white sm:text-lg">
          <Workflow className="h-5 w-5 text-teal-300" />
          <span>{content.workflowTitle}</span>
        </h2>

        <div className="mt-4 grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-5">
          {content.workflowSteps.map((step) => (
            <div
              key={step.num}
              className="rounded-xl border border-white/10 bg-slate-900/75 p-3.5"
            >
              <span className="font-mono text-xs font-extrabold text-cyan-300">{step.num}</span>
              <h3 className="mt-1 text-xs font-bold text-white sm:text-sm">{step.title}</h3>
              <p className="mt-1 text-xs leading-relaxed text-slate-300">{step.desc}</p>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
