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
      className="border-y border-[#E4E8F4] bg-[#F6F8FC] py-20 sm:py-24"
    >
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full bg-white px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#B54708] ring-1 ring-[#F4DEC2]">
            <Compass className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="problem-heading"
            className="mt-4 text-2xl font-extrabold tracking-tight text-[#141827] sm:text-4xl"
          >
            {content.heading}
          </h2>
          <p className="mt-3 text-base leading-relaxed text-[#525A72]">
            {content.description}
          </p>
        </div>

        {/* 3 Urgency Context Cards */}
        <div className="mt-10 grid gap-5 md:grid-cols-3">
          {content.contextCards.map((card) => (
            <article
              key={card.title}
              className="shadow-card-subtle rounded-2xl border border-[#E3E7F3] bg-white p-6"
            >
              <span className="inline-block rounded-lg bg-[#FFF4E5] px-2.5 py-1 font-mono text-[11px] font-bold text-[#B54708]">
                {card.stat}
              </span>
              <h3 className="mt-3.5 text-base font-extrabold text-[#161B2F]">
                {card.title}
              </h3>
              <p className="mt-2 text-xs leading-relaxed text-[#565F78]">
                {card.body}
              </p>
            </article>
          ))}
        </div>

        {/* Comparative Evaluation Matrix for Judging Panel */}
        <div className="mt-12 overflow-hidden rounded-3xl border border-[#DCE1F2] bg-white shadow-sm">
          <div className="border-b border-[#E7EAF5] bg-[#FAFBFD] px-6 py-4">
            <h3 className="text-sm font-extrabold uppercase tracking-wider text-[#2C334E]">
              {content.matrixTitle}
            </h3>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full min-w-[760px] border-collapse text-left text-xs">
              <thead>
                <tr className="border-b border-[#E7EAF5] bg-[#F7F9FE] text-[11.5px] font-extrabold text-[#47506A]">
                  <th scope="col" className="w-1/4 px-6 py-4">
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
                    className="w-1/4 bg-[#F1F2FF] px-6 py-4 text-[#3839B4]"
                  >
                    {content.matrixHeaders.edufocus}
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#ECEFF8]">
                {content.rows.map((row) => (
                  <tr key={row.criterion} className="align-top">
                    <th
                      scope="row"
                      className="px-6 py-4 font-bold leading-relaxed text-[#181E34]"
                    >
                      {row.criterion}
                    </th>
                    <td className="px-5 py-4 leading-relaxed text-[#5A637C]">
                      <span className="flex items-start gap-2">
                        <MinusCircle
                          className="mt-0.5 h-4 w-4 shrink-0 text-[#98A1B8]"
                          aria-hidden="true"
                        />
                        <span>{row.manual}</span>
                      </span>
                    </td>
                    <td className="px-5 py-4 leading-relaxed text-[#5A637C]">
                      <span className="flex items-start gap-2">
                        <AlertTriangle
                          className="mt-0.5 h-4 w-4 shrink-0 text-[#D97706]"
                          aria-hidden="true"
                        />
                        <span>{row.spyware}</span>
                      </span>
                    </td>
                    <td className="bg-[#F8F8FF] px-6 py-4 font-semibold leading-relaxed text-[#25285E]">
                      <span className="flex items-start gap-2">
                        <CheckCircle2
                          className="mt-0.5 h-4 w-4 shrink-0 text-[#0EA5A4]"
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
