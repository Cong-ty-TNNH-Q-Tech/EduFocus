import { Building2, CheckCircle2, KeyRound, ShieldCheck, Smartphone } from 'lucide-react';
import type { MacLocaleData } from '../../data/macDesktopData';

export interface PlansAppViewProps {
  readonly content: MacLocaleData['plansApp'];
}

export function PlansAppView({ content }: PlansAppViewProps) {
  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-amber-300">
          <Building2 className="h-4 w-4" />
          <span>{content.headerKicker}</span>
        </p>
        <h1 className="mt-2 text-balance text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mt-2 max-w-4xl text-sm leading-relaxed text-slate-300">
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
              className={`flex flex-col justify-between rounded-2xl border p-5 sm:p-6 ${
                isIndigo
                  ? 'border-indigo-400/35 bg-gradient-to-b from-indigo-950/60 to-slate-950/80'
                  : 'border-teal-400/35 bg-gradient-to-b from-teal-950/55 to-slate-950/80'
              }`}
            >
              <div>
                <div className="flex items-center justify-between gap-2">
                  <span
                    className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[10px] font-bold ${
                      isIndigo
                        ? 'border border-indigo-400/35 bg-indigo-500/20 text-indigo-200'
                        : 'border border-teal-400/35 bg-teal-500/20 text-teal-200'
                    }`}
                  >
                    {tier.id === 'individual' ? (
                      <Smartphone className="h-3.5 w-3.5" />
                    ) : (
                      <Building2 className="h-3.5 w-3.5" />
                    )}
                    <span>{tier.badge}</span>
                  </span>
                </div>

                <h2 className="mt-3 text-xl font-extrabold tracking-tight text-white sm:text-2xl">
                  {tier.name}
                </h2>
                <p className="mt-1 text-xs font-semibold text-cyan-200">{tier.audience}</p>
                <p className="mt-3 text-xs leading-relaxed text-slate-200 sm:text-sm">
                  {tier.summary}
                </p>

                <ul className="mt-4 space-y-2.5">
                  {tier.highlights.map((hl) => (
                    <li
                      key={hl}
                      className="flex items-start gap-2 text-xs leading-relaxed text-slate-200"
                    >
                      <CheckCircle2
                        className={`mt-0.5 h-4 w-4 shrink-0 ${
                          isIndigo ? 'text-indigo-300' : 'text-teal-300'
                        }`}
                      />
                      <span>{hl}</span>
                    </li>
                  ))}
                </ul>
              </div>

              <div className="mt-5 flex items-start gap-2 rounded-xl border border-white/10 bg-slate-950/65 p-3.5 text-xs text-slate-300">
                <ShieldCheck className="mt-0.5 h-4 w-4 shrink-0 text-emerald-300" />
                <span>{tier.governanceNote}</span>
              </div>
            </article>
          );
        })}
      </div>

      {/* Ed25519 Offline License Lease Box */}
      <div className="rounded-2xl border border-cyan-400/25 bg-slate-950/60 p-5">
        <div className="flex items-start gap-3">
          <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-cyan-500/20 text-cyan-300">
            <KeyRound className="h-5 w-5" />
          </div>
          <div>
            <h2 className="text-base font-bold text-white">{content.offlineLeaseTitle}</h2>
            <p className="mt-1.5 text-xs leading-relaxed text-slate-300 sm:text-sm">
              {content.offlineLeaseBody}
            </p>
          </div>
        </div>
      </div>
    </div>
  );
}
