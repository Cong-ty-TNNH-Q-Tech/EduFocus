import { Building2, CheckCircle2, KeyRound, ShieldCheck, Smartphone } from 'lucide-react';
import type { MacLocaleData } from '../../data/macDesktopData';

export interface PlansAppViewProps {
  readonly content: MacLocaleData['plansApp'];
}

export function PlansAppView({ content }: PlansAppViewProps) {
  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="mac-card rounded-3xl p-5 sm:p-6">
        <span className="mac-pill-amber inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
          <Building2 className="h-3.5 w-3.5 shrink-0" />
          <span>{content.headerKicker}</span>
        </span>
        <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold tracking-tight sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mac-text-secondary mt-2 max-w-4xl text-sm leading-relaxed">
          {content.headerDesc}
        </p>
      </div>

      {/* B2C Individual/Family vs B2B Institutional School Seat Pool */}
      <div className="grid grid-cols-1 gap-5 xl:grid-cols-2">
        {content.tiers.map((tier) => {
          const isIndigo = tier.accent === 'indigo';
          return (
            <article
              key={tier.id}
              className={`flex flex-col justify-between rounded-3xl p-5 sm:p-6 ${
                isIndigo ? 'mac-indigo-card' : 'mac-teal-card'
              }`}
            >
              <div>
                <div className="flex items-center justify-between gap-2">
                  <span
                    className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[10px] font-bold ${
                      isIndigo ? 'mac-pill-indigo' : 'mac-pill-teal'
                    }`}
                  >
                    {tier.id === 'individual' ? (
                      <Smartphone className="h-3.5 w-3.5 shrink-0" />
                    ) : (
                      <Building2 className="h-3.5 w-3.5 shrink-0" />
                    )}
                    <span>{tier.badge}</span>
                  </span>
                </div>

                <h2 className="mac-text-primary mt-3 text-xl font-extrabold tracking-tight sm:text-2xl">
                  {tier.name}
                </h2>
                <p
                  className={`mt-1 text-xs font-semibold ${
                    isIndigo ? 'mac-accent-indigo' : 'mac-accent-teal'
                  }`}
                >
                  {tier.audience}
                </p>
                <p className="mac-text-secondary mt-3 text-xs leading-relaxed sm:text-sm">
                  {tier.summary}
                </p>

                <ul className="mt-4 space-y-2.5">
                  {tier.highlights.map((hl) => (
                    <li
                      key={hl}
                      className="mac-text-secondary flex items-start gap-2 text-xs leading-relaxed"
                    >
                      <CheckCircle2
                        className={`mt-0.5 h-4 w-4 shrink-0 ${
                          isIndigo ? 'mac-accent-indigo' : 'mac-accent-teal'
                        }`}
                      />
                      <span>{hl}</span>
                    </li>
                  ))}
                </ul>
              </div>

              <div className="mac-card mt-5 flex items-start gap-2 rounded-2xl p-3.5 text-xs">
                <ShieldCheck className="mac-accent-emerald mt-0.5 h-4 w-4 shrink-0" />
                <span className="mac-text-secondary">{tier.governanceNote}</span>
              </div>
            </article>
          );
        })}
      </div>

      {/* Ed25519 Offline License Lease Box */}
      <div className="mac-card rounded-3xl p-5">
        <div className="flex items-start gap-3.5">
          <div className="mac-pill-cyan flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl">
            <KeyRound className="h-5 w-5" />
          </div>
          <div>
            <h2 className="mac-text-primary text-base font-bold">{content.offlineLeaseTitle}</h2>
            <p className="mac-text-secondary mt-1.5 text-xs leading-relaxed sm:text-sm">
              {content.offlineLeaseBody}
            </p>
          </div>
        </div>
      </div>
    </div>
  );
}
