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
      className="bg-obsidian-mesh relative py-20 text-white sm:py-24"
    >
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-3xl">
          <div className="inline-flex items-center gap-2 rounded-full border border-white/15 bg-white/8 px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#93C5FD]">
            <Scale className="h-3.5 w-3.5" aria-hidden="true" />
            <span>{content.kicker}</span>
          </div>
          <h2
            id="privacy-heading"
            className="mt-4 text-2xl font-extrabold tracking-tight text-white sm:text-4xl"
          >
            {content.heading}
          </h2>
          <p className="mt-3 text-base leading-relaxed text-white/75">
            {content.description}
          </p>
        </div>

        <div className="mt-12 grid gap-6 lg:grid-cols-2">
          {/* Privacy Commitments */}
          <div className="rounded-3xl border border-[#5EEAD4]/25 bg-white/[0.05] p-6 backdrop-blur-sm sm:p-8">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-white/10 pb-4">
              <h3 className="flex items-center gap-2.5 text-lg font-extrabold text-white">
                <ShieldCheck className="h-5 w-5 text-[#5EEAD4]" aria-hidden="true" />
                <span>{content.commitmentsTitle}</span>
              </h3>
              <span className="rounded-full bg-[#0EA5A4]/25 px-3 py-1 font-mono text-[10.5px] font-bold text-[#5EEAD4]">
                {content.commitmentsBadge}
              </span>
            </div>

            <ul className="mt-6 space-y-4">
              {content.commitments.map((item) => (
                <li key={item.title} className="flex items-start gap-3">
                  <CheckCircle2
                    className="mt-0.5 h-4 w-4 shrink-0 text-[#5EEAD4]"
                    aria-hidden="true"
                  />
                  <div>
                    <p className="text-sm font-bold text-white">{item.title}</p>
                    <p className="mt-1 text-xs leading-relaxed text-white/72">
                      {item.detail}
                    </p>
                  </div>
                </li>
              ))}
            </ul>
          </div>

          {/* Honest Scientific Boundaries */}
          <div className="rounded-3xl border border-[#FBBF24]/25 bg-white/[0.05] p-6 backdrop-blur-sm sm:p-8">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-white/10 pb-4">
              <h3 className="flex items-center gap-2.5 text-lg font-extrabold text-white">
                <AlertCircle className="h-5 w-5 text-[#FCD34D]" aria-hidden="true" />
                <span>{content.limitsTitle}</span>
              </h3>
              <span className="rounded-full bg-[#F59E0B]/20 px-3 py-1 font-mono text-[10.5px] font-bold text-[#FDE68A]">
                {content.limitsBadge}
              </span>
            </div>

            <ul className="mt-6 space-y-4">
              {content.limits.map((item) => (
                <li key={item.title} className="flex items-start gap-3">
                  <AlertCircle
                    className="mt-0.5 h-4 w-4 shrink-0 text-[#FCD34D]"
                    aria-hidden="true"
                  />
                  <div>
                    <p className="text-sm font-bold text-white">{item.title}</p>
                    <p className="mt-1 text-xs leading-relaxed text-white/72">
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
              className="inline-flex items-center gap-2 rounded-2xl border border-white/15 bg-white/8 px-4 py-2.5 text-xs font-bold text-white/90 transition-colors hover:border-white/35 hover:bg-white/14"
            >
              <FileCheck2 className="h-4 w-4 text-[#7EEAE0]" aria-hidden="true" />
              <span>{doc.label}</span>
              <ExternalLink className="h-3.5 w-3.5 text-white/55" aria-hidden="true" />
            </a>
          ))}
        </div>
      </div>
    </section>
  );
}
