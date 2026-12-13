import { Award, Calendar, CheckCircle2, Code2, GraduationCap, Sparkles } from 'lucide-react';
import type { MacLocaleData } from '../../data/macDesktopData';

export interface AuthorsAppViewProps {
  readonly content: MacLocaleData['authorsApp'];
}

export function AuthorsAppView({ content }: AuthorsAppViewProps) {
  return (
    <div className="space-y-6">
      {/* Window Header */}
      <div className="mac-hero-card rounded-3xl p-5 sm:p-6">
        <span className="mac-pill-indigo inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
          <GraduationCap className="h-3.5 w-3.5 shrink-0" />
          <span>{content.headerKicker}</span>
        </span>
        <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold tracking-tight sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mac-text-secondary mt-2 max-w-4xl text-sm leading-relaxed">
          {content.headerDesc}
        </p>
      </div>

      {/* Two Student Co-Author Cards Side-by-Side */}
      <div className="grid grid-cols-1 gap-5 xl:grid-cols-2">
        {content.members.map((member) => {
          const isIndigo = member.accent === 'indigo';
          return (
            <article
              key={member.id}
              className={`flex flex-col justify-between rounded-3xl p-5 sm:p-6 ${
                isIndigo ? 'mac-indigo-card' : 'mac-teal-card'
              }`}
            >
              <div>
                {/* Top Identity Row */}
                <div className="flex items-start gap-4">
                  <div
                    className={`macos-squircle flex h-16 w-16 shrink-0 items-center justify-center bg-gradient-to-br text-xl font-extrabold text-white ${
                      isIndigo
                        ? 'from-indigo-500 via-blue-600 to-indigo-700'
                        : 'from-teal-500 via-emerald-500 to-cyan-700'
                    }`}
                  >
                    {member.initials}
                  </div>
                  <div className="min-w-0 flex-1">
                    <span
                      className={`inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 font-mono text-[10px] font-bold ${
                        isIndigo ? 'mac-pill-indigo' : 'mac-pill-teal'
                      }`}
                    >
                      <Award className="h-3 w-3 shrink-0" />
                      <span>{member.badge}</span>
                    </span>
                    <h2 className="mac-text-primary mt-1.5 text-xl font-extrabold tracking-tight sm:text-2xl">
                      {member.fullName}
                    </h2>
                    <p
                      className={`mt-0.5 text-xs font-semibold sm:text-sm ${
                        isIndigo ? 'mac-accent-indigo' : 'mac-accent-teal'
                      }`}
                    >
                      {member.roleTitle}
                    </p>
                  </div>
                </div>

                {/* Verified Student Metadata Chips (Class, DOB, Role) */}
                <div className="mt-4 grid grid-cols-2 gap-2 sm:grid-cols-3">
                  <div className="mac-card rounded-2xl px-3 py-2.5">
                    <p className="mac-text-muted text-[10px] font-semibold">{member.classLabel}</p>
                    <p className="mac-text-primary mt-0.5 font-mono text-sm font-extrabold">
                      {member.className}
                    </p>
                  </div>
                  <div className="mac-card rounded-2xl px-3 py-2.5">
                    <p className="mac-text-muted inline-flex items-center gap-1 text-[10px] font-semibold">
                      <Calendar className="mac-accent-blue h-3 w-3 shrink-0" />
                      <span>{member.birthLabel}</span>
                    </p>
                    <p className="mac-text-primary mt-0.5 font-mono text-sm font-extrabold">
                      {member.birthDate}
                    </p>
                  </div>
                  <div className="mac-card col-span-2 rounded-2xl px-3 py-2.5 sm:col-span-1">
                    <p className="mac-text-muted inline-flex items-center gap-1 text-[10px] font-semibold">
                      <Code2 className="mac-accent-emerald h-3 w-3 shrink-0" />
                      <span>{member.roleLabel}</span>
                    </p>
                    <p className="mac-text-primary mt-0.5 truncate text-xs font-bold">
                      {member.roleShort}
                    </p>
                  </div>
                </div>

                {/* Biography */}
                <p className="mac-text-secondary mt-4 text-xs leading-relaxed sm:text-sm">
                  {member.bio}
                </p>

                {/* Engineering Responsibilities */}
                <ul className="mt-4 space-y-2">
                  {member.responsibilities.map((item) => (
                    <li
                      key={item}
                      className="mac-text-secondary flex items-start gap-2 text-xs leading-relaxed"
                    >
                      <CheckCircle2
                        className={`mt-0.5 h-4 w-4 shrink-0 ${
                          isIndigo ? 'mac-accent-indigo' : 'mac-accent-teal'
                        }`}
                      />
                      <span>{item}</span>
                    </li>
                  ))}
                </ul>
              </div>

              {/* Owned Modules Footer */}
              <div className="mac-divider mt-5 flex flex-wrap gap-1.5 border-t pt-4">
                {member.modulesOwned.map((mod) => (
                  <span
                    key={mod}
                    className="mac-chip rounded-lg px-2.5 py-1 text-[11px] font-semibold"
                  >
                    {mod}
                  </span>
                ))}
              </div>
            </article>
          );
        })}
      </div>

      {/* Three Guiding Principles */}
      <div className="mac-card rounded-3xl p-5 sm:p-6">
        <h2 className="mac-text-primary inline-flex items-center gap-2 text-base font-bold">
          <Sparkles className="mac-accent-amber h-4 w-4 shrink-0" />
          <span>{content.coreValuesTitle}</span>
        </h2>
        <div className="mt-3.5 grid grid-cols-1 gap-3.5 md:grid-cols-3">
          {content.coreValues.map((val) => (
            <div key={val.title} className="mac-card-soft rounded-2xl p-4">
              <h3 className="mac-accent-blue text-sm font-bold">{val.title}</h3>
              <p className="mac-text-secondary mt-1.5 text-xs leading-relaxed">{val.body}</p>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
