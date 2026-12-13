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
      <div className="mac-hero-card rounded-3xl p-5 sm:p-6">
        <div className="flex flex-wrap items-center gap-2">
          <span className="mac-pill-cyan inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full px-3 py-1 font-mono text-[11px] font-bold tracking-wide">
            <Sparkles className="h-3.5 w-3.5 shrink-0" />
            <span>{content.competitionPill}</span>
          </span>
          <span className="mac-pill-emerald inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-full px-2.5 py-1 font-mono text-[11px] font-semibold">
            <ShieldCheck className="h-3.5 w-3.5 shrink-0" />
            <span>Local-first · SQLCipher · WSS · E2EE</span>
          </span>
        </div>

        <h1 className="mac-text-primary mt-3.5 text-2xl font-extrabold tracking-tight sm:text-3xl lg:text-[2.15rem] lg:leading-[1.2]">
          <span className="block max-w-4xl text-balance">{content.headline}</span>
          <span className="macos-hero-accent mt-1.5 block max-w-4xl bg-clip-text text-lg font-bold text-transparent sm:text-xl">
            {content.headlineAccent}
          </span>
        </h1>

        <p className="mac-text-secondary mt-3 max-w-4xl text-sm leading-relaxed sm:text-base">
          {content.lead}
        </p>

        {/* Quick App Launch Buttons */}
        <div className="mt-5 flex flex-wrap gap-2.5">
          <button
            type="button"
            onClick={() => onOpenApp('authors')}
            className="inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl bg-gradient-to-r from-blue-600 to-indigo-600 px-4 py-2.5 text-xs font-bold text-white shadow-md transition hover:brightness-110 sm:text-sm"
          >
            <Users className="h-4 w-4 shrink-0" />
            <span>{content.openAuthorsBtn}</span>
          </button>
          <button
            type="button"
            onClick={() => onOpenApp('features')}
            className="mac-chip inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl px-4 py-2.5 text-xs font-semibold sm:text-sm"
          >
            <ScanEye className="mac-accent-teal h-4 w-4 shrink-0" />
            <span>{content.openFeaturesBtn}</span>
          </button>
          <button
            type="button"
            onClick={() => onOpenApp('architecture')}
            className="mac-chip inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl px-4 py-2.5 text-xs font-semibold sm:text-sm"
          >
            <Layers className="mac-accent-violet h-4 w-4 shrink-0" />
            <span>{content.openArchitectureBtn}</span>
          </button>
        </div>
      </div>

      {/* Interactive 3-Mode Live Product Simulator */}
      <div className="mac-card rounded-3xl p-4 sm:p-5">
        {/* Segmented macOS Control Bar */}
        <div
          role="tablist"
          aria-label={locale === 'vi' ? 'Chế độ mô phỏng sản phẩm' : 'Product simulator mode'}
          className="mac-segmented grid grid-cols-1 gap-1.5 rounded-2xl p-1.5 sm:grid-cols-3"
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
                className={`flex items-center justify-between gap-2 rounded-xl px-3.5 py-2 text-left ${
                  selected ? 'mac-segmented-item-active' : 'mac-segmented-item'
                }`}
              >
                <span className="text-xs font-bold sm:text-sm">{tab.label}</span>
                <span className="mac-pill-cyan shrink-0 rounded-md px-1.5 py-0.5 font-mono text-[10px] font-bold">
                  {tab.tag}
                </span>
              </button>
            );
          })}
        </div>

        {/* Tab 1: Student Workspace Simulator */}
        {activeTab === 'student' ? (
          <div className="mt-4 space-y-4">
            <div className="mac-teal-card flex flex-wrap items-center justify-between gap-2 rounded-2xl px-4 py-2.5">
              <div className="flex items-center gap-2">
                <span className="h-2.5 w-2.5 rounded-full bg-emerald-500 shadow-[0_0_8px_#10b981]" />
                <span className="mac-accent-emerald font-mono text-xs font-bold">
                  {content.studentSim.status}
                </span>
              </div>
              <span className="mac-pill-cyan inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-[11px] font-semibold">
                <Camera className="h-3.5 w-3.5 shrink-0" />
                <span>{content.studentSim.classTag}</span>
              </span>
            </div>

            <p className="mac-text-secondary text-xs leading-relaxed sm:text-sm">
              {content.studentSim.notice}
            </p>

            <div className="grid grid-cols-1 items-stretch gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)]">
              {/* Live Session Timer + Radial SVG Iris Gaze Gauge */}
              <div className="mac-card-soft flex items-center justify-between gap-4 rounded-2xl p-4">
                <div>
                  <p className="mac-text-muted inline-flex items-center gap-1.5 font-mono text-[10px] font-bold tracking-wider uppercase">
                    <Clock className="mac-accent-indigo h-3.5 w-3.5 shrink-0" />
                    <span>{content.studentSim.timerCaption}</span>
                  </p>
                  <p className="mac-text-primary mt-1.5 font-mono text-3xl font-extrabold tracking-tight sm:text-4xl">
                    {hours}:{mins}:{secs}
                  </p>
                  <p className="mac-accent-emerald mt-1 font-mono text-[11px] font-semibold">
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
                      stroke="#14b8a6"
                      strokeWidth="7"
                      strokeLinecap="round"
                      strokeDasharray="226"
                      strokeDashoffset="31"
                    />
                  </svg>
                  <div className="absolute inset-0 flex flex-col items-center justify-center text-center">
                    <Eye className="mac-accent-teal h-4 w-4" />
                    <span className="mac-text-primary font-mono text-xs font-extrabold">
                      86.4%
                    </span>
                  </div>
                </div>
              </div>

              {/* 3 Physiological & Protection Telemetry Cards */}
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                {content.studentSim.metrics.map((m) => (
                  <div
                    key={m.label}
                    className="mac-card-soft flex flex-col justify-between rounded-2xl p-3.5"
                  >
                    <p className="mac-text-muted text-[11px] font-semibold">{m.label}</p>
                    <p className="mac-text-primary mt-1.5 font-mono text-xl font-extrabold">
                      {m.value}
                    </p>
                    <p className="mac-accent-teal mt-1 text-[11px] font-medium leading-snug">
                      {m.sub}
                    </p>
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
                <h2 className="mac-text-primary text-sm font-bold sm:text-base">
                  {content.parentSim.chartTitle}
                </h2>
                <p className="mac-text-secondary mt-0.5 text-xs">{content.parentSim.chartNote}</p>
              </div>
              <span className="mac-pill-indigo inline-flex items-center gap-1 rounded-full px-2.5 py-1 font-mono text-[11px] font-bold">
                <Activity className="h-3.5 w-3.5 shrink-0" />
                <span>SQLCipher AES-256</span>
              </span>
            </div>

            {/* 7-Day Bar Chart using static Tailwind v4 height tokens */}
            <div className="mac-card-soft grid grid-cols-7 items-end gap-2 rounded-2xl px-3 pb-3.5 pt-6 sm:gap-3 sm:px-5">
              {content.parentSim.days.map((d) => (
                <div key={d.day} className="flex flex-col items-center gap-1.5">
                  <span className="mac-text-muted font-mono text-[10px] font-semibold">
                    {d.mins}
                  </span>
                  <div
                    className={`w-full max-w-10 rounded-t-lg transition ${d.heightClass} ${
                      d.peak
                        ? 'bg-gradient-to-t from-blue-600 to-teal-400 shadow-md'
                        : 'bg-gradient-to-t from-indigo-500/75 to-blue-400/85'
                    }`}
                  />
                  <span className="mac-text-primary font-mono text-[11px] font-bold">{d.day}</span>
                </div>
              ))}
            </div>

            {/* Session Logs with Camera Coverage Context */}
            <div className="grid grid-cols-1 gap-2.5 md:grid-cols-2">
              {content.parentSim.logs.map((log) => (
                <div key={log.title} className="mac-card-soft rounded-2xl p-3.5">
                  <div className="flex items-start justify-between gap-2">
                    <p className="mac-text-primary text-xs font-bold">{log.title}</p>
                    <span
                      className={`shrink-0 rounded-full px-2 py-0.5 font-mono text-[10px] font-bold ${
                        log.tone === 'emerald' ? 'mac-pill-emerald' : 'mac-pill-amber'
                      }`}
                    >
                      {log.pill}
                    </span>
                  </div>
                  <p className="mac-text-secondary mt-1.5 text-xs leading-relaxed">{log.detail}</p>
                </div>
              ))}
            </div>
          </div>
        ) : null}

        {/* Tab 3: Android Parent Companion App Simulator (WSS + E2EE Live Snapshot) */}
        {activeTab === 'mobile' ? (
          <div className="mt-4 space-y-4">
            <div className="mac-indigo-card flex flex-wrap items-center justify-between gap-2 rounded-2xl px-4 py-3">
              <div className="flex items-center gap-2.5">
                <Smartphone className="mac-accent-blue h-4 w-4 shrink-0" />
                <div>
                  <p className="mac-text-primary text-xs font-bold">
                    {content.mobileSim.deviceTitle}
                  </p>
                  <p className="mac-text-secondary text-[11px]">{content.mobileSim.deviceSub}</p>
                </div>
              </div>
              <span className="mac-pill-cyan rounded-full px-2.5 py-0.5 font-mono text-[10px] font-bold">
                {content.mobileSim.badge}
              </span>
            </div>

            <div className="flex flex-wrap gap-2.5">
              <button
                type="button"
                onClick={() => setSnapshotUnlocked((v) => !v)}
                className="inline-flex items-center gap-2 rounded-xl bg-gradient-to-r from-teal-600 to-cyan-600 px-3.5 py-2 text-xs font-bold text-white shadow-sm transition hover:brightness-110"
              >
                <MonitorSmartphone className="h-4 w-4 shrink-0" />
                <span>{content.mobileSim.snapshotAction}</span>
              </button>
              <button
                type="button"
                onClick={() => onOpenApp('privacy')}
                className="mac-chip inline-flex items-center gap-2 rounded-xl px-3.5 py-2 text-xs font-semibold"
              >
                <Fingerprint className="mac-accent-indigo h-4 w-4 shrink-0" />
                <span>{content.mobileSim.toggleAction}</span>
              </button>
            </div>

            {snapshotUnlocked ? (
              <div className="mac-teal-card rounded-2xl p-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="mac-accent-teal inline-flex items-center gap-1.5 font-mono text-xs font-bold">
                    <CheckCircle2 className="h-4 w-4 shrink-0" />
                    <span>
                      {locale === 'vi'
                        ? 'Mô phỏng Xem nhanh E2EE (X25519 + AES-256-GCM · FLAG_SECURE · Tự xóa 120s)'
                        : 'Simulated E2EE Live Check (X25519 + AES-256-GCM · FLAG_SECURE · 120s Purge)'}
                    </span>
                  </span>
                  <span className="mac-pill-amber rounded-md px-2 py-0.5 font-mono text-[10px] font-bold">
                    Burn-on-Read HTTP 200 → Deleted
                  </span>
                </div>
                <p className="mac-text-secondary mt-1.5 text-xs leading-relaxed">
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
                  className="mac-card-soft flex items-start gap-3 rounded-2xl p-3"
                >
                  <span className="mac-pill-indigo shrink-0 rounded-md px-2 py-0.5 font-mono text-[11px] font-bold">
                    {item.time}
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="mac-text-primary text-xs font-semibold">{item.text}</p>
                    <p className="mac-text-secondary mt-0.5 text-[11px]">{item.sub}</p>
                  </div>
                </div>
              ))}
            </div>
          </div>
        ) : null}

        {/* Candid Synthetic Telemetry Disclosure */}
        <div className="mac-card-soft mt-4 flex items-start gap-2 rounded-xl px-3.5 py-2.5 text-[11px]">
          <Info className="mac-accent-blue mt-0.5 h-3.5 w-3.5 shrink-0" />
          <p className="mac-text-secondary">{content.syntheticNote}</p>
        </div>
      </div>
    </div>
  );
}
