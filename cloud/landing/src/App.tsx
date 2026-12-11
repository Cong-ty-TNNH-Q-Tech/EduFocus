import { useEffect, useState } from 'react';
import { LANDING_CONTENT, type Locale } from './data/landingContent';
import { Navbar } from './components/Navbar';
import { HeroSection } from './components/HeroSection';
import { AuthorsSection } from './components/AuthorsSection';
import { ProblemMatrixSection } from './components/ProblemMatrixSection';
import { ArchitectureSection } from './components/ArchitectureSection';
import { FeaturesBentoSection } from './components/FeaturesBentoSection';
import { WorkflowSection } from './components/WorkflowSection';
import { PrivacyEthicsSection } from './components/PrivacyEthicsSection';
import { FaqSection } from './components/FaqSection';
import { ClosingShowcaseSection } from './components/ClosingShowcaseSection';
import { Footer } from './components/Footer';

export interface AppProps {
  readonly initialLocale?: Locale;
}

export function App({ initialLocale = 'vi' }: AppProps) {
  const [locale, setLocale] = useState<Locale>(initialLocale);
  const content = LANDING_CONTENT[locale];

  useEffect(() => {
    document.documentElement.lang = locale;
    document.title = content.metaTitle;
  }, [locale, content.metaTitle]);

  const handleSelectLocale = (next: Locale) => {
    if (next === locale) {
      return;
    }
    setLocale(next);
    if (typeof window !== 'undefined') {
      const targetPath = next === 'en' ? '/en/' : '/';
      const hash = window.location.hash ?? '';
      window.history.replaceState(null, '', `${targetPath}${hash}`);
    }
  };

  return (
    <div className="min-h-screen flex flex-col bg-[#050814] text-slate-100">
      <a
        href="#main-content"
        className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-[100] focus:rounded-xl focus:bg-indigo-500 focus:px-4 focus:py-2.5 focus:text-xs focus:font-bold focus:text-white focus:shadow-lg"
      >
        {content.skipLink}
      </a>

      <Navbar
        locale={locale}
        content={content.nav}
        onSelectLocale={handleSelectLocale}
      />

      <main id="main-content" className="flex-1">
        <HeroSection locale={locale} content={content.hero} />
        <AuthorsSection content={content.authors} />
        <FeaturesBentoSection content={content.features} />
        <ArchitectureSection locale={locale} content={content.architecture} />
        <ProblemMatrixSection content={content.problem} />
        <WorkflowSection content={content.workflow} />
        <PrivacyEthicsSection content={content.privacy} />
        <FaqSection content={content.faq} />
        <ClosingShowcaseSection locale={locale} />
      </main>

      <Footer
        locale={locale}
        content={content.footer}
        authors={content.authors.members}
        privacyDocs={content.privacy.docLinks}
      />
    </div>
  );
}
