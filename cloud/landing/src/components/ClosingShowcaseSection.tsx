import { Award, Download, FileText, Github } from 'lucide-react';
import { EXTERNAL_LINKS, type Locale } from '../data/landingContent';

interface ClosingShowcaseSectionProps {
  readonly locale: Locale;
}

export function ClosingShowcaseSection({ locale }: ClosingShowcaseSectionProps) {
  const isVi = locale === 'vi';

  return (
    <section className="relative pb-24 pt-6 sm:pb-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="stage-frame relative overflow-hidden rounded-[2rem] px-6 py-12 text-center sm:px-14 sm:py-16">
          <div
            className="pointer-events-none absolute -top-24 left-1/2 h-64 w-96 -translate-x-1/2 rounded-full bg-indigo-500/25 blur-3xl"
            aria-hidden="true"
          />

          <div className="relative mx-auto max-w-3xl">
            <span className="inline-flex items-center gap-2 rounded-full border border-amber-400/30 bg-amber-400/10 px-4 py-1.5 text-xs font-extrabold tracking-wider text-amber-200">
              <Award className="h-4 w-4 text-amber-300" aria-hidden="true" />
              <span>
                {isVi
                  ? 'SẴN SÀNG THỰC NGHIỆM & BẢO VỆ TRƯỚC HỘI ĐỒNG CHẤM ĐIỂM'
                  : 'READY FOR LIVE DEMONSTRATION & JURY EVALUATION'}
              </span>
            </span>

            <h2 className="mt-6 text-3xl font-extrabold leading-tight tracking-[-0.025em] text-white sm:text-4xl">
              {isVi
                ? 'Trải nghiệm trọn vẹn hệ sinh thái EduFocus trên Windows 11 & Android'
                : 'Experience the Full EduFocus Ecosystem on Windows 11 & Android'}
            </h2>

            <p className="mx-auto mt-4 max-w-2xl text-base leading-relaxed text-slate-300">
              {isVi
                ? 'Đề tài nghiên cứu mở của nhóm học sinh Đào Duy Hưng (11B5) và Nguyễn Trường Giang (10C1) — kèm bộ cài MSI ký kiểm chuẩn, ứng dụng Android APK, mã nguồn hoàn chỉnh và hơn 1.300 bài kiểm thử tự động.'
                : 'Open-source STEM research project by student co-authors Đào Duy Hưng (11B5) and Nguyễn Trường Giang (10C1) — complete with MSI installer, Android APK, full source code, and 1,300+ automated tests.'}
            </p>

            <div className="mt-9 flex flex-wrap items-center justify-center gap-4">
              <a
                href={EXTERNAL_LINKS.releases}
                rel="noopener noreferrer"
                className="inline-flex items-center gap-2.5 rounded-2xl bg-gradient-to-r from-indigo-500 via-indigo-500 to-teal-500 px-7 py-4 text-sm font-extrabold text-white shadow-[0_0_36px_-6px_rgba(99,102,241,0.75)] transition-all hover:-translate-y-0.5 hover:brightness-110"
              >
                <Download className="h-4 w-4" aria-hidden="true" />
                <span>
                  {isVi
                    ? 'Tải bộ cài thực nghiệm (MSI & APK)'
                    : 'Download Releases (MSI & APK)'}
                </span>
              </a>

              <a
                href={EXTERNAL_LINKS.repo}
                rel="noopener noreferrer"
                className="inline-flex items-center gap-2.5 rounded-2xl border border-white/15 bg-white/[0.06] px-6 py-4 text-sm font-bold text-white transition-all hover:-translate-y-0.5 hover:border-white/30 hover:bg-white/[0.12]"
              >
                <Github className="h-4 w-4 text-indigo-300" aria-hidden="true" />
                <span>
                  {isVi ? 'Xem kho mã nguồn mở MIT' : 'Inspect MIT Source Repository'}
                </span>
              </a>

              <a
                href={`${EXTERNAL_LINKS.repo}/blob/master/docs/system_architecture.md`}
                rel="noopener noreferrer"
                className="inline-flex items-center gap-2 rounded-2xl border border-white/10 px-5 py-4 text-sm font-semibold text-slate-300 transition-colors hover:border-white/25 hover:text-white"
              >
                <FileText className="h-4 w-4 text-teal-300" aria-hidden="true" />
                <span>
                  {isVi ? 'Tài liệu Kiến trúc & DPIA' : 'Architecture & DPIA Docs'}
                </span>
              </a>
            </div>
          </div>
        </div>
      </div>
    </section>
  );
}
