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
      className="bg-white py-20 sm:py-24"
    >
      <div className="mx-auto max-w-4xl px-4 sm:px-6 lg:px-8">
        <div className="text-center">
          <div className="inline-flex items-center gap-2 rounded-full bg-[#EEEEFF] px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#3F40B8]">
            <HelpCircle className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="faq-heading"
            className="mt-4 text-2xl font-extrabold tracking-tight text-[#141827] sm:text-4xl"
          >
            {content.heading}
          </h2>
          <p className="mx-auto mt-3 max-w-2xl text-base leading-relaxed text-[#525A72]">
            {content.description}
          </p>
        </div>

        <div className="mt-12 space-y-3.5">
          {content.items.map((item, idx) => {
            const isOpen = openIndex === idx;
            const panelId = `faq-panel-${idx}`;
            return (
              <div
                key={item.question}
                className={`overflow-hidden rounded-2xl border transition-colors ${
                  isOpen
                    ? 'border-[#C8CEFA] bg-[#FAFBFD]'
                    : 'border-[#E5E8F4] bg-white hover:border-[#D4DAF0]'
                }`}
              >
                <h3>
                  <button
                    type="button"
                    aria-expanded={isOpen}
                    aria-controls={panelId}
                    onClick={() => setOpenIndex((prev) => (prev === idx ? null : idx))}
                    className="flex w-full items-center justify-between gap-4 px-5 py-4 text-left sm:px-6 sm:py-5"
                  >
                    <div className="space-y-1.5">
                      <span className="inline-block rounded-md bg-[#EEEEFF] px-2.5 py-0.5 font-mono text-[10.5px] font-bold text-[#3F40B8]">
                        {item.tag}
                      </span>
                      <p className="text-sm font-extrabold text-[#161B2E] sm:text-base">
                        {item.question}
                      </p>
                    </div>
                    <ChevronDown
                      className={`h-5 w-5 shrink-0 text-[#5B5CE2] transition-transform duration-200 ${
                        isOpen ? 'rotate-180' : ''
                      }`}
                      aria-hidden="true"
                    />
                  </button>
                </h3>

                {isOpen && (
                  <div
                    id={panelId}
                    className="border-t border-[#EAEDF7] px-5 pb-5 pt-4 text-sm leading-relaxed text-[#4C556F] sm:px-6"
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
