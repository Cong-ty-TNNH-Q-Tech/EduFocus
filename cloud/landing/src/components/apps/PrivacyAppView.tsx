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
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-emerald-300">
          <ShieldCheck className="h-4 w-4" />
          <span>{content.headerKicker}</span>
        </p>
        <h1 className="mt-2 text-balance text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
          {content.headerTitle}
        </h1>
        <p className="mt-2 max-w-4xl text-sm leading-relaxed text-slate-300">
          {content.headerDesc}
        </p>

        {/* Internal Domain Routes & Bundled Offline Document References */}
        <div className="mt-4 flex flex-wrap items-center gap-2 border-t border-white/10 pt-3.5 text-xs">
          <span className="inline-flex items-center gap-1.5 font-mono text-[11px] font-semibold text-emerald-200">
            <FileCheck2 className="h-3.5 w-3.5 text-emerald-300" />
            <span>
              {locale === 'vi'
                ? 'Hồ sơ & đường dẫn nội bộ:'
                : 'Internal compliance routes:'}
            </span>
          </span>
          <a
            href={`${prefix}/privacy/`}
            className="rounded-lg border border-emerald-400/30 bg-emerald-500/12 px-2.5 py-1 font-mono text-[11px] font-semibold text-emerald-100 transition hover:bg-emerald-500/25"
          >
            {locale === 'vi' ? 'Thông báo quyền riêng tư (/privacy)' : 'Privacy Notice (/en/privacy)'}
          </a>
          <a
            href={`${prefix}/dpia/`}
            className="rounded-lg border border-cyan-400/30 bg-cyan-500/12 px-2.5 py-1 font-mono text-[11px] font-semibold text-cyan-100 transition hover:bg-cyan-500/25"
          >
            {locale === 'vi' ? 'Hồ sơ DPIA v3.0 (/dpia)' : 'DPIA v3.0 (/en/dpia)'}
          </a>
          <a
            href={`${prefix}/security/`}
            className="rounded-lg border border-indigo-400/30 bg-indigo-500/12 px-2.5 py-1 font-mono text-[11px] font-semibold text-indigo-100 transition hover:bg-indigo-500/25"
          >
            {locale === 'vi' ? 'Chính sách bảo mật (/security)' : 'Security Policy (/en/security)'}
          </a>
          <span className="rounded-lg border border-white/10 bg-slate-900/80 px-2.5 py-1 font-mono text-[11px] text-slate-300">
            {locale === 'vi'
              ? 'Bản cài đặt kèm: docs/privacy-notice.md · Liên hệ: security@edufocus.vn'
              : 'Bundled in installer: docs/privacy-notice.md · Contact: security@edufocus.vn'}
          </span>
        </div>
      </div>

      <div className="grid grid-cols-1 gap-5 xl:grid-cols-2">
        {/* Cryptographic & Privacy Commitments */}
        <section className="rounded-2xl border border-emerald-400/25 bg-slate-950/65 p-5">
          <h2 className="inline-flex items-center gap-2 text-base font-bold text-emerald-200 sm:text-lg">
            <Lock className="h-5 w-5 text-emerald-300" />
            <span>{content.commitmentsTitle}</span>
          </h2>

          <div className="mt-4 space-y-3">
            {content.commitments.map((item) => (
              <div
                key={item.title}
                className="rounded-xl border border-white/10 bg-slate-900/75 p-4"
              >
                <h3 className="text-sm font-bold text-white">{item.title}</h3>
                <p className="mt-1.5 text-xs leading-relaxed text-slate-300">{item.detail}</p>
              </div>
            ))}
          </div>
        </section>

        {/* Candid Scientific & OS Boundaries */}
        <section className="rounded-2xl border border-amber-400/25 bg-slate-950/65 p-5">
          <h2 className="inline-flex items-center gap-2 text-base font-bold text-amber-200 sm:text-lg">
            <AlertTriangle className="h-5 w-5 text-amber-300" />
            <span>{content.boundariesTitle}</span>
          </h2>

          <div className="mt-4 space-y-3">
            {content.boundaries.map((item) => (
              <div
                key={item.title}
                className="rounded-xl border border-white/10 bg-slate-900/75 p-4"
              >
                <h3 className="text-sm font-bold text-white">{item.title}</h3>
                <p className="mt-1.5 text-xs leading-relaxed text-slate-300">{item.detail}</p>
              </div>
            ))}
          </div>
        </section>
      </div>
    </div>
  );
}
