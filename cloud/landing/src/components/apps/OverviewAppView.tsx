import { useEffect, useState } from 'react';
import {
  Activity,
  Camera,
  CheckCircle2,
  Clock,
  Eye,
  Fingerprint,
  Info,
  Layers,
  MonitorSmartphone,
  ScanEye,
  ShieldCheck,
  Smartphone,
  Sparkles,
  Users,
} from 'lucide-react';
import type { Locale, MacAppId, MacLocaleData } from '../../data/macDesktopData';

export interface OverviewAppViewProps {
  readonly locale: Locale;
  readonly content: MacLocaleData['overviewApp'];
  readonly onOpenApp: (id: MacAppId) => void;
}

type SimTab = 'student' | 'parent' | 'mobile';

export function OverviewAppView({ locale, content, onOpenApp }: OverviewAppViewProps) {
  const [activeTab, setActiveTab] = useState<SimTab>('student');
  const [elapsedSeconds, setElapsedSeconds] = useState<number>(42 * 60 + 18);
  const [snapshotUnlocked, setSnapshotUnlocked] = useState<boolean>(false);

  useEffect(() => {
    const timer = window.setInterval(() => {
      setElapsedSeconds((prev) => (prev >= 89 * 60 + 59 ? 42 * 60 : prev + 1));
    }, 1000);
    return () => window.clearInterval(timer);
  }, []);

  const hours = String(Math.floor(elapsedSeconds / 3600)).padStart(2, '0');
  const mins = String(Math.floor((elapsedSeconds % 3600) / 60)).padStart(2, '0');
  const secs = String(elapsedSeconds % 60).padStart(2, '0');

  return (
    <div className="space-y-6">
      {/* Hero Banner inside EduFocus Studio Window */}
      <div className="rounded-2xl border border-white/12 bg-gradient-to-br from-indigo-950/75 via-slate-900/80 to-teal-950/60 p-5 sm:p-6">
        <div className="flex flex-wrap items-center gap-2">
          <span className="inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full border border-cyan-400/35 bg-cyan-500/15 px-3 py-1 font-mono text-[11px] font-bold tracking-wide text-cyan-200">
            <Sparkles className="h-3.5 w-3.5 shrink-0 text-cyan-300" />
            <span>{content.competitionPill}</span>
          </span>
          <span className="inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-full border border-emerald-400/30 bg-emerald-500/15 px-2.5 py-1 font-mono text-[11px] font-medium text-emerald-200">
            <ShieldCheck className="h-3.5 w-3.5 shrink-0 text-emerald-300" />
            <span>Local-first · SQLCipher · WSS · E2EE</span>
          </span>
        </div>

        <h1 className="mt-3.5 text-2xl font-extrabold tracking-tight text-white sm:text-3xl lg:text-[2.2rem] lg:leading-[1.2]">
          <span className="block max-w-4xl text-balance">{content.headline}</span>
          <span className="macos-hero-accent mt-1.5 block max-w-4xl bg-gradient-to-r from-cyan-300 via-indigo-300 to-teal-200 bg-clip-text text-lg font-bold text-transparent sm:text-xl">
            {content.headlineAccent}
          </span>
        </h1>

        <p className="mt-3 max-w-4xl text-sm leading-relaxed text-slate-200 sm:text-base">
          {content.lead}
        </p>

        {/* Quick App Launch Buttons */}
        <div className="mt-5 flex flex-wrap gap-2.5">
          <button
            type="button"
            onClick={() => onOpenApp('authors')}
            className="inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl bg-gradient-to-r from-indigo-500 to-blue-600 px-4 py-2.5 text-xs font-bold text-white shadow-lg shadow-indigo-950/50 transition hover:brightness-110 sm:text-sm"
          >
            <Users className="h-4 w-4 shrink-0" />
            <span>{content.openAuthorsBtn}</span>
          </button>
          <button
            type="button"
            onClick={() => onOpenApp('features')}
            className="inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl border border-cyan-400/40 bg-cyan-500/15 px-4 py-2.5 text-xs font-semibold text-cyan-100 transition hover:bg-cyan-500/25 sm:text-sm"
          >
            <ScanEye className="h-4 w-4 shrink-0 text-cyan-300" />
            <span>{content.openFeaturesBtn}</span>
          </button>
          <button
            type="button"
            onClick={() => onOpenApp('architecture')}
            className="inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl border border-white/16 bg-white/8 px-4 py-2.5 text-xs font-semibold text-slate-100 transition hover:bg-white/15 sm:text-sm"
          >
            <Layers className="h-4 w-4 shrink-0 text-violet-300" />
            <span>{content.openArchitectureBtn}</span>
          </button>
        </div>
      </div>

      {/* Interactive 3-Mode Live Product Simulator */}
      <div className="rounded-2xl border border-white/14 bg-slate-950/55 p-4 sm:p-5">
        {/* Segmented macOS Control Bar */}
        <div
          role="tablist"
          aria-label={locale === 'vi' ? 'Chế độ mô phỏng sản phẩm' : 'Product simulator mode'}
          className="grid grid-cols-1 gap-2 rounded-xl border border-white/10 bg-slate-900/80 p-1.5 sm:grid-cols-3"
        >
          {content.simulatorTabs.map((tab) => {
            const selected = activeTab === tab.id;
            return (
              <button
                key={tab.id}
                type="button"
                role="tab"
                aria-selected={selected}
                onClick={() => setActiveTab(tab.id)}
                className={`flex items-center justify-between rounded-lg px-3 py-2 text-left transition ${
                  selected
                    ? 'bg-indigo-500/35 text-white ring-1 ring-indigo-400/50'
                    : 'text-slate-300 hover:bg-white/8 hover:text-white'
                }`}
              >
                <span className="text-xs font-bold sm:text-sm">{tab.label}</span>
                <span className="rounded bg-slate-950/70 px-1.5 py-0.5 font-mono text-[10px] text-cyan-300">
                  {tab.tag}
                </span>
              </button>
            );
          })}
        </div>

        {/* Tab 1: Student Workspace Simulator */}
        {activeTab === 'student' ? (
          <div className="mt-4 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-emerald-400/25 bg-emerald-500/10 px-3.5 py-2.5">
              <div className="flex items-center gap-2">
                <span className="h-2.5 w-2.5 rounded-full bg-emerald-400 shadow-[0_0_8px_#34d399]" />
                <span className="font-mono text-xs font-bold text-emerald-200">
                  {content.studentSim.status}
                </span>
              </div>
              <span className="inline-flex items-center gap-1.5 rounded-full border border-cyan-400/30 bg-cyan-500/15 px-2.5 py-0.5 text-[11px] font-medium text-cyan-200">
                <Camera className="h-3.5 w-3.5" />
                <span>{content.studentSim.classTag}</span>
              </span>
            </div>

            <p className="text-xs leading-relaxed text-slate-300 sm:text-sm">
              {content.studentSim.notice}
            </p>

            <div className="grid grid-cols-1 items-center gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)]">
              {/* Live Session Timer + Radial SVG Iris Gaze Gauge */}
              <div className="flex items-center justify-between gap-4 rounded-2xl border border-white/10 bg-slate-900/75 p-4">
                <div>
                  <p className="inline-flex items-center gap-1.5 font-mono text-[10px] font-bold tracking-wider text-slate-400">
                    <Clock className="h-3.5 w-3.5 text-indigo-300" />
                    <span>{content.studentSim.timerCaption}</span>
                  </p>
                  <p className="mt-1.5 font-mono text-3xl font-extrabold tracking-tight text-white sm:text-4xl">
                    {hours}:{mins}:{secs}
                  </p>
                  <p className="mt-1 font-mono text-[11px] text-emerald-300">
                    ONNX 478-pt Iris + MAR · RAM-only
                  </p>
                </div>

                {/* SVG Ring using pure SVG presentation attributes (zero inline style="") */}
                <div className="relative flex h-24 w-24 shrink-0 items-center justify-center">
                  <svg viewBox="0 0 88 88" className="h-24 w-24 -rotate-90" aria-hidden="true">
                    <circle
                      cx="44"
                      cy="44"
                      r="36"
                      fill="none"
                      stroke="currentColor"
                      className="text-slate-400/25"
                      strokeWidth="7"
                    />
                    <circle
                      cx="44"
                      cy="44"
                      r="36"
                      fill="none"
                      stroke="#2dd4bf"
                      strokeWidth="7"
                      strokeLinecap="round"
                      strokeDasharray="226"
                      strokeDashoffset="31"
                    />
                  </svg>
                  <div className="absolute inset-0 flex flex-col items-center justify-center text-center">
                    <Eye className="h-4 w-4 text-teal-300" />
                    <span className="font-mono text-xs font-extrabold text-white">86.4%</span>
                  </div>
                </div>
              </div>

              {/* 3 Physiological & Protection Telemetry Cards */}
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                {content.studentSim.metrics.map((m) => (
                  <div
                    key={m.label}
                    className="rounded-xl border border-white/10 bg-slate-900/70 p-3.5"
                  >
                    <p className="text-[11px] font-medium text-slate-300">{m.label}</p>
                    <p className="mt-1.5 font-mono text-xl font-extrabold text-white">{m.value}</p>
                    <p className="mt-1 text-[11px] leading-snug text-cyan-300">{m.sub}</p>
                  </div>
                ))}
              </div>
            </div>
          </div>
        ) : null}

        {/* Tab 2: Parent Mode SQLCipher Analytics Simulator */}
        {activeTab === 'parent' ? (
          <div className="mt-4 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-sm font-bold text-white sm:text-base">
                  {content.parentSim.chartTitle}
                </h2>
                <p className="mt-0.5 text-xs text-slate-300">{content.parentSim.chartNote}</p>
              </div>
              <span className="inline-flex items-center gap-1 rounded-full border border-indigo-400/30 bg-indigo-500/15 px-2.5 py-1 font-mono text-[11px] text-indigo-200">
                <Activity className="h-3.5 w-3.5" />
                <span>SQLCipher AES-256</span>
              </span>
            </div>

            {/* 7-Day Bar Chart using static Tailwind v4 height tokens */}
            <div className="grid grid-cols-7 items-end gap-2 rounded-xl border border-white/10 bg-slate-900/75 px-3 pb-3 pt-6 sm:gap-3 sm:px-5">
              {content.parentSim.days.map((d) => (
                <div key={d.day} className="flex flex-col items-center gap-1.5">
                  <span className="font-mono text-[10px] font-semibold text-slate-300">
                    {d.mins}
                  </span>
                  <div
                    className={`w-full max-w-10 rounded-t-lg transition ${d.heightClass} ${
                      d.peak
                        ? 'bg-gradient-to-t from-indigo-500 to-cyan-300 shadow-[0_0_16px_rgba(45,212,191,0.35)]'
                        : 'bg-gradient-to-t from-indigo-600/60 to-indigo-400/80'
                    }`}
                  />
                  <span className="font-mono text-[11px] font-bold text-slate-200">{d.day}</span>
                </div>
              ))}
            </div>

            {/* Session Logs with Camera Coverage Context */}
            <div className="grid grid-cols-1 gap-2.5 md:grid-cols-2">
              {content.parentSim.logs.map((log) => (
                <div
                  key={log.title}
                  className="rounded-xl border border-white/10 bg-slate-900/70 p-3.5"
                >
                  <div className="flex items-start justify-between gap-2">
                    <p className="text-xs font-bold text-white">{log.title}</p>
                    <span
                      className={`shrink-0 rounded-full px-2 py-0.5 font-mono text-[10px] font-semibold ${
                        log.tone === 'emerald'
                          ? 'border border-emerald-400/30 bg-emerald-500/15 text-emerald-200'
                          : 'border border-amber-400/30 bg-amber-500/15 text-amber-200'
                      }`}
                    >
                      {log.pill}
                    </span>
                  </div>
                  <p className="mt-1.5 text-xs leading-relaxed text-slate-300">{log.detail}</p>
                </div>
              ))}
            </div>
          </div>
        ) : null}

        {/* Tab 3: Android Parent Companion App Simulator (WSS + E2EE Live Snapshot) */}
        {activeTab === 'mobile' ? (
          <div className="mt-4 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-indigo-400/25 bg-indigo-500/10 px-3.5 py-2.5">
              <div className="flex items-center gap-2">
                <Smartphone className="h-4 w-4 text-cyan-300" />
                <div>
                  <p className="text-xs font-bold text-white">{content.mobileSim.deviceTitle}</p>
                  <p className="text-[11px] text-slate-300">{content.mobileSim.deviceSub}</p>
                </div>
              </div>
              <span className="rounded-full border border-cyan-400/30 bg-cyan-500/15 px-2.5 py-0.5 font-mono text-[10px] font-semibold text-cyan-200">
                {content.mobileSim.badge}
              </span>
            </div>

            <div className="flex flex-wrap gap-2.5">
              <button
                type="button"
                onClick={() => setSnapshotUnlocked((v) => !v)}
                className="inline-flex items-center gap-2 rounded-xl bg-gradient-to-r from-teal-500 to-cyan-600 px-3.5 py-2 text-xs font-bold text-white shadow transition hover:brightness-110"
              >
                <MonitorSmartphone className="h-4 w-4" />
                <span>{content.mobileSim.snapshotAction}</span>
              </button>
              <button
                type="button"
                onClick={() => onOpenApp('privacy')}
                className="inline-flex items-center gap-2 rounded-xl border border-white/15 bg-white/8 px-3.5 py-2 text-xs font-semibold text-slate-100 transition hover:bg-white/15"
              >
                <Fingerprint className="h-4 w-4 text-indigo-300" />
                <span>{content.mobileSim.toggleAction}</span>
              </button>
            </div>

            {snapshotUnlocked ? (
              <div className="rounded-xl border border-teal-400/35 bg-teal-950/45 p-3.5">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="inline-flex items-center gap-1.5 font-mono text-xs font-bold text-teal-200">
                    <CheckCircle2 className="h-4 w-4 text-teal-300" />
                    <span>
                      {locale === 'vi'
                        ? 'Mô phỏng Xem nhanh E2EE (X25519 + AES-256-GCM · FLAG_SECURE · Tự xóa 120s)'
                        : 'Simulated E2EE Live Check (X25519 + AES-256-GCM · FLAG_SECURE · 120s Purge)'}
                    </span>
                  </span>
                  <span className="rounded bg-slate-950/80 px-2 py-0.5 font-mono text-[10px] text-amber-300">
                    Burn-on-Read HTTP 200 → Deleted
                  </span>
                </div>
                <p className="mt-1.5 text-xs text-slate-200">
                  {locale === 'vi'
                    ? 'Màn hình hiện tại: Visual Studio Code + Google Meet · Webcam: Học sinh đang ngồi học bình thường (Ánh mắt hướng tâm màn hình) · Đã hiện Toast minh bạch trên máy tính con.'
                    : 'Active Screen: Visual Studio Code + Google Meet · Webcam: Student seated attentively at desk (Centered gaze) · Transparent toast displayed on student PC.'}
                </p>
              </div>
            ) : null}

            <div className="space-y-2">
              {content.mobileSim.feed.map((item) => (
                <div
                  key={`${item.time}-${item.text}`}
                  className="flex items-start gap-3 rounded-xl border border-white/10 bg-slate-900/70 p-3"
                >
                  <span className="rounded-md bg-indigo-500/20 px-2 py-0.5 font-mono text-[11px] font-bold text-indigo-200">
                    {item.time}
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="text-xs font-semibold text-white">{item.text}</p>
                    <p className="mt-0.5 text-[11px] text-slate-300">{item.sub}</p>
                  </div>
                </div>
              ))}
            </div>
          </div>
        ) : null}

        {/* Candid Synthetic Telemetry Disclosure */}
        <div className="mt-4 flex items-start gap-2 rounded-xl border border-white/10 bg-white/5 px-3 py-2 text-[11px] text-slate-300">
          <Info className="mt-0.5 h-3.5 w-3.5 shrink-0 text-cyan-300" />
          <p>{content.syntheticNote}</p>
        </div>
      </div>
    </div>
  );
}
