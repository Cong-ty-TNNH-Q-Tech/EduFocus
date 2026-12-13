import { useEffect, useMemo, useRef, useState } from 'react';
import { CornerDownLeft, Search, X } from 'lucide-react';
import type { Locale, MacAppId, MacLocaleData } from '../../data/macDesktopData';
import { MacAppIcon } from './MacAppIcon';

export interface MacSpotlightModalProps {
  readonly isOpen: boolean;
  readonly locale: Locale;
  readonly data: MacLocaleData;
  readonly onSelectApp: (id: MacAppId) => void;
  readonly onClose: () => void;
}

interface SpotlightItem {
  readonly key: string;
  readonly appId: MacAppId;
  readonly gradientClass: string;
  readonly title: string;
  readonly subtitle: string;
  readonly category: string;
  readonly searchText: string;
}

export function MacSpotlightModal({
  isOpen,
  locale,
  data,
  onSelectApp,
  onClose,
}: MacSpotlightModalProps) {
  const [query, setQuery] = useState('');
  const inputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    if (!isOpen) {
      setQuery('');
      return;
    }
    const focusTimer = window.setTimeout(() => inputRef.current?.focus(), 20);
    const handleKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onClose();
      }
    };
    document.addEventListener('keydown', handleKey);
    return () => {
      window.clearTimeout(focusTimer);
      document.removeEventListener('keydown', handleKey);
    };
  }, [isOpen, onClose]);

  const index = useMemo<readonly SpotlightItem[]>(() => {
    const appMap = new Map(data.apps.map((a) => [a.id, a]));
    const getGradient = (id: MacAppId) =>
      appMap.get(id)?.gradientClass ?? 'from-indigo-500 via-indigo-600 to-teal-500';

    const items: SpotlightItem[] = data.apps.map((app) => ({
      key: `app-${app.id}`,
      appId: app.id,
      gradientClass: app.gradientClass,
      title: app.shortName,
      subtitle: app.windowTitle,
      category: locale === 'vi' ? 'Ứng dụng' : 'App',
      searchText: `${app.shortName} ${app.windowTitle} ${app.subtitle}`.toLowerCase(),
    }));

    for (const member of data.authorsApp.members) {
      items.push({
        key: `author-${member.id}`,
        appId: 'authors',
        gradientClass: getGradient('authors'),
        title: `${member.fullName} (${member.classLabel} ${member.className} · ${member.birthDate})`,
        subtitle: member.roleTitle,
        category: locale === 'vi' ? 'Tác giả' : 'Author',
        searchText: `${member.fullName} ${member.className} ${member.birthDate} ${member.roleTitle} ${member.bio}`.toLowerCase(),
      });
    }

    for (const feat of data.featuresApp.items) {
      items.push({
        key: `feat-${feat.id}`,
        appId: 'features',
        gradientClass: getGradient('features'),
        title: feat.title,
        subtitle: feat.metricTag,
        category: locale === 'vi' ? 'Tính năng' : 'Feature',
        searchText: `${feat.title} ${feat.summary} ${feat.metricTag}`.toLowerCase(),
      });
    }

    for (const tier of data.plansApp.tiers) {
      items.push({
        key: `plan-${tier.id}`,
        appId: 'plans',
        gradientClass: getGradient('plans'),
        title: tier.name,
        subtitle: tier.audience,
        category: locale === 'vi' ? 'Gói triển khai' : 'Plan',
        searchText: `${tier.name} ${tier.audience} ${tier.summary}`.toLowerCase(),
      });
    }

    for (const note of data.faqApp.items) {
      items.push({
        key: `faq-${note.id}`,
        appId: 'faq',
        gradientClass: getGradient('faq'),
        title: note.question,
        subtitle: note.summary,
        category: locale === 'vi' ? 'Hỏi đáp HĐ' : 'Jury Q&A',
        searchText: `${note.question} ${note.summary} ${note.detailedAnswer}`.toLowerCase(),
      });
    }

    return items;
  }, [data, locale]);

  const filtered = useMemo(() => {
    const trimmed = query.trim().toLowerCase();
    if (!trimmed) {
      return index.slice(0, 9);
    }
    return index.filter((item) => item.searchText.includes(trimmed)).slice(0, 10);
  }, [index, query]);

  if (!isOpen) {
    return null;
  }

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Spotlight Search"
      className="mac-modal-backdrop fixed inset-0 z-50 flex items-start justify-center px-4 pt-16 sm:pt-20"
      onClick={onClose}
    >
      <div
        className="macos-window animate-window-open w-full max-w-2xl overflow-hidden rounded-2xl"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="mac-divider flex items-center gap-3 border-b px-4 py-3.5">
          <Search className="mac-accent-blue h-5 w-5 shrink-0" />
          <input
            ref={inputRef}
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && filtered.length > 0) {
                onSelectApp(filtered[0].appId);
                onClose();
              }
            }}
            placeholder={data.spotlightPlaceholder}
            className="mac-text-primary w-full bg-transparent text-sm placeholder:text-slate-400 focus:outline-none sm:text-base"
          />
          <span className="mac-chip hidden shrink-0 rounded-md px-2 py-0.5 font-mono text-[10px] font-semibold sm:inline-block">
            ESC
          </span>
          <button
            type="button"
            onClick={onClose}
            aria-label={locale === 'vi' ? 'Đóng tìm kiếm' : 'Close search'}
            className="mac-chip rounded-lg p-1.5"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <div className="macos-scroll max-h-96 overflow-y-auto p-2">
          {filtered.length === 0 ? (
            <p className="mac-text-muted px-4 py-8 text-center text-sm">
              {locale === 'vi'
                ? 'Không tìm thấy mục phù hợp. Hãy thử từ khóa: Đào Duy Hưng, Nguyễn Trường Giang, Ánh mắt, E2EE...'
                : 'No matching items found. Try: Đào Duy Hưng, Nguyễn Trường Giang, Gaze, E2EE...'}
            </p>
          ) : (
            <div className="flex flex-col gap-1">
              {filtered.map((item) => (
                <button
                  key={item.key}
                  type="button"
                  onClick={() => {
                    onSelectApp(item.appId);
                    onClose();
                  }}
                  className="group flex items-center gap-3 rounded-xl px-3 py-2.5 text-left transition hover:bg-blue-600/12"
                >
                  <MacAppIcon appId={item.appId} gradientClass={item.gradientClass} size="sm" />
                  <span className="min-w-0 flex-1">
                    <span className="mac-text-primary block truncate text-sm font-semibold">
                      {item.title}
                    </span>
                    <span className="mac-text-secondary block truncate text-xs">
                      {item.subtitle}
                    </span>
                  </span>
                  <span className="mac-chip hidden shrink-0 items-center gap-1 rounded-md px-2 py-0.5 text-[10px] font-semibold sm:inline-flex">
                    <span>{item.category}</span>
                    <CornerDownLeft className="mac-accent-blue h-3 w-3" />
                  </span>
                </button>
              ))}
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
