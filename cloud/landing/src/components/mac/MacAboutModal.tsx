import { Laptop, X } from 'lucide-react';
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
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4 backdrop-blur-sm"
    >
      <div
        onClick={(e) => e.stopPropagation()}
        className="macos-window animate-window-open w-full max-w-sm overflow-hidden rounded-2xl p-5 text-center"
      >
        {/* Top-left macOS Traffic Lights */}
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={onClose}
            aria-label={isVi ? 'Đóng Giới thiệu' : 'Close About'}
            className="group inline-flex h-3.5 w-3.5 items-center justify-center rounded-full border border-[#E0443E] bg-[#FF5F57] text-[#4D0000]"
          >
            <X className="h-2.5 w-2.5 opacity-0 group-hover:opacity-100" strokeWidth={3} />
          </button>
          <span className="h-3.5 w-3.5 rounded-full bg-white/15" />
          <span className="h-3.5 w-3.5 rounded-full bg-white/15" />
        </div>

        {/* MacBook Pro Vector Illustration */}
        <div className="mx-auto mt-3 flex h-20 w-28 items-center justify-center rounded-2xl border border-white/15 bg-gradient-to-br from-indigo-500/30 via-slate-900 to-teal-500/30 shadow-inner">
          <Laptop className="h-12 w-12 text-cyan-300" strokeWidth={1.6} />
        </div>

        <h2 className="mt-3.5 text-xl font-extrabold tracking-tight text-white">
          MacBook Pro · EduFocus
        </h2>
        <p className="text-xs font-medium text-slate-400">
          {isVi ? 'Đề tài Khoa học Kỹ thuật · Phiên bản v2.8' : 'STEM Research Project · Edition v2.8'}
        </p>

        {/* Authentic Apple Key-Value Specs List */}
        <dl className="mt-4 space-y-2 rounded-xl border border-white/10 bg-slate-950/55 p-3.5 text-left text-xs">
          <div className="flex justify-between gap-3">
            <dt className="text-slate-400">Chip AI</dt>
            <dd className="text-right font-semibold text-white">ONNX 478-pt Gaze &amp; Yawn (RAM)</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-slate-400">{isVi ? 'Bảo mật' : 'Vault'}</dt>
            <dd className="text-right font-semibold text-emerald-300">SQLCipher + X25519 E2EE</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-slate-400">{isVi ? 'Ổ đĩa' : 'Startup Disk'}</dt>
            <dd className="text-right font-semibold text-white">Macintosh HD (Local-first)</dd>
          </div>
          <div className="my-1 h-px bg-white/10" />
          <div className="flex justify-between gap-3">
            <dt className="text-slate-400">{isVi ? 'Tác giả 1' : 'Author 1'}</dt>
            <dd className="text-right font-bold text-cyan-200">Đào Duy Hưng (11B5 · 10/03/2010)</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-slate-400">{isVi ? 'Tác giả 2' : 'Author 2'}</dt>
            <dd className="text-right font-bold text-cyan-200">
              Nguyễn Trường Giang (10C1 · 04/12/2011)
            </dd>
          </div>
        </dl>

        <div className="mt-4 flex justify-center gap-2">
          <button
            type="button"
            onClick={() => {
              onClose();
              onOpenApp('authors');
            }}
            className="rounded-lg bg-white/14 px-3.5 py-1.5 text-xs font-semibold text-white ring-1 ring-white/20 transition hover:bg-white/25"
          >
            {isVi ? 'Hồ sơ chi tiết nhóm tác giả...' : 'Student Authors Profile...'}
          </button>
        </div>
      </div>
    </div>
  );
}
