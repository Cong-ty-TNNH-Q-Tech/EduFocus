import { useEffect, useState } from 'react';
import { Fingerprint } from 'lucide-react';
import type { Locale } from '../../data/macDesktopData';

export interface MacLockScreenProps {
  readonly isLocked: boolean;
  readonly locale: Locale;
  readonly wallpaperClass: string;
  readonly onUnlock: () => void;
}

export function MacLockScreen({
  isLocked,
  locale,
  wallpaperClass,
  onUnlock,
}: MacLockScreenProps) {
  const [timeStr, setTimeStr] = useState('20:00');
  const [dateStr, setDateStr] = useState(
    locale === 'vi' ? 'Thứ Sáu, 11 tháng 12' : 'Friday, December 11',
  );

  useEffect(() => {
    if (!isLocked) {
      return;
    }
    const update = () => {
      try {
        const now = new Date();
        setTimeStr(
          new Intl.DateTimeFormat(locale === 'vi' ? 'vi-VN' : 'en-US', {
            hour: '2-digit',
            minute: '2-digit',
            hour12: false,
          }).format(now),
        );
        setDateStr(
          new Intl.DateTimeFormat(locale === 'vi' ? 'vi-VN' : 'en-US', {
            weekday: 'long',
            day: 'numeric',
            month: 'long',
          }).format(now),
        );
      } catch {
        setTimeStr('20:00');
      }
    };
    update();
    const handleKey = (e: KeyboardEvent) => {
      if (e.key === 'Enter' || e.key === ' ') {
        e.preventDefault();
        onUnlock();
      }
    };
    window.addEventListener('keydown', handleKey);
    return () => window.removeEventListener('keydown', handleKey);
  }, [isLocked, locale, onUnlock]);

  if (!isLocked) {
    return null;
  }

  const isVi = locale === 'vi';

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="macOS Lock Screen"
      onClick={onUnlock}
      className={`${wallpaperClass} macos-lockscreen fixed inset-0 z-50 flex cursor-pointer select-none flex-col items-center justify-between py-14 text-center text-white`}
    >
      {/* Iconic macOS Sonoma / Sequoia Lock Screen Top Clock */}
      <div>
        <p className="text-base font-semibold capitalize text-white/90 drop-shadow">{dateStr}</p>
        <p className="mt-1 text-7xl font-extralight tracking-tight text-white drop-shadow-lg sm:text-8xl">
          {timeStr}
        </p>
      </div>

      {/* Bottom User Avatar + Touch ID Prompt */}
      <div className="flex flex-col items-center">
        <div className="flex h-16 w-16 items-center justify-center rounded-full border-2 border-white/40 bg-gradient-to-br from-indigo-500 to-teal-500 text-base font-extrabold text-white shadow-2xl">
          ĐH·TG
        </div>
        <p className="mt-2.5 text-sm font-bold tracking-tight text-white drop-shadow">
          EduFocus · Đào Duy Hưng &amp; Nguyễn Trường Giang
        </p>
        <button
          type="button"
          onClick={(e) => {
            e.stopPropagation();
            onUnlock();
          }}
          className="mt-3 inline-flex items-center gap-2 rounded-full border border-white/25 bg-slate-950/55 px-4 py-2 text-xs font-medium text-slate-100 backdrop-blur-xl transition hover:bg-white/20"
        >
          <Fingerprint className="h-4 w-4 text-cyan-300" />
          <span>
            {isVi
              ? 'Chạm Touch ID hoặc nhấn bất kỳ để mở khóa MacBook'
              : 'Click Touch ID or press Enter to unlock MacBook'}
          </span>
        </button>
      </div>
    </div>
  );
}
