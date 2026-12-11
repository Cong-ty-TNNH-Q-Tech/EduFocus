import { useState } from 'react';
import { ChevronDown, HelpCircle } from 'lucide-react';
import type { LandingLocaleContent } from '../data/landingContent';

interface FaqSectionProps {
  readonly content: LandingLocaleContent['faq'];
}

export function FaqSection({ content }: FaqSectionProps) {
  const [openIndex, setOpenIndex] = useState<number | null>(0);

  return (
    <section
      id="faq"
      aria-labelledby="faq-heading"
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-4xl px-4 sm:px-6 lg:px-8">
        <div className="text-center">
          <div className="inline-flex items-center gap-2 rounded-full border border-indigo-400/30 bg-indigo-500/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-indigo-300">
            <HelpCircle className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="faq-heading"
            className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
          >
            {content.heading}
          </h2>
          <p className="mx-auto mt-4 max-w-2xl text-base leading-relaxed text-slate-300 sm:text-lg">
            {content.description}
          </p>
        </div>

        <div className="mt-12 space-y-4">
          {content.items.map((item, idx) => {
            const isOpen = openIndex === idx;
            const panelId = `faq-panel-${idx}`;
            return (
              <div
                key={item.question}
                className={`glass-surface overflow-hidden rounded-2xl transition-colors ${
                  isOpen
                    ? 'border-indigo-400/45'
                    : 'hover:border-white/20'
                }`}
              >
                <h3>
                  <button
                    type="button"
                    aria-expanded={isOpen}
                    aria-controls={panelId}
                    onClick={() => setOpenIndex((prev) => (prev === idx ? null : idx))}
                    className="flex w-full items-center justify-between gap-4 px-6 py-5 text-left sm:px-7"
                  >
                    <div className="space-y-2">
                      <span className="inline-block rounded-lg border border-indigo-400/25 bg-indigo-500/15 px-2.5 py-0.5 font-mono text-xs font-bold text-indigo-200">
                        {item.tag}
                      </span>
                      <p className="text-base font-extrabold text-white sm:text-lg">
                        {item.question}
                      </p>
                    </div>
                    <ChevronDown
                      className={`h-5 w-5 shrink-0 text-indigo-300 transition-transform duration-200 ${
                        isOpen ? 'rotate-180' : ''
                      }`}
                      aria-hidden="true"
                    />
                  </button>
                </h3>

                {isOpen && (
                  <div
                    id={panelId}
                    className="border-t border-white/10 px-6 pb-6 pt-4 text-[15px] leading-relaxed text-slate-300 sm:px-7"
                  >
                    {item.answer}
                  </div>
                )}
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
}
