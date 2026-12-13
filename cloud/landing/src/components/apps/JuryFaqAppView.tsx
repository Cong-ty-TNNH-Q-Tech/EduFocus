import { useState } from 'react';
import { BookOpenCheck, ChevronDown, FileText, Sparkles } from 'lucide-react';
import type { MacLocaleData } from '../../data/macDesktopData';

export interface JuryFaqAppViewProps {
  readonly content: MacLocaleData['faqApp'];
}

export function JuryFaqAppView({ content }: JuryFaqAppViewProps) {
  const [selectedId, setSelectedId] = useState<string>(content.items[0]?.id ?? 'novelty');
  const activeNote =
    content.items.find((n) => n.id === selectedId) ?? content.items[0];

  return (
    <div className="space-y-5">
      {/* Header */}
      <div className="mac-card rounded-3xl p-5 sm:p-6">
        <span className="mac-pill-amber inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wider">
          <BookOpenCheck className="h-3.5 w-3.5 shrink-0" />
          <span>{content.headerKicker}</span>
        </span>
        <h1 className="mac-text-primary mt-3 text-balance text-2xl font-extrabold tracking-tight sm:text-3xl">
          {content.headerTitle}
        </h1>
      </div>

      {/* Mobile & Tablet Inline Expandable Accordion (< 1024px — expands answer directly beneath tapped question) */}
      <div className="space-y-2.5 lg:hidden">
        {content.items.map((note) => {
          const expanded = note.id === activeNote?.id;
          return (
            <div key={`mobile-faq-${note.id}`} className="mac-card overflow-hidden rounded-3xl">
              <button
                type="button"
                onClick={() => setSelectedId(note.id)}
                aria-expanded={expanded}
                className="flex w-full items-start justify-between gap-3 p-4 text-left"
              >
                <div className="min-w-0 flex-1">
                  <span className="mac-accent-amber font-mono text-[10px] font-bold">
                    {note.category}
                  </span>
                  <p className="mac-text-primary mt-1 text-sm font-extrabold leading-snug">
                    {note.question}
                  </p>
                </div>
                <ChevronDown
                  className={`mac-text-muted mt-1 h-4 w-4 shrink-0 transition ${
                    expanded ? 'rotate-180' : ''
                  }`}
                />
              </button>

              {expanded ? (
                <div className="mac-divider space-y-3 border-t px-4 pb-4 pt-3">
                  <div className="rounded-2xl border border-amber-500/30 bg-amber-500/10 p-3.5">
                    <p className="mac-text-primary inline-flex items-start gap-2 text-xs font-semibold">
                      <Sparkles className="mac-accent-amber mt-0.5 h-4 w-4 shrink-0" />
                      <span>{note.summary}</span>
                    </p>
                  </div>
                  <p className="mac-text-secondary text-xs leading-relaxed sm:text-sm">
                    {note.detailedAnswer}
                  </p>
                </div>
              ) : null}
            </div>
          );
        })}
      </div>

      {/* Desktop macOS Notes Two-Pane Layout (>= 1024px) */}
      <div className="mac-card hidden overflow-hidden rounded-3xl lg:grid lg:grid-cols-[296px_minmax(0,1fr)]">
        {/* Left Notes List Pane */}
        <div className="mac-card-soft mac-divider border-b p-3 lg:border-b-0 lg:border-r">
          <p className="mac-text-muted px-2 pb-2 font-mono text-[10px] font-bold tracking-widest uppercase">
            {content.notesListLabel}
          </p>
          <div className="space-y-1.5">
            {content.items.map((note) => {
              const selected = note.id === activeNote?.id;
              return (
                <button
                  key={note.id}
                  type="button"
                  onClick={() => setSelectedId(note.id)}
                  aria-pressed={selected}
                  className={`w-full rounded-2xl p-3 text-left transition ${
                    selected
                      ? 'bg-amber-500/18 ring-1 ring-amber-500/45'
                      : 'hover:bg-slate-500/10'
                  }`}
                >
                  <span className="mac-accent-amber font-mono text-[10px] font-bold">
                    {note.category}
                  </span>
                  <p className="mac-text-primary mt-1 line-clamp-2 text-xs font-bold leading-snug">
                    {note.question}
                  </p>
                  <p className="mac-text-muted mt-1 line-clamp-1 text-[11px]">{note.summary}</p>
                </button>
              );
            })}
          </div>
        </div>

        {/* Right Active Note Document Pane */}
        {activeNote ? (
          <article className="p-5 sm:p-7">
            <span className="mac-pill-amber inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 font-mono text-[11px] font-bold">
              <FileText className="h-3.5 w-3.5 shrink-0" />
              <span>{activeNote.category}</span>
            </span>

            <h2 className="mac-text-primary mt-3 text-lg font-extrabold leading-snug sm:text-xl">
              {activeNote.question}
            </h2>

            <div className="mt-4 rounded-2xl border border-amber-500/30 bg-amber-500/10 p-4">
              <p className="mac-text-primary inline-flex items-start gap-2 text-xs font-semibold sm:text-sm">
                <Sparkles className="mac-accent-amber mt-0.5 h-4 w-4 shrink-0" />
                <span>{activeNote.summary}</span>
              </p>
            </div>

            <p className="mac-text-secondary mt-4 text-sm leading-relaxed sm:text-base">
              {activeNote.detailedAnswer}
            </p>
          </article>
        ) : null}
      </div>
    </div>
  );
}
