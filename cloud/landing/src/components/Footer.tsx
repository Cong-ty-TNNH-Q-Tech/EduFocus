import { GraduationCap } from 'lucide-react';
import {
  EXTERNAL_LINKS,
  type LandingLocaleContent,
  type Locale,
} from '../data/landingContent';

interface FooterProps {
  readonly locale: Locale;
  readonly content: LandingLocaleContent['footer'];
  readonly authors: LandingLocaleContent['authors']['members'];
  readonly privacyDocs: LandingLocaleContent['privacy']['docLinks'];
}

export function Footer({ locale, content, authors, privacyDocs }: FooterProps) {
  return (
    <footer className="border-t border-white/10 bg-[#040610] text-slate-400">
      <div className="mx-auto max-w-7xl px-4 py-16 sm:px-6 lg:px-8">
        <div className="grid gap-12 lg:grid-cols-12">
          {/* Brand & Tagline */}
          <div className="lg:col-span-4">
            <div className="flex items-center gap-3">
              <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-gradient-to-br from-indigo-500 to-teal-500 text-white shadow-md shadow-indigo-500/30">
                <GraduationCap className="h-5 w-5" aria-hidden="true" />
              </span>
              <span className="text-xl font-extrabold tracking-tight text-white">
                EduFocus
              </span>
            </div>
            <p className="mt-4 text-sm leading-relaxed text-slate-400">
              {content.tagline}
            </p>
          </div>

          {/* Student Authors Column */}
          <div className="lg:col-span-4">
            <h3 className="text-xs font-extrabold uppercase tracking-wider text-slate-200">
              {content.authorsColTitle}
            </h3>
            <div className="mt-4 space-y-3">
              {authors.map((student) => (
                <div
                  key={student.id}
                  className="rounded-2xl border border-white/[0.08] bg-white/[0.03] px-4 py-3.5"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-sm font-extrabold text-white">
                      {student.fullName}
                    </span>
                    <span className="rounded-md bg-indigo-500/15 px-2.5 py-0.5 font-mono text-xs font-bold text-indigo-200">
                      {student.classLabel}: {student.className}
                    </span>
                  </div>
                  <p className="mt-1 font-mono text-xs text-slate-400">
                    {student.birthLabel}: {student.birthDate} · {student.role}
                  </p>
                </div>
              ))}
            </div>
          </div>

          {/* Project & Docs Links */}
          <div className="grid grid-cols-2 gap-6 lg:col-span-4">
            <div>
              <h3 className="text-xs font-extrabold uppercase tracking-wider text-slate-200">
                {content.projectColTitle}
              </h3>
              <ul className="mt-4 space-y-3 text-sm font-medium">
                <li>
                  <a
                    href={EXTERNAL_LINKS.repo}
                    rel="noopener noreferrer"
                    className="transition-colors hover:text-white"
                  >
                    GitHub Repository
                  </a>
                </li>
                <li>
                  <a
                    href={EXTERNAL_LINKS.releases}
                    rel="noopener noreferrer"
                    className="transition-colors hover:text-white"
                  >
                    {locale === 'vi' ? 'Bản phát hành (MSI & APK)' : 'Releases (MSI & APK)'}
                  </a>
                </li>
                <li>
                  <a
                    href={EXTERNAL_LINKS.changelog}
                    rel="noopener noreferrer"
                    className="transition-colors hover:text-white"
                  >
                    CHANGELOG.md
                  </a>
                </li>
                <li>
                  <a
                    href={EXTERNAL_LINKS.license}
                    rel="noopener noreferrer"
                    className="transition-colors hover:text-white"
                  >
                    MIT License
                  </a>
                </li>
              </ul>
            </div>

            <div>
              <h3 className="text-xs font-extrabold uppercase tracking-wider text-slate-200">
                {content.docsColTitle}
              </h3>
              <ul className="mt-4 space-y-3 text-sm font-medium">
                {privacyDocs.map((doc) => (
                  <li key={doc.href}>
                    <a
                      href={doc.href}
                      rel="noopener noreferrer"
                      className="transition-colors hover:text-white"
                    >
                      {doc.label}
                    </a>
                  </li>
                ))}
                <li>
                  <a
                    href={EXTERNAL_LINKS.thirdParty}
                    rel="noopener noreferrer"
                    className="transition-colors hover:text-white"
                  >
                    THIRD-PARTY-NOTICES
                  </a>
                </li>
              </ul>
            </div>
          </div>
        </div>

        <div className="mt-12 flex flex-col justify-between gap-3 border-t border-white/[0.08] pt-7 text-xs text-slate-400 sm:flex-row">
          <p className="font-semibold text-slate-200">{content.copyright}</p>
          <p>{content.privacyFootnote}</p>
        </div>
      </div>
    </footer>
  );
}
