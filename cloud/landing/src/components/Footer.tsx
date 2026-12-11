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
    <footer className="border-t border-[#E2E6F2] bg-[#F3F5FC] text-[#4C556F]">
      <div className="mx-auto max-w-7xl px-4 py-14 sm:px-6 lg:px-8">
        <div className="grid gap-10 lg:grid-cols-12">
          {/* Brand & Tagline */}
          <div className="lg:col-span-4">
            <div className="flex items-center gap-3">
              <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-gradient-to-br from-[#4F46E5] via-[#5B5CE2] to-[#0EA5A4] text-white shadow-sm">
                <GraduationCap className="h-5 w-5" aria-hidden="true" />
              </span>
              <span className="text-lg font-extrabold tracking-tight text-[#141827]">
                EduFocus
              </span>
            </div>
            <p className="mt-4 text-xs leading-relaxed text-[#555E78]">
              {content.tagline}
            </p>
          </div>

          {/* Student Authors Column */}
          <div className="lg:col-span-4">
            <h3 className="text-xs font-extrabold uppercase tracking-wider text-[#181D31]">
              {content.authorsColTitle}
            </h3>
            <div className="mt-4 space-y-3">
              {authors.map((student) => (
                <div
                  key={student.id}
                  className="rounded-2xl border border-[#E2E6F3] bg-white px-4 py-3"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-sm font-extrabold text-[#151A2E]">
                      {student.fullName}
                    </span>
                    <span className="rounded-md bg-[#EEEEFF] px-2 py-0.5 font-mono text-[11px] font-bold text-[#3D3EB8]">
                      {student.classLabel}: {student.className}
                    </span>
                  </div>
                  <p className="mt-1 font-mono text-[11px] text-[#5F6782]">
                    {student.birthLabel}: {student.birthDate} · {student.role}
                  </p>
                </div>
              ))}
            </div>
          </div>

          {/* Project & Docs Links */}
          <div className="grid grid-cols-2 gap-6 lg:col-span-4">
            <div>
              <h3 className="text-xs font-extrabold uppercase tracking-wider text-[#181D31]">
                {content.projectColTitle}
              </h3>
              <ul className="mt-4 space-y-2.5 text-xs font-semibold">
                <li>
                  <a
                    href={EXTERNAL_LINKS.repo}
                    rel="noopener noreferrer"
                    className="hover:text-[#3B3CB8]"
                  >
                    GitHub Repository
                  </a>
                </li>
                <li>
                  <a
                    href={EXTERNAL_LINKS.releases}
                    rel="noopener noreferrer"
                    className="hover:text-[#3B3CB8]"
                  >
                    {locale === 'vi' ? 'Bản phát hành (MSI & APK)' : 'Releases (MSI & APK)'}
                  </a>
                </li>
                <li>
                  <a
                    href={EXTERNAL_LINKS.changelog}
                    rel="noopener noreferrer"
                    className="hover:text-[#3B3CB8]"
                  >
                    CHANGELOG.md
                  </a>
                </li>
                <li>
                  <a
                    href={EXTERNAL_LINKS.license}
                    rel="noopener noreferrer"
                    className="hover:text-[#3B3CB8]"
                  >
                    MIT License
                  </a>
                </li>
              </ul>
            </div>

            <div>
              <h3 className="text-xs font-extrabold uppercase tracking-wider text-[#181D31]">
                {content.docsColTitle}
              </h3>
              <ul className="mt-4 space-y-2.5 text-xs font-semibold">
                {privacyDocs.map((doc) => (
                  <li key={doc.href}>
                    <a
                      href={doc.href}
                      rel="noopener noreferrer"
                      className="hover:text-[#3B3CB8]"
                    >
                      {doc.label}
                    </a>
                  </li>
                ))}
                <li>
                  <a
                    href={EXTERNAL_LINKS.thirdParty}
                    rel="noopener noreferrer"
                    className="hover:text-[#3B3CB8]"
                  >
                    THIRD-PARTY-NOTICES
                  </a>
                </li>
              </ul>
            </div>
          </div>
        </div>

        <div className="mt-10 flex flex-col justify-between gap-2 border-t border-[#DFE4F2] pt-6 text-xs text-[#5D6680] sm:flex-row">
          <p className="font-semibold text-[#2E354E]">{content.copyright}</p>
          <p>{content.privacyFootnote}</p>
        </div>
      </div>
    </footer>
  );
}
