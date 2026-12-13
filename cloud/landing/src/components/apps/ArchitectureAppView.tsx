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
      <div className="mac-card rounded-3xl p-5 sm:p-6">
        <span className="mac-pill-violet inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
          <Layers className="h-3.5 w-3.5 shrink-0" />
          <span>{content.headerKicker}</span>
        </span>
        <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold tracking-tight sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mac-text-secondary mt-2 max-w-4xl text-sm leading-relaxed">
          {content.headerDesc}
        </p>
      </div>

      {/* Interactive 4-Subsystem Blueprint Explorer */}
      <div className="mac-card rounded-3xl p-5">
        <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 xl:grid-cols-4">
          {content.subsystems.map((sub) => {
            const active = sub.id === activeSub.id;
            return (
              <button
                key={sub.id}
                type="button"
                onClick={() => setSelectedId(sub.id)}
                aria-pressed={active}
                className={`rounded-2xl p-3.5 text-left transition ${
                  active
                    ? 'mac-indigo-card ring-2 ring-indigo-500/45'
                    : 'mac-card-soft hover:border-indigo-500/35'
                }`}
              >
                <span className="mac-accent-indigo font-mono text-[10px] font-bold">
                  {sub.code}
                </span>
                <p className="mac-text-primary mt-1 text-xs font-bold sm:text-sm">{sub.title}</p>
              </button>
            );
          })}
        </div>

        {/* Active Subsystem Inspector */}
        {activeSub ? (
          <div className="mac-card-soft mt-4 rounded-2xl p-4 sm:p-5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <span className="mac-accent-violet font-mono text-xs font-bold">
                  {activeSub.code}
                </span>
                <h2 className="mac-text-primary mt-0.5 text-lg font-extrabold">
                  {activeSub.title}
                </h2>
              </div>
              <span className="mac-pill-cyan inline-flex items-center gap-1.5 rounded-lg px-3 py-1 font-mono text-[11px] font-semibold">
                <Cpu className="h-3.5 w-3.5 shrink-0" />
                <span>{activeSub.techLine}</span>
              </span>
            </div>

            <p className="mac-text-secondary mt-2.5 text-xs leading-relaxed sm:text-sm">
              {activeSub.overview}
            </p>

            <div className="mt-4 grid grid-cols-1 gap-2.5 sm:grid-cols-2">
              {activeSub.specs.map((spec) => (
                <div key={spec.label} className="mac-card rounded-2xl p-3.5">
                  <p className="mac-text-muted font-mono text-[10px] font-bold uppercase tracking-wider">
                    {spec.label}
                  </p>
                  <p className="mac-text-primary mt-1 text-xs font-semibold">{spec.value}</p>
                </div>
              ))}
            </div>

            <div className="mac-divider mt-4 space-y-1.5 border-t pt-3.5">
              {activeSub.guarantees.map((g) => (
                <p
                  key={g}
                  className="mac-accent-emerald flex items-start gap-2 text-xs font-medium"
                >
                  <CheckCircle2 className="mt-0.5 h-3.5 w-3.5 shrink-0" />
                  <span>{g}</span>
                </p>
              ))}
            </div>
          </div>
        ) : null}
      </div>

      {/* Comparative Scientific Novelty Matrix */}
      <div className="mac-card rounded-3xl p-5">
        <h2 className="mac-text-primary inline-flex items-center gap-2 text-base font-bold sm:text-lg">
          <GitCompareArrows className="mac-accent-blue h-5 w-5 shrink-0" />
          <span>{content.comparisonTitle}</span>
        </h2>

        {/* Mobile Stacked Comparison Cards (< 768px — zero horizontal scroll) */}
        <div className="mt-3.5 space-y-2.5 md:hidden">
          {content.comparisonRows.map((row) => (
            <div key={`mobile-cmp-${row[0]}`} className="mac-card-soft rounded-2xl p-3.5 text-xs">
              <p className="mac-text-primary text-sm font-extrabold">{row[0]}</p>
              <div className="mt-2 space-y-1.5">
                <div className="flex items-start justify-between gap-3">
                  <span className="mac-text-muted shrink-0 font-semibold">
                    {content.comparisonCols[1]}:
                  </span>
                  <span className="mac-text-secondary text-right">{row[1]}</span>
                </div>
                <div className="flex items-start justify-between gap-3">
                  <span className="mac-text-muted shrink-0 font-semibold">
                    {content.comparisonCols[2]}:
                  </span>
                  <span className="mac-text-secondary text-right">{row[2]}</span>
                </div>
                <div className="mac-indigo-card mt-1.5 rounded-xl px-3 py-2">
                  <span className="mac-accent-indigo block font-mono text-[10px] font-bold uppercase">
                    {content.comparisonCols[3]}
                  </span>
                  <span className="mac-accent-emerald mt-0.5 block font-semibold">{row[3]}</span>
                </div>
              </div>
            </div>
          ))}
        </div>

        {/* Desktop & Tablet Full Matrix Table (>= 768px) */}
        <div className="macos-scroll mt-3.5 hidden overflow-x-auto md:block">
          <table className="w-full min-w-[640px] border-collapse text-left text-xs">
            <thead>
              <tr className="mac-divider border-b text-[11px] uppercase tracking-wider">
                <th className="mac-text-primary py-2.5 pr-3 font-bold">
                  {content.comparisonCols[0]}
                </th>
                <th className="mac-text-muted px-3 py-2.5 font-semibold">
                  {content.comparisonCols[1]}
                </th>
                <th className="mac-text-muted px-3 py-2.5 font-semibold">
                  {content.comparisonCols[2]}
                </th>
                <th className="mac-accent-indigo rounded-t-xl bg-indigo-500/12 px-3.5 py-2.5 font-bold">
                  {content.comparisonCols[3]}
                </th>
              </tr>
            </thead>
            <tbody>
              {content.comparisonRows.map((row) => (
                <tr key={row[0]} className="mac-divider border-b last:border-b-0">
                  <td className="mac-text-primary py-3 pr-3 font-semibold">{row[0]}</td>
                  <td className="mac-text-muted px-3 py-3">{row[1]}</td>
                  <td className="mac-text-muted px-3 py-3">{row[2]}</td>
                  <td className="mac-accent-emerald bg-indigo-500/8 px-3.5 py-3 font-semibold">
                    {row[3]}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {/* 5-Step Consensus Workflow */}
      <div className="mac-card rounded-3xl p-5">
        <h2 className="mac-text-primary inline-flex items-center gap-2 text-base font-bold sm:text-lg">
          <Workflow className="mac-accent-teal h-5 w-5 shrink-0" />
          <span>{content.workflowTitle}</span>
        </h2>

        <div className="mt-4 grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-5">
          {content.workflowSteps.map((step) => (
            <div key={step.num} className="mac-card-soft rounded-2xl p-3.5">
              <span className="mac-accent-blue font-mono text-xs font-extrabold">{step.num}</span>
              <h3 className="mac-text-primary mt-1 text-xs font-bold sm:text-sm">{step.title}</h3>
              <p className="mac-text-secondary mt-1 text-xs leading-relaxed">{step.desc}</p>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
