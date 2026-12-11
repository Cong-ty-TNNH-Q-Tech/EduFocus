import { AlertTriangle, CheckCircle2, Compass, MinusCircle } from 'lucide-react';
import type { LandingLocaleContent } from '../data/landingContent';

interface ProblemMatrixSectionProps {
  readonly content: LandingLocaleContent['problem'];
}

export function ProblemMatrixSection({ content }: ProblemMatrixSectionProps) {
  return (
    <section
      id="van-de"
      aria-labelledby="problem-heading"
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full border border-amber-400/30 bg-amber-400/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-amber-200">
            <Compass className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="problem-heading"
            className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
          >
            {content.heading}
          </h2>
          <p className="mt-4 text-base leading-relaxed text-slate-300 sm:text-lg">
            {content.description}
          </p>
        </div>

        {/* 3 Context Challenge Cards */}
        <div className="mt-12 grid gap-6 md:grid-cols-3">
          {content.contextCards.map((card) => (
            <article
              key={card.title}
              className="glass-surface glass-surface-hover rounded-3xl p-7"
            >
              <span className="inline-block rounded-lg border border-amber-400/25 bg-amber-500/12 px-3 py-1 font-mono text-xs font-bold text-amber-300">
                {card.stat}
              </span>
              <h3 className="mt-4 text-xl font-extrabold text-white">
                {card.title}
              </h3>
              <p className="mt-2.5 text-sm leading-relaxed text-slate-300">
                {card.body}
              </p>
            </article>
          ))}
        </div>

        {/* High-Contrast Comparative Evaluation Matrix */}
        <div className="glass-surface mt-12 overflow-hidden rounded-3xl">
          <div className="border-b border-white/10 bg-white/[0.03] px-7 py-5">
            <h3 className="text-sm font-extrabold uppercase tracking-wider text-indigo-200">
              {content.matrixTitle}
            </h3>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full min-w-[780px] border-collapse text-left text-sm">
              <thead>
                <tr className="border-b border-white/10 bg-[#080C1B] text-xs font-extrabold uppercase tracking-wider text-slate-400">
                  <th scope="col" className="w-1/4 px-7 py-4">
                    {content.matrixHeaders.criterion}
                  </th>
                  <th scope="col" className="w-1/4 px-5 py-4">
                    {content.matrixHeaders.manual}
                  </th>
                  <th scope="col" className="w-1/4 px-5 py-4">
                    {content.matrixHeaders.spyware}
                  </th>
                  <th
                    scope="col"
                    className="w-1/4 bg-indigo-500/15 px-7 py-4 text-teal-200"
                  >
                    {content.matrixHeaders.edufocus}
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-white/[0.07]">
                {content.rows.map((row) => (
                  <tr key={row.criterion} className="align-top">
                    <th
                      scope="row"
                      className="px-7 py-5 font-bold leading-relaxed text-white"
                    >
                      {row.criterion}
                    </th>
                    <td className="px-5 py-5 leading-relaxed text-slate-400">
                      <span className="flex items-start gap-2.5">
                        <MinusCircle
                          className="mt-0.5 h-4 w-4 shrink-0 text-slate-500"
                          aria-hidden="true"
                        />
                        <span>{row.manual}</span>
                      </span>
                    </td>
                    <td className="px-5 py-5 leading-relaxed text-slate-300">
                      <span className="flex items-start gap-2.5">
                        <AlertTriangle
                          className="mt-0.5 h-4 w-4 shrink-0 text-amber-400"
                          aria-hidden="true"
                        />
                        <span>{row.spyware}</span>
                      </span>
                    </td>
                    <td className="bg-indigo-500/[0.08] px-7 py-5 font-semibold leading-relaxed text-white">
                      <span className="flex items-start gap-2.5">
                        <CheckCircle2
                          className="mt-0.5 h-4 w-4 shrink-0 text-teal-300"
                          aria-hidden="true"
                        />
                        <span>{row.edufocus}</span>
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </section>
  );
}
