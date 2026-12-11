import { useState } from 'react';
import {
  ArrowRight,
  BarChart3,
  CheckCircle2,
  Fingerprint,
  Laptop,
  Lock,
  Radio,
  ShieldCheck,
  Smartphone,
  Sparkles,
  Users,
  Video,
} from 'lucide-react';
import { EXTERNAL_LINKS, type LandingLocaleContent } from '../data/landingContent';

interface HeroSectionProps {
  readonly content: LandingLocaleContent['hero'];
}

export function HeroSection({ content }: HeroSectionProps) {
  const [activeTab, setActiveTab] = useState<'student' | 'parent' | 'mobile'>('student');

  return (
    <section
      aria-labelledby="hero-heading"
      className="bg-aurora-canvas relative overflow-hidden border-b border-[#E3E7F4] pb-16 pt-10 sm:pb-24 sm:pt-14"
    >
      <div className="bg-research-grid pointer-events-none absolute inset-0" aria-hidden="true" />

      <div className="relative mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="grid items-start gap-12 lg:grid-cols-12 lg:gap-10">
          {/* Left Editorial Pitch Column */}
          <div className="lg:col-span-6 lg:pt-2">
            <div className="inline-flex flex-wrap items-center gap-2 rounded-full border border-[#5B5CE2]/25 bg-white/90 px-3.5 py-1.5 shadow-sm">
              <span className="inline-flex h-2 w-2 rounded-full bg-[#12B76A]" aria-hidden="true" />
              <span className="text-[11.5px] font-extrabold tracking-wide text-[#3B3CB8]">
                {content.competitionTag}
              </span>
              <span className="hidden text-[#C8CEE2] sm:inline" aria-hidden="true">
                |
              </span>
              <span className="hidden font-mono text-[11px] font-semibold text-[#0D8A89] sm:inline">
                {content.versionTag}
              </span>
            </div>

            <h1
              id="hero-heading"
              className="mt-6 text-3xl font-extrabold leading-[1.16] tracking-tight text-[#121629] sm:text-5xl lg:text-[2.9rem]"
            >
              {content.titleLead}{' '}
              <span className="bg-gradient-to-r from-[#4A4BD8] via-[#5B5CE2] to-[#0D9488] bg-clip-text text-transparent">
                {content.titleHighlight}
              </span>
            </h1>

            <p className="mt-5 max-w-2xl text-base leading-relaxed text-[#4A526A] sm:text-[17px]">
              {content.subtitle}
            </p>

            <div className="mt-8 flex flex-wrap items-center gap-3.5">
              <a
                href="#kien-truc"
                className="inline-flex items-center gap-2 rounded-2xl bg-gradient-to-r from-[#4A4BD8] via-[#5B5CE2] to-[#4F46E5] px-6 py-3.5 text-sm font-bold text-white shadow-lg shadow-[#5B5CE2]/28 transition-all hover:-translate-y-0.5 hover:shadow-xl hover:shadow-[#5B5CE2]/35"
              >
                <Sparkles className="h-4 w-4" aria-hidden="true" />
                <span>{content.primaryCta}</span>
                <ArrowRight className="h-4 w-4" aria-hidden="true" />
              </a>

              <a
                href="#nhom-tac-gia"
                className="inline-flex items-center gap-2 rounded-2xl border border-[#D7DCEE] bg-white px-5 py-3.5 text-sm font-bold text-[#1D2338] shadow-sm transition-all hover:-translate-y-0.5 hover:border-[#5B5CE2]/45 hover:text-[#3B3CB8]"
              >
                <Users className="h-4 w-4 text-[#0EA5A4]" aria-hidden="true" />
                <span>{content.secondaryCta}</span>
              </a>

              <a
                href={EXTERNAL_LINKS.releases}
                rel="noopener noreferrer"
                className="inline-flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-bold text-[#49516B] underline decoration-[#C7CEE4] underline-offset-4 transition-colors hover:text-[#3B3CB8]"
              >
                <span>{content.sourceCta}</span>
              </a>
            </div>

            <div className="mt-6 rounded-2xl border border-[#E1E5F4] bg-white/80 px-4 py-3 text-xs leading-relaxed text-[#555E78]">
              <span className="font-bold text-[#262D45]">● </span>
              {content.juryNote}
            </div>
          </div>

          {/* Right Interactive 3-Mode Simulator Showcase */}
          <div className="lg:col-span-6">
            <div className="shadow-showcase rounded-3xl border border-[#DCE1F2] bg-white/95 p-3 sm:p-4">
              {/* Simulator Mode Switcher */}
              <div
                role="tablist"
                aria-label="EduFocus Interactive Product Modes"
                className="grid grid-cols-3 gap-1.5 rounded-2xl bg-[#F1F3FA] p-1.5"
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
                      className={`flex flex-col items-start rounded-xl px-3 py-2.5 text-left transition-all ${
                        selected
                          ? 'bg-white text-[#141827] shadow-sm ring-1 ring-[#5B5CE2]/20'
                          : 'text-[#5A627A] hover:bg-white/60 hover:text-[#141827]'
                      }`}
                    >
                      <span className="flex items-center gap-1.5 text-xs font-bold">
                        <Icon
                          className={`h-3.5 w-3.5 ${
                            selected ? 'text-[#5B5CE2]' : 'text-[#76809B]'
                          }`}
                          aria-hidden="true"
                        />
                        <span className="truncate">{tab.label}</span>
                      </span>
                      <span className="mt-0.5 font-mono text-[10px] text-[#7A829C]">
                        {tab.platform}
                      </span>
                    </button>
                  );
                })}
              </div>

              {/* Panel 1: Student Workspace */}
              {activeTab === 'student' && (
                <div
                  role="tabpanel"
                  className="mt-3.5 overflow-hidden rounded-2xl border border-[#E3E7F4] bg-[#F8F9FE]"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2 border-b border-[#E5E8F4] bg-white px-4 py-2.5">
                    <div className="flex items-center gap-2">
                      <span className="flex gap-1.5" aria-hidden="true">
                        <span className="h-2.5 w-2.5 rounded-full bg-[#F97066]" />
                        <span className="h-2.5 w-2.5 rounded-full bg-[#FDB022]" />
                        <span className="h-2.5 w-2.5 rounded-full bg-[#32D583]" />
                      </span>
                      <span className="text-xs font-semibold text-[#475069]">
                        {content.simulator.studentView.windowTitle}
                      </span>
                    </div>
                    <span className="inline-flex items-center gap-1.5 rounded-full bg-[#ECFDF3] px-2.5 py-0.5 font-mono text-[10.5px] font-bold text-[#067647]">
                      <ShieldCheck className="h-3.5 w-3.5" aria-hidden="true" />
                      {content.simulator.studentView.statusBadge}
                    </span>
                  </div>

                  <div className="space-y-3.5 p-4">
                    <div className="rounded-xl border border-[#CFE9E7] bg-[#ECFDFB] px-3.5 py-2.5 text-xs leading-relaxed text-[#134E4A]">
                      <strong className="font-bold">
                        {content.simulator.studentView.transparencyTitle}{' '}
                      </strong>
                      {content.simulator.studentView.transparencyBody}
                    </div>

                    <div className="rounded-2xl bg-gradient-to-br from-[#4D4EE0] via-[#635EE8] to-[#0E9494] p-5 text-white shadow-md">
                      <div className="flex flex-wrap items-start justify-between gap-3">
                        <div>
                          <p className="font-mono text-[10.5px] font-semibold tracking-wider text-white/80">
                            {content.simulator.studentView.timerLabel}
                          </p>
                          <p className="mt-1 font-mono text-4xl font-extrabold tracking-tight tabular-nums">
                            {content.simulator.studentView.timerValue}
                          </p>
                          <p className="mt-1.5 text-xs text-white/85">
                            {content.simulator.studentView.scheduleText}
                          </p>
                        </div>
                        <span className="inline-flex items-center gap-1.5 rounded-full border border-white/25 bg-white/15 px-3 py-1 text-xs font-semibold backdrop-blur-sm">
                          <Video className="h-3.5 w-3.5 text-[#8CFFC1]" aria-hidden="true" />
                          {content.simulator.studentView.activeClassBadge}
                        </span>
                      </div>
                    </div>

                    <div className="grid gap-2.5 sm:grid-cols-3">
                      {content.simulator.studentView.cards.map((card) => (
                        <div
                          key={card.label}
                          className="rounded-xl border border-[#E4E8F5] bg-white p-3.5"
                        >
                          <p className="text-[11.5px] font-semibold text-[#606882]">
                            {card.label}
                          </p>
                          <p className="mt-1 font-mono text-xl font-extrabold text-[#141827] tabular-nums">
                            {card.value}
                          </p>
                          <p className="mt-1 text-[11px] text-[#0D8A89]">{card.sub}</p>
                        </div>
                      ))}
                    </div>
                  </div>
                </div>
              )}

              {/* Panel 2: Parent Mode Analytics */}
              {activeTab === 'parent' && (
                <div
                  role="tabpanel"
                  className="mt-3.5 overflow-hidden rounded-2xl border border-[#E3E7F4] bg-[#F8F9FE]"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2 border-b border-[#E5E8F4] bg-white px-4 py-2.5">
                    <span className="text-xs font-semibold text-[#475069]">
                      {content.simulator.parentView.windowTitle}
                    </span>
                    <span className="inline-flex items-center gap-1 rounded-full bg-[#EEEEFF] px-2.5 py-0.5 font-mono text-[10.5px] font-bold text-[#3F40B8]">
                      <Lock className="h-3 w-3" aria-hidden="true" />
                      {content.simulator.parentView.statusBadge}
                    </span>
                  </div>

                  <div className="space-y-3.5 p-4">
                    <div className="rounded-xl border border-[#E4E8F5] bg-white p-4">
                      <div className="flex items-baseline justify-between gap-2">
                        <h3 className="text-xs font-extrabold text-[#181D31]">
                          {content.simulator.parentView.chartTitle}
                        </h3>
                      </div>
                      <p className="mt-0.5 text-[11px] text-[#5F6780]">
                        {content.simulator.parentView.chartSubtitle}
                      </p>

                      <div className="mt-4 grid grid-cols-7 items-end gap-2 pt-2">
                        {content.simulator.parentView.weeklyBars.map((bar) => (
                          <div key={bar.day} className="flex flex-col items-center gap-1.5">
                            <span className="font-mono text-[10px] font-semibold text-[#5E667D]">
                              {bar.minutes}
                            </span>
                            <div
                              className={`w-full rounded-t-lg transition-all ${bar.heightClass} ${
                                bar.active
                                  ? 'bg-gradient-to-t from-[#4B4CD9] to-[#0EA5A4]'
                                  : 'bg-[#DCE1F7]'
                              }`}
                            />
                            <span className="text-[11px] font-bold text-[#3A4158]">
                              {bar.day}
                            </span>
                          </div>
                        ))}
                      </div>
                    </div>

                    <div className="space-y-2">
                      {content.simulator.parentView.sessions.map((session) => (
                        <div
                          key={session.title}
                          className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-[#E4E8F5] bg-white px-3.5 py-2.5"
                        >
                          <div>
                            <p className="text-xs font-bold text-[#181D31]">{session.title}</p>
                            <p className="mt-0.5 text-[11px] text-[#5D657E]">{session.meta}</p>
                          </div>
                          <span
                            className={`rounded-full px-2.5 py-1 font-mono text-[10.5px] font-bold ${
                              session.tone === 'good'
                                ? 'bg-[#ECFDF3] text-[#067647]'
                                : 'bg-[#FFFAEB] text-[#B54708]'
                            }`}
                          >
                            {session.badge}
                          </span>
                        </div>
                      ))}
                    </div>
                  </div>
                </div>
              )}

              {/* Panel 3: Android Companion App */}
              {activeTab === 'mobile' && (
                <div
                  role="tabpanel"
                  className="mt-3.5 overflow-hidden rounded-2xl border border-[#242C4C] bg-[#0F1428] text-white"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2 border-b border-white/10 bg-white/5 px-4 py-2.5">
                    <span className="text-xs font-semibold text-white/90">
                      {content.simulator.mobileView.headerTitle}
                    </span>
                    <span className="inline-flex items-center gap-1.5 rounded-full bg-[#0EA5A4]/20 px-2.5 py-0.5 font-mono text-[10.5px] font-bold text-[#5EEAD4]">
                      <Radio className="h-3 w-3" aria-hidden="true" />
                      {content.simulator.mobileView.streamBadge}
                    </span>
                  </div>

                  <div className="space-y-3.5 p-4">
                    <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-white/12 bg-gradient-to-r from-[#232B52] to-[#173A47] p-4">
                      <div>
                        <p className="text-sm font-extrabold text-white">
                          {content.simulator.mobileView.deviceName}
                        </p>
                        <p className="mt-1 text-[11.5px] text-white/75">
                          {content.simulator.mobileView.deviceMeta}
                        </p>
                      </div>
                      <span className="inline-flex items-center gap-1.5 rounded-xl bg-white px-3 py-2 text-xs font-extrabold text-[#1E243B]">
                        <Fingerprint className="h-4 w-4 text-[#5B5CE2]" aria-hidden="true" />
                        {content.simulator.mobileView.biometricAction}
                      </span>
                    </div>

                    <div className="space-y-2">
                      {content.simulator.mobileView.events.map((ev) => (
                        <div
                          key={ev.title}
                          className="rounded-xl border border-white/10 bg-white/5 px-3.5 py-2.5"
                        >
                          <div className="flex items-center gap-2">
                            <span className="rounded bg-[#5B5CE2]/30 px-1.5 py-0.5 font-mono text-[10px] font-bold text-[#C7D2FE]">
                              {ev.time}
                            </span>
                            <p className="text-xs font-bold text-white/95">{ev.title}</p>
                          </div>
                          <p className="mt-1 font-mono text-[11px] text-white/70">{ev.detail}</p>
                        </div>
                      ))}
                    </div>
                  </div>
                </div>
              )}

              <p className="mt-3 px-1 text-[11.5px] leading-relaxed text-[#5C647D]">
                <CheckCircle2
                  className="mr-1.5 inline h-3.5 w-3.5 text-[#0EA5A4]"
                  aria-hidden="true"
                />
                {content.simulator.caption}
              </p>
            </div>
          </div>
        </div>

        {/* 4 Engineering Metrics Proof Ribbon */}
        <div className="mt-12 grid gap-4 sm:grid-cols-2 lg:mt-16 lg:grid-cols-4">
          {content.metrics.map((metric) => (
            <div
              key={metric.label}
              className="shadow-card-subtle rounded-2xl border border-[#E1E5F2] bg-white/92 p-5 transition-transform duration-200 hover:-translate-y-0.5"
            >
              <p className="font-mono text-2xl font-extrabold tracking-tight text-[#3C3DB8] sm:text-[26px]">
                {metric.value}
              </p>
              <p className="mt-1.5 text-sm font-bold text-[#15192B]">{metric.label}</p>
              <p className="mt-1 text-xs leading-relaxed text-[#5D657E]">{metric.detail}</p>
            </div>
          ))}
        </div>
      </div>
    </section>
  );
}
