import {
  AlertCircle,
  CheckCircle2,
  ExternalLink,
  FileCheck2,
  Scale,
  ShieldCheck,
} from 'lucide-react';
import type { LandingLocaleContent } from '../data/landingContent';

interface PrivacyEthicsSectionProps {
  readonly content: LandingLocaleContent['privacy'];
}

export function PrivacyEthicsSection({ content }: PrivacyEthicsSectionProps) {
  return (
    <section
      id="quyen-rieng-tu"
      aria-labelledby="privacy-heading"
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full border border-indigo-400/30 bg-indigo-500/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-indigo-300">
            <Scale className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="privacy-heading"
            className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
          >
            {content.heading}
          </h2>
          <p className="mt-4 text-base leading-relaxed text-slate-300 sm:text-lg">
            {content.description}
          </p>
        </div>

        <div className="mt-12 grid gap-8 lg:grid-cols-2">
          {/* Privacy Commitments */}
          <div className="glass-surface rounded-3xl border-teal-400/25 p-7 sm:p-9">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-white/10 pb-5">
              <h3 className="flex items-center gap-2.5 text-xl font-extrabold text-white">
                <ShieldCheck className="h-6 w-6 text-teal-300" aria-hidden="true" />
                <span>{content.commitmentsTitle}</span>
              </h3>
              <span className="rounded-full bg-teal-500/15 px-3 py-1 font-mono text-xs font-bold text-teal-300 ring-1 ring-teal-400/30">
                {content.commitmentsBadge}
              </span>
            </div>

            <ul className="mt-6 space-y-5">
              {content.commitments.map((item) => (
                <li key={item.title} className="flex items-start gap-3.5">
                  <CheckCircle2
                    className="mt-1 h-4 w-4 shrink-0 text-teal-300"
                    aria-hidden="true"
                  />
                  <div>
                    <p className="text-base font-bold text-white">{item.title}</p>
                    <p className="mt-1 text-sm leading-relaxed text-slate-300">
                      {item.detail}
                    </p>
                  </div>
                </li>
              ))}
            </ul>
          </div>

          {/* Honest Scientific Boundaries */}
          <div className="glass-surface rounded-3xl border-amber-400/25 p-7 sm:p-9">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-white/10 pb-5">
              <h3 className="flex items-center gap-2.5 text-xl font-extrabold text-white">
                <AlertCircle className="h-6 w-6 text-amber-300" aria-hidden="true" />
                <span>{content.limitsTitle}</span>
              </h3>
              <span className="rounded-full bg-amber-500/15 px-3 py-1 font-mono text-xs font-bold text-amber-300 ring-1 ring-amber-400/30">
                {content.limitsBadge}
              </span>
            </div>

            <ul className="mt-6 space-y-5">
              {content.limits.map((item) => (
                <li key={item.title} className="flex items-start gap-3.5">
                  <AlertCircle
                    className="mt-1 h-4 w-4 shrink-0 text-amber-300"
                    aria-hidden="true"
                  />
                  <div>
                    <p className="text-base font-bold text-white">{item.title}</p>
                    <p className="mt-1 text-sm leading-relaxed text-slate-300">
                      {item.detail}
                    </p>
                  </div>
                </li>
              ))}
            </ul>
          </div>
        </div>

        {/* Public Governance Docs */}
        <div className="mt-8 flex flex-wrap gap-3">
          {content.docLinks.map((doc) => (
            <a
              key={doc.href}
              href={doc.href}
              rel="noopener noreferrer"
              className="inline-flex items-center gap-2.5 rounded-2xl border border-white/12 bg-white/[0.05] px-4 py-3 text-xs font-bold text-slate-200 transition-all hover:border-indigo-400/45 hover:bg-white/[0.1] hover:text-white"
            >
              <FileCheck2 className="h-4 w-4 text-teal-300" aria-hidden="true" />
              <span>{doc.label}</span>
              <ExternalLink className="h-3.5 w-3.5 text-slate-400" aria-hidden="true" />
            </a>
          ))}
        </div>
      </div>
    </section>
  );
}
