import { CheckCircle2, FileX2, Sparkles, Trash2 } from 'lucide-react';
import type { Locale, MacAppId } from '../../data/macDesktopData';

export interface MacTrashViewProps {
  readonly locale: Locale;
  readonly onOpenApp: (id: MacAppId) => void;
}

export function MacTrashView({ locale, onOpenApp }: MacTrashViewProps) {
  const isVi = locale === 'vi';

  const discardedItems = isVi
    ? [
        {
          name: 'Lam_dung_Chatbot_AI_giai_bai_ho.pkg',
          reason: 'Đã tạm khóa thông minh trong khung giờ tự học bởi EduFocusProtection',
        },
        {
          name: 'Xao_nhang_mang_xa_hoi_dem_khuya.log',
          reason: 'Đã được thay thế bằng thói quen tự học tập trung & nhắc nghỉ ngáp mỏi hợp lý',
        },
        {
          name: 'Phan_mem_giam_sat_quay_len_xam_pham_rieng_tu.exe',
          reason: 'Đã loại bỏ nhờ kiến trúc AI trên RAM & Xem nhanh E2EE có thông báo minh bạch',
        },
      ]
    : [
        {
          name: 'Overreliance_On_Homework_Chatbots.pkg',
          reason: 'Paused on schedule during active self-study blocks by EduFocusProtection',
        },
        {
          name: 'Late_Night_Social_Distraction.log',
          reason: 'Replaced with structured focus blocks and physiological yawn/fatigue reminders',
        },
        {
          name: 'Covert_Stealth_Spyware_Surveillance.exe',
          reason: 'Eliminated via RAM-only Gaze AI & Burn-on-Read E2EE with transparent student toast',
        },
      ];

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-white/12 bg-slate-950/55 p-5">
        <div>
          <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-slate-400">
            <Trash2 className="h-4 w-4 text-rose-300" />
            <span>MACOS TRASH</span>
          </p>
          <h1 className="mt-1.5 text-xl font-extrabold text-white sm:text-2xl">
            {isVi
              ? 'Thùng rác — Các rào cản học tập đã được EduFocus loại bỏ'
              : 'Trash — Study Distractions Eliminated by EduFocus'}
          </h1>
        </div>

        <button
          type="button"
          onClick={() => onOpenApp('overview')}
          className="inline-flex items-center gap-1.5 rounded-xl bg-indigo-500 px-3.5 py-2 text-xs font-bold text-white transition hover:bg-indigo-400"
        >
          <Sparkles className="h-3.5 w-3.5" />
          <span>{isVi ? 'Mở EduFocus Studio' : 'Open EduFocus Studio'}</span>
        </button>
      </div>

      <div className="space-y-2.5">
        {discardedItems.map((item) => (
          <div
            key={item.name}
            className="flex items-start gap-3 rounded-xl border border-white/10 bg-slate-950/60 p-4"
          >
            <FileX2 className="mt-0.5 h-5 w-5 shrink-0 text-rose-400" />
            <div className="min-w-0 flex-1">
              <p className="font-mono text-xs font-bold text-slate-200 line-through">
                {item.name}
              </p>
              <p className="mt-1 inline-flex items-center gap-1.5 text-xs text-emerald-300">
                <CheckCircle2 className="h-3.5 w-3.5 shrink-0" />
                <span>{item.reason}</span>
              </p>
            </div>
          </div>
        ))}
      </div>
    </div>
  );
}
