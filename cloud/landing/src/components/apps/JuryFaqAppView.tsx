import { useState } from 'react';
import { BookOpenCheck, FileText, Sparkles } from 'lucide-react';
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
      <div className="rounded-2xl border border-white/12 bg-slate-950/50 p-5">
        <p className="inline-flex items-center gap-1.5 font-mono text-xs font-bold tracking-widest text-amber-300">
          <BookOpenCheck className="h-4 w-4" />
          <span>{content.headerKicker}</span>
        </p>
        <h1 className="mt-2 text-balance text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
          {content.headerTitle}
        </h1>
      </div>

      {/* macOS Notes Two-Pane Layout */}
      <div className="grid grid-cols-1 overflow-hidden rounded-2xl border border-white/14 bg-slate-950/65 lg:grid-cols-[290px_minmax(0,1fr)]">
        {/* Left Notes List Pane */}
        <div className="border-b border-white/10 bg-slate-950/75 p-3 lg:border-b-0 lg:border-r">
          <p className="px-2 pb-2 font-mono text-[10px] font-bold tracking-widest text-slate-400">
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
                  className={`w-full rounded-xl p-3 text-left transition ${
                    selected
                      ? 'bg-amber-400/20 text-white ring-1 ring-amber-300/45'
                      : 'text-slate-300 hover:bg-white/8 hover:text-white'
                  }`}
                >
                  <span className="font-mono text-[10px] font-bold text-amber-300">
                    {note.category}
                  </span>
                  <p className="mt-1 line-clamp-2 text-xs font-bold leading-snug text-white">
                    {note.question}
                  </p>
                  <p className="mt-1 line-clamp-1 text-[11px] text-slate-400">{note.summary}</p>
                </button>
              );
            })}
          </div>
        </div>

        {/* Right Active Note Document Pane */}
        {activeNote ? (
          <article className="p-5 sm:p-7">
            <div className="flex items-center gap-2">
              <FileText className="h-4 w-4 text-amber-300" />
              <span className="font-mono text-xs font-bold text-amber-300">
                {activeNote.category}
              </span>
            </div>

            <h2 className="mt-2.5 text-lg font-extrabold leading-snug text-white sm:text-xl">
              {activeNote.question}
            </h2>

            <div className="mt-4 rounded-xl border border-amber-300/30 bg-amber-400/10 p-3.5">
              <p className="inline-flex items-start gap-2 text-xs font-semibold text-amber-100 sm:text-sm">
                <Sparkles className="mt-0.5 h-4 w-4 shrink-0 text-amber-300" />
                <span>{activeNote.summary}</span>
              </p>
            </div>

            <p className="mt-4 text-sm leading-relaxed text-slate-200 sm:text-base">
              {activeNote.detailedAnswer}
            </p>
          </article>
        ) : null}
      </div>
    </div>
  );
}
