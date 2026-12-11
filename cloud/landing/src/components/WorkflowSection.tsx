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
      className="border-t border-[#E4E8F4] bg-[#F6F8FC] py-20 sm:py-24"
    >
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full bg-[#E6FAF8] px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#0F766E]">
            <Route className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="workflow-heading"
            className="mt-4 text-2xl font-extrabold tracking-tight text-[#141827] sm:text-4xl"
          >
            {content.heading}
          </h2>
          <p className="mt-3 text-base leading-relaxed text-[#525A72]">
            {content.description}
          </p>
        </div>

        <ol className="mt-12 grid gap-5 lg:grid-cols-5">
          {content.steps.map((step) => (
            <li
              key={step.step}
              className="shadow-card-subtle flex flex-col justify-between rounded-3xl border border-[#E2E6F3] bg-white p-5 sm:p-6"
            >
              <div>
                <div className="flex items-center justify-between gap-2">
                  <span className="inline-flex h-10 w-10 items-center justify-center rounded-2xl bg-gradient-to-br from-[#4F46E5] to-[#0EA5A4] font-mono text-sm font-extrabold text-white shadow-sm">
                    {step.step}
                  </span>
                  <span className="rounded-full bg-[#F2F4FB] px-2.5 py-1 text-[10.5px] font-bold text-[#525A73]">
                    {step.actor}
                  </span>
                </div>

                <h3 className="mt-4 text-base font-extrabold text-[#161B2E]">
                  {step.title}
                </h3>
                <p className="mt-2 text-xs leading-relaxed text-[#535C75]">
                  {step.description}
                </p>
              </div>

              <div className="mt-5 rounded-xl border border-[#E8ECF7] bg-[#F8FAFE] p-3 text-[11px] leading-relaxed text-[#414963]">
                <CheckCircle2
                  className="mr-1.5 inline h-3.5 w-3.5 text-[#0EA5A4]"
                  aria-hidden="true"
                />
                <span className="font-medium">{step.technicalNote}</span>
              </div>
            </li>
          ))}
        </ol>
      </div>
    </section>
  );
}
