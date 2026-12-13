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
      <div className="mac-card flex flex-wrap items-center justify-between gap-3 rounded-3xl p-5 sm:p-6">
        <div>
          <p className="mac-text-muted inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest">
            <Trash2 className="mac-accent-rose h-4 w-4 shrink-0" />
            <span>MACOS TRASH</span>
          </p>
          <h1 className="mac-text-primary mt-1.5 text-xl font-extrabold sm:text-2xl">
            {isVi
              ? 'Thùng rác — Các rào cản học tập đã được EduFocus loại bỏ'
              : 'Trash — Study Distractions Eliminated by EduFocus'}
          </h1>
        </div>

        <button
          type="button"
          onClick={() => onOpenApp('overview')}
          className="inline-flex items-center gap-1.5 rounded-xl bg-blue-600 px-4 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-blue-500"
        >
          <Sparkles className="h-3.5 w-3.5 shrink-0" />
          <span>{isVi ? 'Mở EduFocus Studio' : 'Open EduFocus Studio'}</span>
        </button>
      </div>

      <div className="space-y-2.5">
        {discardedItems.map((item) => (
          <div key={item.name} className="mac-card flex items-start gap-3 rounded-2xl p-4">
            <FileX2 className="mac-accent-rose mt-0.5 h-5 w-5 shrink-0" />
            <div className="min-w-0 flex-1">
              <p className="mac-text-muted font-mono text-xs font-bold line-through">
                {item.name}
              </p>
              <p className="mac-accent-emerald mt-1 inline-flex items-center gap-1.5 text-xs font-medium">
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
