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
    <header className="sticky top-0 z-50 border-b border-[#E3E6F3]/85 bg-white/82 backdrop-blur-xl">
      <div className="mx-auto flex max-w-7xl items-center justify-between gap-4 px-4 py-3.5 sm:px-6 lg:px-8">
        <a
          href={locale === 'en' ? '/en/' : '/'}
          className="group flex items-center gap-3 focus:outline-none"
          aria-label="EduFocus"
        >
          <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-gradient-to-br from-[#4F46E5] via-[#5B5CE2] to-[#0EA5A4] text-white shadow-md shadow-[#5B5CE2]/25 transition-transform duration-200 group-hover:scale-105">
            <GraduationCap className="h-5 w-5" aria-hidden="true" />
          </span>
          <div className="flex flex-col">
            <div className="flex items-center gap-2">
              <span className="text-lg font-extrabold tracking-tight text-[#141827]">
                EduFocus
              </span>
              <span className="hidden rounded-full border border-[#5B5CE2]/20 bg-[#EEEEFF] px-2.5 py-0.5 font-mono text-[11px] font-semibold text-[#3F40B8] sm:inline-flex">
                {content.projectBadge}
              </span>
            </div>
          </div>
        </a>

        <nav
          className="hidden items-center gap-1 lg:flex"
          aria-label={locale === 'vi' ? 'Điều hướng chính' : 'Primary navigation'}
        >
          {content.items.map((item) => (
            <a
              key={item.href}
              href={item.href}
              className="rounded-lg px-3 py-2 text-[13.5px] font-semibold text-[#485068] transition-colors hover:bg-[#F1F3FA] hover:text-[#141827]"
            >
              {item.label}
            </a>
          ))}
        </nav>

        <div className="hidden items-center gap-2.5 lg:flex">
          <div
            role="group"
            aria-label={locale === 'vi' ? 'Chọn ngôn ngữ' : 'Language selector'}
            className="inline-flex items-center rounded-xl border border-[#E2E6F2] bg-[#F4F6FC] p-1"
          >
            <a
              href="/"
              lang="vi"
              aria-current={locale === 'vi' ? 'page' : undefined}
              onClick={(e) => handleLanguageClick(e, 'vi')}
              className={`rounded-lg px-2.5 py-1 text-xs font-bold transition-all ${
                locale === 'vi'
                  ? 'bg-white text-[#3F40B8] shadow-sm'
                  : 'text-[#5E667D] hover:text-[#141827]'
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
                  ? 'bg-white text-[#3F40B8] shadow-sm'
                  : 'text-[#5E667D] hover:text-[#141827]'
              }`}
            >
              EN
            </a>
          </div>

          <a
            href="#nhom-tac-gia"
            className="inline-flex items-center gap-1.5 rounded-xl border border-[#DCE0F0] bg-white px-3.5 py-2 text-xs font-bold text-[#252B42] transition-all hover:border-[#5B5CE2]/40 hover:bg-[#F7F8FD]"
          >
            <Users className="h-3.5 w-3.5 text-[#5B5CE2]" aria-hidden="true" />
            <span>{content.authorsCta}</span>
          </a>

          <a
            href={EXTERNAL_LINKS.releases}
            rel="noopener noreferrer"
            className="inline-flex items-center gap-1.5 rounded-xl bg-gradient-to-r from-[#4F46E5] to-[#5B5CE2] px-4 py-2 text-xs font-bold text-white shadow-md shadow-[#5B5CE2]/25 transition-all hover:from-[#4338CA] hover:to-[#4F46E5]"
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
          className="inline-flex items-center justify-center rounded-xl border border-[#DCE0F0] bg-white p-2.5 text-[#1E2438] lg:hidden"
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
          className="border-t border-[#E4E7F2] bg-white px-4 pb-5 pt-3 shadow-xl lg:hidden"
        >
          <div className="flex flex-col gap-1">
            {content.items.map((item) => (
              <a
                key={item.href}
                href={item.href}
                onClick={() => setMobileOpen(false)}
                className="rounded-xl px-3.5 py-2.5 text-sm font-semibold text-[#2A314A] hover:bg-[#F3F5FC]"
              >
                {item.label}
              </a>
            ))}
          </div>

          <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-[#ECEFF8] pt-4">
            <div className="inline-flex items-center rounded-xl border border-[#E2E6F2] bg-[#F4F6FC] p-1">
              <a
                href="/"
                lang="vi"
                onClick={(e) => handleLanguageClick(e, 'vi')}
                className={`rounded-lg px-3 py-1.5 text-xs font-bold ${
                  locale === 'vi' ? 'bg-white text-[#3F40B8] shadow-sm' : 'text-[#5E667D]'
                }`}
              >
                Tiếng Việt
              </a>
              <a
                href="/en/"
                lang="en"
                onClick={(e) => handleLanguageClick(e, 'en')}
                className={`rounded-lg px-3 py-1.5 text-xs font-bold ${
                  locale === 'en' ? 'bg-white text-[#3F40B8] shadow-sm' : 'text-[#5E667D]'
                }`}
              >
                English
              </a>
            </div>

            <a
              href={EXTERNAL_LINKS.releases}
              rel="noopener noreferrer"
              className="inline-flex items-center gap-1.5 rounded-xl bg-[#5B5CE2] px-4 py-2.5 text-xs font-bold text-white"
            >
              <Download className="h-3.5 w-3.5" aria-hidden="true" />
              <span>{content.downloadCta}</span>
            </a>
          </div>
        </div>
      )}
    </header>
  );
}
