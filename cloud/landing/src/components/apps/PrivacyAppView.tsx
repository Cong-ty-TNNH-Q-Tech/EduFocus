import { AlertTriangle, FileCheck2, Lock, ShieldCheck } from 'lucide-react';
import type { Locale, MacLocaleData } from '../../data/macDesktopData';

export interface PrivacyAppViewProps {
  readonly locale: Locale;
  readonly content: MacLocaleData['privacyApp'];
}

export function PrivacyAppView({ locale, content }: PrivacyAppViewProps) {
  const prefix = locale === 'en' ? '/en' : '';
  return (
    <div className="space-y-6">
      {/* macOS System Settings -> Privacy & Security Header */}
      <div className="mac-card rounded-3xl p-5 sm:p-6">
        <span className="mac-pill-emerald inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
          <ShieldCheck className="h-3.5 w-3.5 shrink-0" />
          <span>{content.headerKicker}</span>
        </span>
        <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold tracking-tight sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mac-text-secondary mt-2 max-w-4xl text-sm leading-relaxed">
          {content.headerDesc}
        </p>

        {/* Internal Domain Routes & Bundled Offline Document References */}
        <div className="mac-divider mt-4 flex flex-wrap items-center gap-2 border-t pt-3.5 text-xs">
          <span className="mac-accent-emerald inline-flex items-center gap-1.5 font-mono text-[11px] font-bold">
            <FileCheck2 className="h-3.5 w-3.5 shrink-0" />
            <span>
              {locale === 'vi'
                ? 'Hồ sơ & đường dẫn nội bộ:'
                : 'Internal compliance routes:'}
            </span>
          </span>
          <a
            href={`${prefix}/privacy/`}
            className="mac-pill-emerald rounded-lg px-2.5 py-1 font-mono text-[11px] font-semibold transition hover:brightness-105"
          >
            {locale === 'vi' ? 'Thông báo quyền riêng tư (/privacy)' : 'Privacy Notice (/en/privacy)'}
          </a>
          <a
            href={`${prefix}/dpia/`}
            className="mac-pill-cyan rounded-lg px-2.5 py-1 font-mono text-[11px] font-semibold transition hover:brightness-105"
          >
            {locale === 'vi' ? 'Hồ sơ DPIA v3.0 (/dpia)' : 'DPIA v3.0 (/en/dpia)'}
          </a>
          <a
            href={`${prefix}/security/`}
            className="mac-pill-indigo rounded-lg px-2.5 py-1 font-mono text-[11px] font-semibold transition hover:brightness-105"
          >
            {locale === 'vi' ? 'Chính sách bảo mật (/security)' : 'Security Policy (/en/security)'}
          </a>
          <span className="mac-chip rounded-lg px-2.5 py-1 font-mono text-[11px]">
            {locale === 'vi'
              ? 'Bản cài đặt kèm: docs/privacy-notice.md · Liên hệ: security@edufocus.vn'
              : 'Bundled in installer: docs/privacy-notice.md · Contact: security@edufocus.vn'}
          </span>
        </div>
      </div>

      <div className="grid grid-cols-1 gap-5 xl:grid-cols-2">
        {/* Cryptographic & Privacy Commitments */}
        <section className="mac-teal-card rounded-3xl p-5">
          <h2 className="mac-accent-emerald inline-flex items-center gap-2 text-base font-bold sm:text-lg">
            <Lock className="h-5 w-5 shrink-0" />
            <span>{content.commitmentsTitle}</span>
          </h2>

          <div className="mt-4 space-y-3">
            {content.commitments.map((item) => (
              <div key={item.title} className="mac-card rounded-2xl p-4">
                <h3 className="mac-text-primary text-sm font-bold">{item.title}</h3>
                <p className="mac-text-secondary mt-1.5 text-xs leading-relaxed">{item.detail}</p>
              </div>
            ))}
          </div>
        </section>

        {/* Candid Scientific & OS Boundaries */}
        <section className="mac-card rounded-3xl p-5">
          <h2 className="mac-accent-amber inline-flex items-center gap-2 text-base font-bold sm:text-lg">
            <AlertTriangle className="h-5 w-5 shrink-0" />
            <span>{content.boundariesTitle}</span>
          </h2>

          <div className="mt-4 space-y-3">
            {content.boundaries.map((item) => (
              <div key={item.title} className="mac-card-soft rounded-2xl p-4">
                <h3 className="mac-text-primary text-sm font-bold">{item.title}</h3>
                <p className="mac-text-secondary mt-1.5 text-xs leading-relaxed">{item.detail}</p>
              </div>
            ))}
          </div>
        </section>
      </div>
    </div>
  );
}
