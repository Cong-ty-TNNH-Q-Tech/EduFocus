import { useState } from 'react';
import { Download, GraduationCap, Menu, Users, X } from 'lucide-react';
import { EXTERNAL_LINKS, type LandingLocaleContent, type Locale } from '../data/landingContent';

interface NavbarProps {
  readonly locale: Locale;
  readonly content: LandingLocaleContent['nav'];
  readonly onSelectLocale: (next: Locale) => void;
}

export function Navbar({ locale, content, onSelectLocale }: NavbarProps) {
  const [mobileOpen, setMobileOpen] = useState(false);

  const handleLanguageClick = (
    event: React.MouseEvent<HTMLAnchorElement>,
    target: Locale,
  ) => {
    if (
      event.button !== 0 ||
      event.metaKey ||
      event.ctrlKey ||
      event.shiftKey ||
      event.altKey
    ) {
      return;
    }
    event.preventDefault();
    onSelectLocale(target);
    setMobileOpen(false);
  };

  return (
    <header className="sticky top-3 z-50 px-3 sm:px-6">
      <div className="mx-auto max-w-7xl rounded-2xl border border-white/[0.1] bg-[#090D1D]/80 px-4 py-3 shadow-[0_16px_48px_-12px_rgba(0,0,0,0.85),inset_0_1px_0_0_rgba(255,255,255,0.12)] backdrop-blur-2xl sm:px-5">
        <div className="flex items-center justify-between gap-4">
          <a
            href={locale === 'en' ? '/en/' : '/'}
            className="group flex items-center gap-3 focus:outline-none"
            aria-label="EduFocus"
          >
            <span className="relative flex h-10 w-10 items-center justify-center rounded-xl bg-gradient-to-br from-indigo-500 via-indigo-600 to-teal-500 text-white shadow-[0_0_24px_-4px_rgba(99,102,241,0.75)] transition-transform duration-200 group-hover:scale-105">
              <GraduationCap className="h-5 w-5" aria-hidden="true" />
            </span>
            <div className="flex items-center gap-2.5">
              <span className="text-lg font-extrabold tracking-tight text-white">
                EduFocus
              </span>
              <span className="hidden rounded-full border border-indigo-400/25 bg-indigo-500/12 px-2.5 py-0.5 font-mono text-[11px] font-semibold text-indigo-200 sm:inline-flex">
                {content.projectBadge}
              </span>
            </div>
          </a>

          <nav
            className="hidden items-center gap-0.5 lg:flex"
            aria-label={locale === 'vi' ? 'Điều hướng chính' : 'Primary navigation'}
          >
            {content.items.map((item) => (
              <a
                key={item.href}
                href={item.href}
                className="whitespace-nowrap rounded-xl px-2.5 py-2 text-[13px] font-semibold text-slate-300 transition-colors hover:bg-white/[0.07] hover:text-white xl:px-3.5 xl:text-sm"
              >
                {item.label}
              </a>
            ))}
          </nav>

          <div className="hidden items-center gap-2.5 lg:flex">
            <div
              role="group"
              aria-label={locale === 'vi' ? 'Chọn ngôn ngữ' : 'Language selector'}
              className="inline-flex items-center rounded-xl border border-white/10 bg-white/[0.04] p-1"
            >
              <a
                href="/"
                lang="vi"
                aria-current={locale === 'vi' ? 'page' : undefined}
                onClick={(e) => handleLanguageClick(e, 'vi')}
                className={`rounded-lg px-2.5 py-1 text-xs font-bold transition-all ${
                  locale === 'vi'
                    ? 'bg-indigo-500 text-white shadow-sm shadow-indigo-500/40'
                    : 'text-slate-400 hover:text-white'
                }`}
              >
                VI
              </a>
              <a
                href="/en/"
                lang="en"
                aria-current={locale === 'en' ? 'page' : undefined}
                onClick={(e) => handleLanguageClick(e, 'en')}
                className={`rounded-lg px-2.5 py-1 text-xs font-bold transition-all ${
                  locale === 'en'
                    ? 'bg-indigo-500 text-white shadow-sm shadow-indigo-500/40'
                    : 'text-slate-400 hover:text-white'
                }`}
              >
                EN
              </a>
            </div>

            <a
              href="#nhom-tac-gia"
              className="inline-flex items-center gap-2 rounded-xl border border-white/12 bg-white/[0.05] px-3.5 py-2 text-xs font-bold text-slate-100 transition-all hover:border-teal-400/40 hover:bg-white/[0.1]"
            >
              <Users className="h-3.5 w-3.5 text-teal-400" aria-hidden="true" />
              <span>{content.authorsCta}</span>
            </a>

            <a
              href={EXTERNAL_LINKS.releases}
              rel="noopener noreferrer"
              className="inline-flex items-center gap-2 rounded-xl bg-gradient-to-r from-indigo-500 via-indigo-500 to-teal-500 px-4 py-2 text-xs font-bold text-white shadow-[0_0_24px_-4px_rgba(99,102,241,0.65)] transition-all hover:brightness-110"
            >
              <Download className="h-3.5 w-3.5" aria-hidden="true" />
              <span>{content.downloadCta}</span>
            </a>
          </div>

          <button
            type="button"
            onClick={() => setMobileOpen((prev) => !prev)}
            aria-expanded={mobileOpen}
            aria-controls="mobile-nav-panel"
            aria-label={content.menuLabel}
            className="inline-flex items-center justify-center rounded-xl border border-white/12 bg-white/[0.06] p-2.5 text-slate-100 lg:hidden"
          >
            {mobileOpen ? (
              <X className="h-5 w-5" aria-hidden="true" />
            ) : (
              <Menu className="h-5 w-5" aria-hidden="true" />
            )}
          </button>
        </div>

        {mobileOpen && (
          <div
            id="mobile-nav-panel"
            className="mt-3 border-t border-white/10 pt-3 lg:hidden"
          >
            <div className="grid gap-1 sm:grid-cols-2">
              {content.items.map((item) => (
                <a
                  key={item.href}
                  href={item.href}
                  onClick={() => setMobileOpen(false)}
                  className="rounded-xl px-3.5 py-2.5 text-sm font-semibold text-slate-200 hover:bg-white/[0.08]"
                >
                  {item.label}
                </a>
              ))}
            </div>

            <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-white/10 pt-3">
              <div className="inline-flex items-center rounded-xl border border-white/10 bg-white/[0.05] p-1">
                <a
                  href="/"
                  lang="vi"
                  onClick={(e) => handleLanguageClick(e, 'vi')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold ${
                    locale === 'vi' ? 'bg-indigo-500 text-white' : 'text-slate-400'
                  }`}
                >
                  Tiếng Việt
                </a>
                <a
                  href="/en/"
                  lang="en"
                  onClick={(e) => handleLanguageClick(e, 'en')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold ${
                    locale === 'en' ? 'bg-indigo-500 text-white' : 'text-slate-400'
                  }`}
                >
                  English
                </a>
              </div>

              <a
                href={EXTERNAL_LINKS.releases}
                rel="noopener noreferrer"
                className="inline-flex items-center gap-1.5 rounded-xl bg-indigo-500 px-4 py-2 text-xs font-bold text-white"
              >
                <Download className="h-3.5 w-3.5" aria-hidden="true" />
                <span>{content.downloadCta}</span>
              </a>
            </div>
          </div>
        )}
      </div>
    </header>
  );
}
