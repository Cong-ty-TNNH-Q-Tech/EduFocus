import { useEffect, useState } from 'react';
import {
  Activity,
  ArrowRight,
  Award,
  BarChart3,
  CheckCircle2,
  Cpu,
  Fingerprint,
  GraduationCap,
  Laptop,
  Lock,
  Radio,
  ShieldBan,
  ShieldCheck,
  Smartphone,
  Sparkles,
  Users,
  Video,
} from 'lucide-react';
import { EXTERNAL_LINKS, type LandingLocaleContent, type Locale } from '../data/landingContent';

interface HeroSectionProps {
  readonly locale: Locale;
  readonly content: LandingLocaleContent['hero'];
}

function formatTimer(totalSeconds: number): string {
  const hrs = Math.floor(totalSeconds / 3600);
  const mins = Math.floor((totalSeconds % 3600) / 60);
  const secs = totalSeconds % 60;
  return [hrs, mins, secs].map((v) => String(v).padStart(2, '0')).join(':');
}

export function HeroSection({ locale, content }: HeroSectionProps) {
  const [activeTab, setActiveTab] = useState<'student' | 'parent' | 'mobile'>('student');
  const [elapsedSeconds, setElapsedSeconds] = useState(5058); // 01:24:18

  useEffect(() => {
    const id = window.setInterval(() => {
      setElapsedSeconds((prev) => prev + 1);
    }, 1000);
    return () => window.clearInterval(id);
  }, []);

  const domainFeed =
    locale === 'vi'
      ? [
          { host: 'chatgpt.com', status: 'ĐÃ TẠM KHÓA', allowed: false },
          { host: 'deepseek.com', status: 'ĐÃ TẠM KHÓA', allowed: false },
          { host: 'meet.google.com', status: 'LỚP HỌC ĐANG MỞ', allowed: true },
          { host: 'wikipedia.org', status: 'CHO PHÉP TRA CỨU', allowed: true },
        ]
      : [
          { host: 'chatgpt.com', status: 'PAUSED BY SCHEDULE', allowed: false },
          { host: 'deepseek.com', status: 'PAUSED BY SCHEDULE', allowed: false },
          { host: 'meet.google.com', status: 'CLASS ALLOWLISTED', allowed: true },
          { host: 'wikipedia.org', status: 'RESEARCH ALLOWED', allowed: true },
        ];

  return (
    <section
      aria-labelledby="hero-heading"
      className="bg-cosmos-hero relative overflow-hidden pb-24 pt-12 sm:pb-32 sm:pt-16"
    >
      <div className="bg-precision-grid pointer-events-none absolute inset-0" aria-hidden="true" />

      <div className="relative mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        {/* Centered Flagship Editorial Header */}
        <div className="mx-auto max-w-4xl text-center">
          <div className="inline-flex flex-wrap items-center justify-center gap-2.5 rounded-full border border-amber-400/30 bg-amber-400/[0.08] px-4 py-1.5 shadow-[0_0_30px_-6px_rgba(251,191,36,0.3)]">
            <Award className="h-4 w-4 text-amber-300" aria-hidden="true" />
            <span className="text-xs font-extrabold tracking-wider text-amber-200">
              {content.competitionTag}
            </span>
            <span className="hidden text-white/20 sm:inline" aria-hidden="true">
              •
            </span>
            <span className="hidden font-mono text-xs font-semibold text-teal-300 sm:inline">
              {content.versionTag}
            </span>
          </div>

          <h1
            id="hero-heading"
            className="mt-7 text-4xl font-extrabold leading-[1.08] tracking-[-0.03em] sm:text-6xl lg:text-[4.2rem]"
          >
            <span className="block bg-gradient-to-b from-white via-white to-slate-300 bg-clip-text text-transparent">
              {content.titleLead}
            </span>
            <span className="mt-2 block bg-gradient-to-r from-indigo-300 via-teal-200 to-emerald-300 bg-clip-text text-transparent">
              {content.titleHighlight}
            </span>
          </h1>

          <p className="mx-auto mt-6 max-w-2xl text-base leading-relaxed text-slate-300 sm:text-lg">
            {content.subtitle}
          </p>

          {/* Student Authors Quick Spotlight Strip right in the Hero */}
          <div className="mt-7 flex flex-wrap items-center justify-center gap-3">
            <a
              href="#nhom-tac-gia"
              className="inline-flex items-center gap-2.5 rounded-full border border-indigo-400/25 bg-indigo-500/10 px-4 py-1.5 text-xs font-semibold text-indigo-100 transition-colors hover:border-indigo-400/50 hover:bg-indigo-500/20"
            >
              <span className="flex h-5 w-5 items-center justify-center rounded-full bg-indigo-500 text-[10px] font-extrabold text-white">
                ĐH
              </span>
              <span>
                <strong className="font-bold text-white">Đào Duy Hưng</strong> ·{' '}
                {locale === 'vi' ? 'Lớp 11B5' : 'Class 11B5'}
              </span>
            </a>

            <a
              href="#nhom-tac-gia"
              className="inline-flex items-center gap-2.5 rounded-full border border-teal-400/25 bg-teal-500/10 px-4 py-1.5 text-xs font-semibold text-teal-100 transition-colors hover:border-teal-400/50 hover:bg-teal-500/20"
            >
              <span className="flex h-5 w-5 items-center justify-center rounded-full bg-teal-500 text-[10px] font-extrabold text-slate-950">
                TG
              </span>
              <span>
                <strong className="font-bold text-white">Nguyễn Trường Giang</strong> ·{' '}
                {locale === 'vi' ? 'Lớp 10C1' : 'Class 10C1'}
              </span>
            </a>
          </div>

          {/* Primary Action Bar */}
          <div className="mt-9 flex flex-wrap items-center justify-center gap-4">
            <a
              href="#kien-truc"
              className="inline-flex items-center gap-2.5 rounded-2xl bg-gradient-to-r from-indigo-500 via-indigo-500 to-teal-500 px-7 py-4 text-sm font-extrabold text-white shadow-[0_0_40px_-8px_rgba(99,102,241,0.75)] transition-all hover:-translate-y-0.5 hover:brightness-110"
            >
              <Sparkles className="h-4 w-4" aria-hidden="true" />
              <span>{content.primaryCta}</span>
              <ArrowRight className="h-4 w-4" aria-hidden="true" />
            </a>

            <a
              href="#nhom-tac-gia"
              className="inline-flex items-center gap-2.5 rounded-2xl border border-white/15 bg-white/[0.06] px-6 py-4 text-sm font-bold text-white backdrop-blur-md transition-all hover:-translate-y-0.5 hover:border-white/30 hover:bg-white/[0.11]"
            >
              <Users className="h-4 w-4 text-teal-300" aria-hidden="true" />
              <span>{content.secondaryCta}</span>
            </a>

            <a
              href={EXTERNAL_LINKS.releases}
              rel="noopener noreferrer"
              className="inline-flex items-center gap-2 rounded-2xl border border-white/10 bg-transparent px-5 py-4 text-sm font-semibold text-slate-300 transition-colors hover:border-white/25 hover:text-white"
            >
              <span>{content.sourceCta}</span>
            </a>
          </div>
        </div>

        {/* Full-Width 12-Column Interactive Studio Showcase Stage */}
        <div className="relative mx-auto mt-14 max-w-6xl sm:mt-16">
          <div
            className="pointer-events-none absolute -inset-4 rounded-[2.5rem] bg-gradient-to-r from-indigo-500/20 via-teal-500/15 to-indigo-500/20 blur-2xl"
            aria-hidden="true"
          />

          <div className="stage-frame relative overflow-hidden rounded-3xl p-2 sm:p-4">
            {/* Top App Chrome + Mode Switcher */}
            <div className="flex flex-col justify-between gap-3 border-b border-white/[0.08] px-3 pb-3.5 pt-1 sm:flex-row sm:items-center">
              <div className="flex items-center gap-3">
                <div className="flex gap-1.5" aria-hidden="true">
                  <span className="h-3 w-3 rounded-full bg-rose-500/85" />
                  <span className="h-3 w-3 rounded-full bg-amber-400/85" />
                  <span className="h-3 w-3 rounded-full bg-emerald-400/85" />
                </div>
                <span className="font-mono text-xs font-medium text-slate-400">
                  EduFocus Studio v2.7 · SQLCipher Encrypted Runtime
                </span>
              </div>

              <div
                role="tablist"
                aria-label="EduFocus Interactive Product Modes"
                className="grid grid-cols-3 gap-1.5 rounded-xl border border-white/10 bg-[#070A17] p-1"
              >
                {content.simulator.tabs.map((tab) => {
                  const selected = activeTab === tab.id;
                  const Icon =
                    tab.id === 'student'
                      ? Laptop
                      : tab.id === 'parent'
                        ? BarChart3
                        : Smartphone;
                  return (
                    <button
                      key={tab.id}
                      type="button"
                      role="tab"
                      aria-selected={selected}
                      onClick={() => setActiveTab(tab.id)}
                      className={`flex items-center justify-center gap-2 rounded-lg px-3.5 py-2 text-xs font-bold transition-all ${
                        selected
                          ? 'bg-gradient-to-r from-indigo-500 to-indigo-600 text-white shadow-md shadow-indigo-500/30'
                          : 'text-slate-400 hover:bg-white/[0.05] hover:text-slate-200'
                      }`}
                    >
                      <Icon className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                      <span className="truncate">{tab.label}</span>
                    </button>
                  );
                })}
              </div>
            </div>

            {/* TAB 1: Student Workspace Desktop Mockup */}
            {activeTab === 'student' && (
              <div role="tabpanel" className="mt-4 grid gap-4 lg:grid-cols-12">
                {/* Desktop App Sidebar Replica */}
                <div className="hidden flex-col justify-between rounded-2xl border border-white/[0.07] bg-[#0B0F20] p-4 lg:col-span-3 lg:flex">
                  <div>
                    <div className="flex items-center gap-2.5 px-1">
                      <span className="flex h-8 w-8 items-center justify-center rounded-lg bg-gradient-to-br from-indigo-500 to-teal-500 text-white">
                        <GraduationCap className="h-4 w-4" aria-hidden="true" />
                      </span>
                      <div>
                        <p className="text-sm font-extrabold text-white">EduFocus</p>
                        <p className="text-[11px] text-slate-400">
                          {locale === 'vi' ? 'Không gian học tập' : 'Study Workspace'}
                        </p>
                      </div>
                    </div>

                    <div className="mt-5 space-y-1.5 text-xs font-semibold">
                      <div className="flex items-center justify-between rounded-xl bg-indigo-500/18 px-3 py-2.5 text-indigo-200 ring-1 ring-indigo-400/30">
                        <span>{locale === 'vi' ? 'Tổng quan phiên học' : 'Session Overview'}</span>
                        <span className="h-1.5 w-1.5 rounded-full bg-emerald-400" />
                      </div>
                      <div className="rounded-xl px-3 py-2 text-slate-400">
                        {locale === 'vi' ? 'Lịch bảo vệ trong tuần' : 'Weekly Schedule'}
                      </div>
                      <div className="rounded-xl px-3 py-2 text-slate-400">
                        {locale === 'vi' ? 'Cài đặt & Quyền riêng tư' : 'Privacy & Settings'}
                      </div>
                      <div className="rounded-xl px-3 py-2 text-slate-400">
                        {locale === 'vi' ? 'Về nhóm tác giả (11B5 & 10C1)' : 'Student Authors'}
                      </div>
                    </div>
                  </div>

                  <div className="rounded-xl border border-emerald-400/20 bg-emerald-500/[0.08] p-3">
                    <div className="flex items-center gap-2 text-xs font-bold text-emerald-300">
                      <Cpu className="h-3.5 w-3.5" aria-hidden="true" />
                      <span>ONNX In-RAM Pipeline</span>
                    </div>
                    <p className="mt-1 font-mono text-[11px] text-emerald-200/80">
                      1.5 FPS · 0 Bytes Written
                    </p>
                  </div>
                </div>

                {/* Main Student Dashboard Canvas */}
                <div className="space-y-4 lg:col-span-9">
                  {/* Transparency Consent Banner */}
                  <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-teal-400/25 bg-teal-500/[0.09] px-4 py-3">
                    <p className="text-sm text-teal-100">
                      <strong className="font-bold text-teal-300">
                        {content.simulator.studentView.transparencyTitle}{' '}
                      </strong>
                      {content.simulator.studentView.transparencyBody}
                    </p>
                    <span className="inline-flex shrink-0 items-center gap-1.5 rounded-full bg-emerald-400/15 px-3 py-1 font-mono text-xs font-bold text-emerald-300 ring-1 ring-emerald-400/30">
                      <ShieldCheck className="h-3.5 w-3.5" aria-hidden="true" />
                      {content.simulator.studentView.statusBadge}
                    </span>
                  </div>

                  <div className="grid gap-4 md:grid-cols-12">
                    {/* Live Ticking Study Timer Card */}
                    <div className="relative overflow-hidden rounded-2xl border border-indigo-400/30 bg-gradient-to-br from-indigo-600/35 via-[#171E42] to-teal-600/25 p-6 md:col-span-7">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <span className="font-mono text-xs font-semibold tracking-wider text-indigo-200">
                          {content.simulator.studentView.timerLabel}
                        </span>
                        <span className="inline-flex items-center gap-1.5 rounded-full border border-white/20 bg-white/10 px-3 py-1 text-xs font-semibold text-white">
                          <Video className="h-3.5 w-3.5 text-emerald-300" aria-hidden="true" />
                          {content.simulator.studentView.activeClassBadge}
                        </span>
                      </div>

                      <p className="mt-4 font-mono text-5xl font-extrabold tracking-tight text-white tabular-nums sm:text-6xl">
                        {formatTimer(elapsedSeconds)}
                      </p>

                      <p className="mt-3 text-sm text-slate-300">
                        {content.simulator.studentView.scheduleText}
                      </p>

                      <div className="mt-5 grid grid-cols-3 gap-2.5 border-t border-white/10 pt-4">
                        {content.simulator.studentView.cards.map((card) => (
                          <div key={card.label}>
                            <p className="text-xs text-slate-400">{card.label}</p>
                            <p className="mt-0.5 font-mono text-lg font-extrabold text-white tabular-nums">
                              {card.value}
                            </p>
                          </div>
                        ))}
                      </div>
                    </div>

                    {/* SVG Radial Focus Gauge + Live Domain Shield Feed */}
                    <div className="flex flex-col justify-between rounded-2xl border border-white/[0.08] bg-[#0B1022] p-5 md:col-span-5">
                      <div className="flex items-center gap-4">
                        <div className="relative flex h-20 w-20 shrink-0 items-center justify-center">
                          <svg className="h-20 w-20 -rotate-90" viewBox="0 0 80 80" aria-hidden="true">
                            <circle
                              cx="40"
                              cy="40"
                              r="33"
                              fill="none"
                              stroke="rgba(148,163,184,0.16)"
                              strokeWidth="7"
                            />
                            <circle
                              cx="40"
                              cy="40"
                              r="33"
                              fill="none"
                              stroke="#2DD4BF"
                              strokeWidth="7"
                              strokeLinecap="round"
                              strokeDasharray="207"
                              strokeDashoffset="32"
                            />
                          </svg>
                          <span className="absolute font-mono text-sm font-extrabold text-white">
                            84.5%
                          </span>
                        </div>
                        <div>
                          <p className="text-sm font-bold text-white">
                            {locale === 'vi'
                              ? 'Ước lượng tập trung trên RAM'
                              : 'In-RAM Focus Estimate'}
                          </p>
                          <p className="mt-1 text-xs text-teal-300">
                            {locale === 'vi'
                              ? 'Độ phủ camera: 88% · Độ tin cậy cao'
                              : 'Camera coverage: 88% · High confidence'}
                          </p>
                        </div>
                      </div>

                      <div className="mt-4 space-y-2 border-t border-white/[0.08] pt-3.5">
                        {domainFeed.map((item) => (
                          <div
                            key={item.host}
                            className="flex items-center justify-between rounded-lg bg-white/[0.03] px-3 py-1.5 text-xs"
                          >
                            <span className="font-mono text-slate-200">{item.host}</span>
                            <span
                              className={`inline-flex items-center gap-1 font-mono text-[10.5px] font-bold ${
                                item.allowed ? 'text-emerald-300' : 'text-amber-300'
                              }`}
                            >
                              {item.allowed ? (
                                <CheckCircle2 className="h-3 w-3" aria-hidden="true" />
                              ) : (
                                <ShieldBan className="h-3 w-3" aria-hidden="true" />
                              )}
                              {item.status}
                            </span>
                          </div>
                        ))}
                      </div>
                    </div>
                  </div>
                </div>
              </div>
            )}

            {/* TAB 2: Parent Mode Analytics */}
            {activeTab === 'parent' && (
              <div role="tabpanel" className="mt-4 grid gap-4 lg:grid-cols-12">
                <div className="rounded-2xl border border-white/[0.08] bg-[#0B1022] p-6 lg:col-span-7">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div>
                      <h3 className="text-base font-extrabold text-white">
                        {content.simulator.parentView.chartTitle}
                      </h3>
                      <p className="mt-1 text-xs text-slate-400">
                        {content.simulator.parentView.chartSubtitle}
                      </p>
                    </div>
                    <span className="inline-flex items-center gap-1.5 rounded-full bg-indigo-500/15 px-3 py-1 font-mono text-xs font-bold text-indigo-300">
                      <Lock className="h-3.5 w-3.5" aria-hidden="true" />
                      {content.simulator.parentView.statusBadge}
                    </span>
                  </div>

                  <div className="mt-8 grid grid-cols-7 items-end gap-3 px-1">
                    {content.simulator.parentView.weeklyBars.map((bar) => (
                      <div key={bar.day} className="flex flex-col items-center gap-2">
                        <span className="font-mono text-xs font-semibold text-slate-300">
                          {bar.minutes}
                        </span>
                        <div
                          className={`w-full rounded-t-xl transition-all ${bar.heightClass} ${
                            bar.active
                              ? 'bg-gradient-to-t from-indigo-500 via-indigo-400 to-teal-300 shadow-[0_0_24px_-4px_rgba(45,212,191,0.55)]'
                              : 'bg-white/[0.1] hover:bg-white/[0.18]'
                          }`}
                        />
                        <span className="text-xs font-bold text-slate-400">{bar.day}</span>
                      </div>
                    ))}
                  </div>
                </div>

                <div className="flex flex-col justify-between gap-3 rounded-2xl border border-white/[0.08] bg-[#0B1022] p-6 lg:col-span-5">
                  <div className="space-y-3">
                    {content.simulator.parentView.sessions.map((session) => (
                      <div
                        key={session.title}
                        className="rounded-xl border border-white/[0.08] bg-white/[0.03] p-4"
                      >
                        <span
                          className={`inline-block rounded-full px-2.5 py-0.5 font-mono text-[11px] font-bold ${
                            session.tone === 'good'
                              ? 'bg-emerald-500/15 text-emerald-300'
                              : 'bg-amber-500/15 text-amber-300'
                          }`}
                        >
                          {session.badge}
                        </span>
                        <p className="mt-2 text-sm font-bold text-white">{session.title}</p>
                        <p className="mt-1 text-xs leading-relaxed text-slate-400">
                          {session.meta}
                        </p>
                      </div>
                    ))}
                  </div>
                </div>
              </div>
            )}

            {/* TAB 3: Android Mobile Companion */}
            {activeTab === 'mobile' && (
              <div role="tabpanel" className="mt-4 grid gap-4 lg:grid-cols-12">
                <div className="flex flex-col justify-between rounded-2xl border border-indigo-400/25 bg-gradient-to-br from-[#131B3A] to-[#0C252E] p-6 lg:col-span-5">
                  <div>
                    <div className="flex items-center justify-between gap-2">
                      <span className="inline-flex items-center gap-1.5 rounded-full bg-teal-400/15 px-3 py-1 font-mono text-xs font-bold text-teal-300">
                        <Radio className="h-3.5 w-3.5" aria-hidden="true" />
                        {content.simulator.mobileView.streamBadge}
                      </span>
                    </div>
                    <h3 className="mt-4 text-xl font-extrabold text-white">
                      {content.simulator.mobileView.deviceName}
                    </h3>
                    <p className="mt-2 text-sm leading-relaxed text-slate-300">
                      {content.simulator.mobileView.deviceMeta}
                    </p>
                  </div>

                  <div className="mt-6 rounded-2xl border border-white/15 bg-slate-950/60 p-4">
                    <div className="flex items-center gap-3">
                      <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-indigo-500/20 text-indigo-300 ring-1 ring-indigo-400/35">
                        <Fingerprint className="h-6 w-6" aria-hidden="true" />
                      </span>
                      <div>
                        <p className="text-sm font-extrabold text-white">
                          {content.simulator.mobileView.biometricAction}
                        </p>
                        <p className="font-mono text-xs text-teal-300">
                          AndroidX BiometricPrompt · TTL 05:00
                        </p>
                      </div>
                    </div>
                  </div>
                </div>

                <div className="space-y-3 rounded-2xl border border-white/[0.08] bg-[#0B1022] p-6 lg:col-span-7">
                  <p className="font-mono text-xs font-semibold uppercase tracking-wider text-slate-400">
                    {content.simulator.mobileView.headerTitle}
                  </p>
                  {content.simulator.mobileView.events.map((ev) => (
                    <div
                      key={ev.title}
                      className="rounded-xl border border-white/[0.07] bg-white/[0.03] p-4"
                    >
                      <div className="flex items-center gap-2.5">
                        <span className="rounded-md bg-indigo-500/20 px-2 py-0.5 font-mono text-xs font-bold text-indigo-300">
                          {ev.time}
                        </span>
                        <p className="text-sm font-bold text-white">{ev.title}</p>
                      </div>
                      <p className="mt-1.5 font-mono text-xs text-slate-400">{ev.detail}</p>
                    </div>
                  ))}
                </div>
              </div>
            )}

            {/* Stage Footer Caption */}
            <div className="mt-3.5 flex flex-wrap items-center justify-between gap-2 px-2 text-xs text-slate-400">
              <span className="flex items-center gap-2">
                <Activity className="h-3.5 w-3.5 text-teal-400" aria-hidden="true" />
                <span>{content.juryNote}</span>
              </span>
            </div>
          </div>
        </div>

        {/* 4 Monumental Engineering Proof Pillars */}
        <div className="mx-auto mt-14 grid max-w-6xl gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {content.metrics.map((metric) => (
            <div
              key={metric.label}
              className="glass-surface glass-surface-hover rounded-2xl p-6"
            >
              <p className="bg-gradient-to-r from-white via-indigo-200 to-teal-200 bg-clip-text font-mono text-3xl font-extrabold tracking-tight text-transparent">
                {metric.value}
              </p>
              <p className="mt-2 text-base font-bold text-white">{metric.label}</p>
              <p className="mt-1.5 text-sm leading-relaxed text-slate-400">
                {metric.detail}
              </p>
            </div>
          ))}
        </div>
      </div>
    </section>
  );
}
