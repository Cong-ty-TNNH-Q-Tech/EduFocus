import { Laptop, ShieldCheck, Users, X } from 'lucide-react';
import type { Locale, MacAppId } from '../../data/macDesktopData';

export interface MacAboutModalProps {
  readonly isOpen: boolean;
  readonly locale: Locale;
  readonly onOpenApp: (id: MacAppId) => void;
  readonly onClose: () => void;
}

export function MacAboutModal({
  isOpen,
  locale,
  onOpenApp,
  onClose,
}: MacAboutModalProps) {
  if (!isOpen) {
    return null;
  }

  const isVi = locale === 'vi';

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="About This MacBook"
      onClick={onClose}
      className="mac-modal-backdrop fixed inset-0 z-50 flex items-center justify-center p-4"
    >
      <div
        onClick={(e) => e.stopPropagation()}
        className="macos-window animate-window-open w-full max-w-md overflow-hidden rounded-3xl p-6 text-center"
      >
        {/* Top-left macOS Traffic Lights */}
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={onClose}
              aria-label={isVi ? 'Đóng Giới thiệu' : 'Close About'}
              className="group inline-flex h-3.5 w-3.5 items-center justify-center rounded-full border border-[#E0443E] bg-[#FF5F57] text-[#4D0000]"
            >
              <X className="h-2.5 w-2.5 opacity-0 group-hover:opacity-100" strokeWidth={3} />
            </button>
            <span className="mac-divider h-3.5 w-3.5 rounded-full border bg-slate-400/25" />
            <span className="mac-divider h-3.5 w-3.5 rounded-full border bg-slate-400/25" />
          </div>
          <span className="mac-pill-indigo rounded-full px-2.5 py-0.5 font-mono text-[10px] font-bold">
            macOS Sequoia · v2.8
          </span>
        </div>

        {/* MacBook Pro Studio Vector Emblem */}
        <div className="mac-indigo-card mx-auto mt-4 flex h-20 w-32 items-center justify-center rounded-2xl">
          <Laptop className="mac-accent-blue h-12 w-12" strokeWidth={1.6} />
        </div>

        <h2 className="mac-text-primary mt-3.5 text-xl font-extrabold tracking-tight">
          MacBook Pro · EduFocus
        </h2>
        <p className="mac-text-muted mt-0.5 text-xs font-medium">
          {isVi
            ? 'Đề tài Khoa học Kỹ thuật · Phiên bản Thuyết trình v2.8'
            : 'STEM Research Project · Jury Presentation Edition v2.8'}
        </p>

        {/* Authentic Apple System Settings Key-Value Specs List */}
        <dl className="mac-card-soft mt-4 space-y-2.5 rounded-2xl p-4 text-left text-xs">
          <div className="flex items-center justify-between gap-3">
            <dt className="mac-text-muted font-medium">Chip AI</dt>
            <dd className="mac-text-primary text-right font-semibold">
              ONNX 478-pt Gaze &amp; Yawn (RAM)
            </dd>
          </div>
          <div className="flex items-center justify-between gap-3">
            <dt className="mac-text-muted font-medium">{isVi ? 'Bảo mật' : 'Vault'}</dt>
            <dd className="mac-accent-emerald inline-flex items-center gap-1 text-right font-semibold">
              <ShieldCheck className="h-3.5 w-3.5 shrink-0" />
              <span>SQLCipher + X25519 E2EE</span>
            </dd>
          </div>
          <div className="flex items-center justify-between gap-3">
            <dt className="mac-text-muted font-medium">{isVi ? 'Ổ đĩa' : 'Startup Disk'}</dt>
            <dd className="mac-text-primary text-right font-semibold">
              Macintosh HD (Local-first)
            </dd>
          </div>
          <div className="mac-hr my-1.5 h-px" />
          <div className="flex items-center justify-between gap-3">
            <dt className="mac-text-muted font-medium">{isVi ? 'Tác giả 1' : 'Author 1'}</dt>
            <dd className="mac-accent-indigo text-right font-bold">
              Đào Duy Hưng (11B5 · 10/03/2010)
            </dd>
          </div>
          <div className="flex items-center justify-between gap-3">
            <dt className="mac-text-muted font-medium">{isVi ? 'Tác giả 2' : 'Author 2'}</dt>
            <dd className="mac-accent-teal text-right font-bold">
              Nguyễn Trường Giang (10C1 · 04/12/2011)
            </dd>
          </div>
        </dl>

        <div className="mt-5 flex justify-center gap-2">
          <button
            type="button"
            onClick={() => {
              onClose();
              onOpenApp('authors');
            }}
            className="inline-flex items-center gap-1.5 rounded-xl bg-blue-600 px-4 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-blue-500"
          >
            <Users className="h-3.5 w-3.5 shrink-0" />
            <span>{isVi ? 'Hồ sơ chi tiết nhóm tác giả...' : 'Student Authors Profile...'}</span>
          </button>
        </div>
      </div>
    </div>
  );
}
