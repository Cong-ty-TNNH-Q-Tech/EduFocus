import { CheckCircle2, Route } from 'lucide-react';
import type { LandingLocaleContent } from '../data/landingContent';

interface WorkflowSectionProps {
  readonly content: LandingLocaleContent['workflow'];
}

export function WorkflowSection({ content }: WorkflowSectionProps) {
  return (
    <section
      id="cach-hoat-dong"
      aria-labelledby="workflow-heading"
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full border border-teal-400/30 bg-teal-500/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-teal-300">
            <Route className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="workflow-heading"
            className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
          >
            {content.heading}
          </h2>
          <p className="mt-4 text-base leading-relaxed text-slate-300 sm:text-lg">
            {content.description}
          </p>
        </div>

        <ol className="mt-12 grid gap-5 lg:grid-cols-5">
          {content.steps.map((step) => (
            <li
              key={step.step}
              className="glass-surface glass-surface-hover flex flex-col justify-between rounded-3xl p-6"
            >
              <div>
                <div className="flex items-center justify-between gap-2">
                  <span className="inline-flex h-11 w-11 items-center justify-center rounded-2xl bg-gradient-to-br from-indigo-500 to-teal-500 font-mono text-sm font-extrabold text-white shadow-lg shadow-indigo-500/25">
                    {step.step}
                  </span>
                  <span className="rounded-full border border-white/10 bg-white/[0.04] px-2.5 py-1 text-[11px] font-semibold text-slate-300">
                    {step.actor}
                  </span>
                </div>

                <h3 className="mt-5 text-lg font-extrabold text-white">
                  {step.title}
                </h3>
                <p className="mt-2.5 text-sm leading-relaxed text-slate-300">
                  {step.description}
                </p>
              </div>

              <div className="mt-6 rounded-2xl border border-white/[0.07] bg-[#070B18] p-3.5 text-xs leading-relaxed text-slate-300">
                <CheckCircle2
                  className="mr-1.5 inline h-3.5 w-3.5 text-teal-300"
                  aria-hidden="true"
                />
                <span>{step.technicalNote}</span>
              </div>
            </li>
          ))}
        </ol>
      </div>
    </section>
  );
}
