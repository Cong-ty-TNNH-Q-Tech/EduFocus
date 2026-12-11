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
      className="relative bg-white py-20 sm:py-24"
    >
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        {/* Section Header */}
        <div className="flex flex-col justify-between gap-6 border-b border-[#E8ECF7] pb-10 lg:flex-row lg:items-end">
          <div className="max-w-3xl">
            <div className="inline-flex items-center gap-2 rounded-full bg-[#EEEEFF] px-3.5 py-1 text-xs font-extrabold uppercase tracking-wider text-[#3F40B8]">
              <Code2 className="h-3.5 w-3.5" aria-hidden="true" />
              <span>{content.kicker}</span>
            </div>
            <h2
              id="authors-heading"
              className="mt-4 text-2xl font-extrabold tracking-tight text-[#141827] sm:text-4xl"
            >
              {content.heading}
            </h2>
            <p className="mt-3 text-base leading-relaxed text-[#525A72]">
              {content.description}
            </p>
          </div>

          <div className="inline-flex self-start rounded-2xl border border-[#D9DEF2] bg-[#F6F7FC] px-4 py-2.5 lg:self-auto">
            <span className="flex items-center gap-2 text-xs font-extrabold text-[#33389E]">
              <Award className="h-4 w-4 text-[#5B5CE2]" aria-hidden="true" />
              <span>{content.countBadge}</span>
            </span>
          </div>
        </div>

        {/* Two Student Researcher Profile Cards */}
        <div className="mt-10 grid gap-8 lg:grid-cols-2">
          {content.members.map((member) => {
            const isIndigo = member.accent === 'indigo';
            return (
              <article
                key={member.id}
                className={`group relative overflow-hidden rounded-3xl border p-6 transition-all duration-300 sm:p-8 ${
                  isIndigo
                    ? 'border-[#DCE0F9] bg-gradient-to-b from-[#F7F8FF] to-white hover:border-[#5B5CE2]/50'
                    : 'border-[#CEEFEB] bg-gradient-to-b from-[#F3FCFB] to-white hover:border-[#0EA5A4]/50'
                } shadow-card-subtle`}
              >
                {/* Avatar + Identity */}
                <div className="flex flex-wrap items-center gap-4 sm:flex-nowrap">
                  <div
                    className={`flex h-16 w-16 shrink-0 items-center justify-center rounded-2xl text-xl font-extrabold text-white shadow-lg ${
                      isIndigo
                        ? 'bg-gradient-to-br from-[#4F46E5] via-[#5B5CE2] to-[#8B6EF6] shadow-[#5B5CE2]/25'
                        : 'bg-gradient-to-br from-[#0D9488] via-[#0EA5A4] to-[#22B8CF] shadow-[#0EA5A4]/25'
                    }`}
                    aria-hidden="true"
                  >
                    {member.initials}
                  </div>

                  <div className="min-w-0 flex-1">
                    <span
                      className={`inline-flex items-center gap-1.5 rounded-full px-3 py-0.5 text-[10.5px] font-extrabold tracking-wide ${
                        isIndigo
                          ? 'bg-[#EEEEFF] text-[#3E3FB8]'
                          : 'bg-[#E6FAF8] text-[#0F766E]'
                      }`}
                    >
                      <Sparkles className="h-3 w-3" aria-hidden="true" />
                      {member.badge}
                    </span>
                    <h3 className="mt-2 text-2xl font-extrabold tracking-tight text-[#141827]">
                      {member.fullName}
                    </h3>
                    <p className="mt-0.5 text-xs font-semibold text-[#545D76]">
                      {member.subtitle}
                    </p>
                  </div>
                </div>

                {/* Structured Student Metadata Grid (Class, DOB, Role — exact match to Desktop About) */}
                <dl className="mt-6 grid grid-cols-3 gap-2.5 rounded-2xl border border-[#E5E9F5] bg-white p-3.5 sm:p-4">
                  <div className="rounded-xl bg-[#F7F8FC] p-2.5">
                    <dt className="flex items-center gap-1.5 text-[11px] font-semibold text-[#646D87]">
                      <GraduationCap
                        className={`h-3.5 w-3.5 ${
                          isIndigo ? 'text-[#5B5CE2]' : 'text-[#0EA5A4]'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{member.classLabel}</span>
                    </dt>
                    <dd
                      className={`mt-1 font-mono text-base font-extrabold ${
                        isIndigo ? 'text-[#3B3CB8]' : 'text-[#0F766E]'
                      }`}
                    >
                      {member.className}
                    </dd>
                  </div>

                  <div className="rounded-xl bg-[#F7F8FC] p-2.5">
                    <dt className="flex items-center gap-1.5 text-[11px] font-semibold text-[#646D87]">
                      <Calendar
                        className={`h-3.5 w-3.5 ${
                          isIndigo ? 'text-[#5B5CE2]' : 'text-[#0EA5A4]'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{member.birthLabel}</span>
                    </dt>
                    <dd className="mt-1 font-mono text-sm font-extrabold text-[#181D31] sm:text-base">
                      {member.birthDate}
                    </dd>
                  </div>

                  <div className="rounded-xl bg-[#F7F8FC] p-2.5">
                    <dt className="flex items-center gap-1.5 text-[11px] font-semibold text-[#646D87]">
                      <ShieldCheck
                        className={`h-3.5 w-3.5 ${
                          isIndigo ? 'text-[#5B5CE2]' : 'text-[#0EA5A4]'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{member.roleLabel}</span>
                    </dt>
                    <dd className="mt-1 text-xs font-extrabold leading-snug text-[#181D31]">
                      {member.role}
                    </dd>
                  </div>
                </dl>

                {/* Narrative Summary */}
                <p className="mt-5 text-sm leading-relaxed text-[#464E68]">
                  {member.summary}
                </p>

                {/* Engineering Contribution Checklist */}
                <ul className="mt-4 space-y-2.5">
                  {member.contributions.map((item) => (
                    <li
                      key={item}
                      className="flex items-start gap-2.5 text-xs leading-relaxed text-[#343B52]"
                    >
                      <CheckCircle2
                        className={`mt-0.5 h-4 w-4 shrink-0 ${
                          isIndigo ? 'text-[#5B5CE2]' : 'text-[#0EA5A4]'
                        }`}
                        aria-hidden="true"
                      />
                      <span>{item}</span>
                    </li>
                  ))}
                </ul>

                {/* Skill / Domain Tags */}
                <div className="mt-6 flex flex-wrap gap-2 border-t border-[#ECEFF8] pt-4">
                  {member.tags.map((tag) => (
                    <span
                      key={tag}
                      className={`rounded-lg border px-3 py-1 text-[11.5px] font-bold ${
                        isIndigo
                          ? 'border-[#DCE0FA] bg-[#F5F6FF] text-[#3B3CB8]'
                          : 'border-[#CBEFEA] bg-[#F0FDFA] text-[#0F766E]'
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

        {/* 3 Core Project Values */}
        <div className="mt-12 rounded-3xl border border-[#E4E8F4] bg-[#F6F8FD] p-6 sm:p-8">
          <h3 className="text-sm font-extrabold uppercase tracking-wider text-[#49516B]">
            {content.valuesHeading}
          </h3>
          <div className="mt-5 grid gap-5 md:grid-cols-3">
            {content.coreValues.map((val, idx) => {
              const Icon = valueIcons[idx] ?? GraduationCap;
              return (
                <div
                  key={val.title}
                  className="rounded-2xl border border-[#E3E7F4] bg-white p-5 shadow-xs"
                >
                  <span className="inline-flex h-10 w-10 items-center justify-center rounded-xl bg-[#EEEEFF] text-[#4546C9]">
                    <Icon className="h-5 w-5" aria-hidden="true" />
                  </span>
                  <h4 className="mt-3.5 text-base font-extrabold text-[#161B2E]">
                    {val.title}
                  </h4>
                  <p className="mt-1.5 text-xs leading-relaxed text-[#555E78]">
                    {val.description}
                  </p>
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </section>
  );
}
