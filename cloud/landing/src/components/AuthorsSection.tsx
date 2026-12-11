import {
  Award,
  Calendar,
  CheckCircle2,
  Code2,
  GraduationCap,
  HeartHandshake,
  ShieldCheck,
  Sparkles,
} from 'lucide-react';
import type { LandingLocaleContent } from '../data/landingContent';

interface AuthorsSectionProps {
  readonly content: LandingLocaleContent['authors'];
}

export function AuthorsSection({ content }: AuthorsSectionProps) {
  const valueIcons = [GraduationCap, ShieldCheck, HeartHandshake] as const;

  return (
    <section
      id="nhom-tac-gia"
      aria-labelledby="authors-heading"
      className="relative py-24 sm:py-28"
    >
      <div className="section-divider-glow mx-auto mb-20 max-w-5xl" aria-hidden="true" />

      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        {/* Section Header */}
        <div className="flex flex-col justify-between gap-6 lg:flex-row lg:items-end">
          <div className="max-w-3xl">
            <div className="inline-flex items-center gap-2 rounded-full border border-indigo-400/30 bg-indigo-500/10 px-3.5 py-1.5 text-xs font-extrabold uppercase tracking-wider text-indigo-300">
              <Code2 className="h-3.5 w-3.5" aria-hidden="true" />
              <span>{content.kicker}</span>
            </div>
            <h2
              id="authors-heading"
              className="mt-4 text-3xl font-extrabold leading-[1.14] tracking-[-0.025em] text-white sm:text-4xl lg:text-[2.65rem]"
            >
              {content.heading}
            </h2>
            <p className="mt-4 text-base leading-relaxed text-slate-300 sm:text-lg">
              {content.description}
            </p>
          </div>

          <div className="inline-flex self-start rounded-2xl border border-amber-400/30 bg-amber-400/[0.08] px-4 py-2.5 lg:self-auto">
            <span className="flex items-center gap-2 text-xs font-extrabold text-amber-200">
              <Award className="h-4 w-4 text-amber-300" aria-hidden="true" />
              <span>{content.countBadge}</span>
            </span>
          </div>
        </div>

        {/* Two Executive Student Researcher Cards */}
        <div className="mt-12 grid gap-8 lg:grid-cols-2">
          {content.members.map((member) => {
            const isIndigo = member.accent === 'indigo';
            return (
              <article
                key={member.id}
                className={`glass-surface glass-surface-hover relative overflow-hidden rounded-3xl p-7 sm:p-9 ${
                  isIndigo
                    ? 'hover:border-indigo-400/45'
                    : 'hover:border-teal-400/45'
                }`}
              >
                {/* Ambient Top Glow */}
                <div
                  className={`pointer-events-none absolute -right-16 -top-16 h-48 w-48 rounded-full blur-3xl ${
                    isIndigo ? 'bg-indigo-500/20' : 'bg-teal-500/20'
                  }`}
                  aria-hidden="true"
                />

                <div className="relative flex flex-wrap items-center gap-5 sm:flex-nowrap">
                  <div
                    className={`flex h-20 w-20 shrink-0 items-center justify-center rounded-2xl text-2xl font-extrabold text-white shadow-xl ${
                      isIndigo
                        ? 'bg-gradient-to-br from-indigo-500 via-indigo-600 to-violet-500 shadow-indigo-500/30 ring-1 ring-indigo-300/30'
                        : 'bg-gradient-to-br from-teal-400 via-teal-500 to-cyan-500 text-slate-950 shadow-teal-500/30 ring-1 ring-teal-200/40'
                    }`}
                    aria-hidden="true"
                  >
                    {member.initials}
                  </div>

                  <div className="min-w-0 flex-1">
                    <span
                      className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 text-[11px] font-extrabold tracking-wider ${
                        isIndigo
                          ? 'bg-indigo-500/15 text-indigo-200 ring-1 ring-indigo-400/30'
                          : 'bg-teal-500/15 text-teal-200 ring-1 ring-teal-400/30'
                      }`}
                    >
                      <Sparkles className="h-3 w-3" aria-hidden="true" />
                      {member.badge}
                    </span>
                    <h3 className="mt-2.5 text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
                      {member.fullName}
                    </h3>
                    <p className="mt-1 text-sm font-medium text-slate-300">
                      {member.subtitle}
                    </p>
                  </div>
                </div>

                {/* High-Contrast Identity Pills (Class, DOB, Role) */}
                <dl className="relative mt-7 grid grid-cols-1 gap-3 sm:grid-cols-3">
                  <div className="rounded-2xl border border-white/[0.08] bg-white/[0.04] px-4 py-3">
                    <dt className="flex items-center gap-1.5 text-xs font-medium text-slate-400">
                      <GraduationCap
                        className={`h-4 w-4 ${
                          isIndigo ? 'text-indigo-400' : 'text-teal-400'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{member.classLabel}</span>
                    </dt>
                    <dd
                      className={`mt-1 font-mono text-xl font-extrabold ${
                        isIndigo ? 'text-indigo-200' : 'text-teal-200'
                      }`}
                    >
                      {member.className}
                    </dd>
                  </div>

                  <div className="rounded-2xl border border-white/[0.08] bg-white/[0.04] px-4 py-3">
                    <dt className="flex items-center gap-1.5 text-xs font-medium text-slate-400">
                      <Calendar
                        className={`h-4 w-4 ${
                          isIndigo ? 'text-indigo-400' : 'text-teal-400'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{member.birthLabel}</span>
                    </dt>
                    <dd className="mt-1 font-mono text-lg font-extrabold text-white">
                      {member.birthDate}
                    </dd>
                  </div>

                  <div className="rounded-2xl border border-white/[0.08] bg-white/[0.04] px-4 py-3">
                    <dt className="flex items-center gap-1.5 text-xs font-medium text-slate-400">
                      <ShieldCheck
                        className={`h-4 w-4 ${
                          isIndigo ? 'text-indigo-400' : 'text-teal-400'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{member.roleLabel}</span>
                    </dt>
                    <dd className="mt-1 text-sm font-bold leading-snug text-white">
                      {member.role}
                    </dd>
                  </div>
                </dl>

                {/* Narrative Summary */}
                <p className="mt-6 text-[15px] leading-relaxed text-slate-300">
                  {member.summary}
                </p>

                {/* Engineering Contribution Bullets */}
                <ul className="mt-5 space-y-3">
                  {member.contributions.map((item) => (
                    <li
                      key={item}
                      className="flex items-start gap-3 text-sm leading-relaxed text-slate-200"
                    >
                      <CheckCircle2
                        className={`mt-0.5 h-4 w-4 shrink-0 ${
                          isIndigo ? 'text-indigo-400' : 'text-teal-400'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{item}</span>
                    </li>
                  ))}
                </ul>

                {/* Specialization Tags */}
                <div className="mt-7 flex flex-wrap gap-2 border-t border-white/[0.08] pt-5">
                  {member.tags.map((tag) => (
                    <span
                      key={tag}
                      className={`rounded-xl border px-3.5 py-1.5 text-xs font-bold ${
                        isIndigo
                          ? 'border-indigo-400/25 bg-indigo-500/10 text-indigo-200'
                          : 'border-teal-400/25 bg-teal-500/10 text-teal-200'
                      }`}
                    >
                      {tag}
                    </span>
                  ))}
                </div>
              </article>
            );
          })}
        </div>

        {/* 3 Core Values Strip */}
        <div className="mt-12 grid gap-5 md:grid-cols-3">
          {content.coreValues.map((val, idx) => {
            const Icon = valueIcons[idx] ?? GraduationCap;
            return (
              <div
                key={val.title}
                className="glass-surface rounded-3xl p-6 sm:p-7"
              >
                <span className="inline-flex h-12 w-12 items-center justify-center rounded-2xl bg-gradient-to-br from-indigo-500/20 to-teal-500/20 text-teal-300 ring-1 ring-white/15">
                  <Icon className="h-5 w-5" aria-hidden="true" />
                </span>
                <h3 className="mt-4 text-lg font-extrabold text-white">
                  {val.title}
                </h3>
                <p className="mt-2 text-sm leading-relaxed text-slate-300">
                  {val.description}
                </p>
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
}
