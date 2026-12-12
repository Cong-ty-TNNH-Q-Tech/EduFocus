import { Award, Calendar, CheckCircle2, Code2, GraduationCap, Sparkles } from 'lucide-react';
import type { MacLocaleData } from '../../data/macDesktopData';

export interface AuthorsAppViewProps {
  readonly content: MacLocaleData['authorsApp'];
}

export function AuthorsAppView({ content }: AuthorsAppViewProps) {
  return (
    <div className="space-y-6">
      {/* Window Header */}
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-cyan-300">
          <GraduationCap className="h-4 w-4" />
          <span>{content.headerKicker}</span>
        </p>
        <h1 className="mt-2 text-balance text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mt-2 max-w-4xl text-sm leading-relaxed text-slate-300">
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
              className={`flex flex-col justify-between rounded-2xl border p-5 sm:p-6 ${
                isIndigo
                  ? 'border-indigo-400/30 bg-gradient-to-b from-indigo-950/55 to-slate-950/75'
                  : 'border-teal-400/30 bg-gradient-to-b from-teal-950/50 to-slate-950/75'
              }`}
            >
              <div>
                {/* Top Identity Row */}
                <div className="flex items-start gap-4">
                  <div
                    className={`macos-squircle flex h-16 w-16 shrink-0 items-center justify-center bg-gradient-to-br text-xl font-extrabold text-white ${
                      isIndigo
                        ? 'from-indigo-500 via-blue-600 to-indigo-700'
                        : 'from-teal-400 via-emerald-500 to-cyan-700'
                    }`}
                  >
                    {member.initials}
                  </div>
                  <div className="min-w-0 flex-1">
                    <span
                      className={`inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 font-mono text-[10px] font-bold ${
                        isIndigo
                          ? 'border border-indigo-400/35 bg-indigo-500/20 text-indigo-200'
                          : 'border border-teal-400/35 bg-teal-500/20 text-teal-200'
                      }`}
                    >
                      <Award className="h-3 w-3" />
                      <span>{member.badge}</span>
                    </span>
                    <h2 className="mt-1.5 text-xl font-extrabold tracking-tight text-white sm:text-2xl">
                      {member.fullName}
                    </h2>
                    <p className="mt-0.5 text-xs font-semibold text-cyan-200 sm:text-sm">
                      {member.roleTitle}
                    </p>
                  </div>
                </div>

                {/* Verified Student Metadata Chips (Class, DOB, Role) */}
                <div className="mt-4 grid grid-cols-3 gap-2 rounded-xl border border-white/10 bg-slate-950/60 p-2.5">
                  <div className="rounded-lg bg-white/5 px-2.5 py-2">
                    <p className="text-[10px] font-medium text-slate-400">{member.classLabel}</p>
                    <p className="mt-0.5 font-mono text-sm font-extrabold text-white">
                      {member.className}
                    </p>
                  </div>
                  <div className="rounded-lg bg-white/5 px-2.5 py-2">
                    <p className="inline-flex items-center gap-1 text-[10px] font-medium text-slate-400">
                      <Calendar className="h-3 w-3 text-cyan-300" />
                      <span>{member.birthLabel}</span>
                    </p>
                    <p className="mt-0.5 font-mono text-sm font-extrabold text-white">
                      {member.birthDate}
                    </p>
                  </div>
                  <div className="rounded-lg bg-white/5 px-2.5 py-2">
                    <p className="inline-flex items-center gap-1 text-[10px] font-medium text-slate-400">
                      <Code2 className="h-3 w-3 text-emerald-300" />
                      <span>{member.roleLabel}</span>
                    </p>
                    <p className="mt-0.5 truncate text-xs font-bold text-white">
                      {member.roleShort}
                    </p>
                  </div>
                </div>

                {/* Biography */}
                <p className="mt-4 text-xs leading-relaxed text-slate-200 sm:text-sm">
                  {member.bio}
                </p>

                {/* Engineering Responsibilities */}
                <ul className="mt-4 space-y-2">
                  {member.responsibilities.map((item) => (
                    <li
                      key={item}
                      className="flex items-start gap-2 text-xs leading-relaxed text-slate-300"
                    >
                      <CheckCircle2
                        className={`mt-0.5 h-4 w-4 shrink-0 ${
                          isIndigo ? 'text-indigo-300' : 'text-teal-300'
                        }`}
                      />
                      <span>{item}</span>
                    </li>
                  ))}
                </ul>
              </div>

              {/* Owned Modules Footer */}
              <div className="mt-5 flex flex-wrap gap-1.5 border-t border-white/10 pt-4">
                {member.modulesOwned.map((mod) => (
                  <span
                    key={mod}
                    className="rounded-lg border border-white/12 bg-white/6 px-2.5 py-1 text-[11px] font-semibold text-slate-100"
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
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <h2 className="inline-flex items-center gap-2 text-base font-bold text-white">
          <Sparkles className="h-4 w-4 text-amber-300" />
          <span>{content.coreValuesTitle}</span>
        </h2>
        <div className="mt-3.5 grid grid-cols-1 gap-3.5 md:grid-cols-3">
          {content.coreValues.map((val) => (
            <div
              key={val.title}
              className="rounded-xl border border-white/10 bg-slate-900/70 p-4"
            >
              <h3 className="text-sm font-bold text-cyan-200">{val.title}</h3>
              <p className="mt-1.5 text-xs leading-relaxed text-slate-300">{val.body}</p>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
