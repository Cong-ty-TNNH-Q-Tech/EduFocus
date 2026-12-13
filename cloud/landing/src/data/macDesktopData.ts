export type Locale = 'vi' | 'en';

export type MacAppId =
  | 'overview'
  | 'authors'
  | 'features'
  | 'architecture'
  | 'privacy'
  | 'plans'
  | 'faq';

export interface MacAppDefinition {
  readonly id: MacAppId;
  readonly shortName: string;
  readonly windowTitle: string;
  readonly subtitle: string;
  readonly gradientClass: string;
  readonly badge?: string;
}

export interface StudentAuthorProfile {
  readonly id: 'hung' | 'giang';
  readonly initials: string;
  readonly fullName: string;
  readonly badge: string;
  readonly roleTitle: string;
  readonly className: string;
  readonly classLabel: string;
  readonly birthDate: string;
  readonly birthLabel: string;
  readonly roleLabel: string;
  readonly roleShort: string;
  readonly bio: string;
  readonly responsibilities: readonly string[];
  readonly modulesOwned: readonly string[];
  readonly accent: 'indigo' | 'teal';
}

export interface FeatureModuleItem {
  readonly id: string;
  readonly category: 'protection' | 'vision' | 'remote' | 'analytics';
  readonly badge: string;
  readonly title: string;
  readonly summary: string;
  readonly highlights: readonly string[];
  readonly metricTag: string;
}

export interface ArchitectureSubsystem {
  readonly id: string;
  readonly code: string;
  readonly title: string;
  readonly techLine: string;
  readonly overview: string;
  readonly specs: readonly { readonly label: string; readonly value: string }[];
  readonly guarantees: readonly string[];
}

export interface PlanTier {
  readonly id: 'individual' | 'school';
  readonly badge: string;
  readonly name: string;
  readonly audience: string;
  readonly summary: string;
  readonly highlights: readonly string[];
  readonly governanceNote: string;
  readonly accent: 'indigo' | 'teal';
}

export interface JuryFaqNote {
  readonly id: string;
  readonly category: string;
  readonly question: string;
  readonly summary: string;
  readonly detailedAnswer: string;
}

export interface MacLocaleData {
  readonly metaTitle: string;
  readonly skipLink: string;
  readonly menuBar: {
    readonly systemTitle: string;
    readonly fileMenu: string;
    readonly viewMenu: string;
    readonly windowMenu: string;
    readonly helpMenu: string;
    readonly spotlightHint: string;
    readonly launchpadLabel: string;
    readonly maximizeAction: string;
    readonly restoreAction: string;
    readonly showAllAppsAction: string;
    readonly resetDesktopAction: string;
    readonly aboutProjectTitle: string;
    readonly aboutProjectBody: string;
    readonly themeSwitchToLight: string;
    readonly themeSwitchToDark: string;
    readonly themeLightLabel: string;
    readonly themeDarkLabel: string;
    readonly themeSectionLabel: string;
    readonly themeAutoLabel: string;
  };
  readonly widgets: {
    readonly hintBanner: string;
    readonly teamWidgetTitle: string;
    readonly teamWidgetAction: string;
    readonly statsWidgetTitle: string;
    readonly stats: readonly { readonly value: string; readonly label: string }[];
    readonly quickGuideTitle: string;
    readonly quickGuideBody: string;
  };
  readonly apps: readonly MacAppDefinition[];
  readonly spotlightPlaceholder: string;
  readonly launchpadHeading: string;
  readonly launchpadSubheading: string;
  readonly overviewApp: {
    readonly competitionPill: string;
    readonly headline: string;
    readonly headlineAccent: string;
    readonly lead: string;
    readonly openAuthorsBtn: string;
    readonly openFeaturesBtn: string;
    readonly openArchitectureBtn: string;
    readonly syntheticNote: string;
    readonly simulatorTabs: readonly {
      readonly id: 'student' | 'parent' | 'mobile';
      readonly label: string;
      readonly tag: string;
    }[];
    readonly studentSim: {
      readonly status: string;
      readonly notice: string;
      readonly timerCaption: string;
      readonly classTag: string;
      readonly metrics: readonly { readonly label: string; readonly value: string; readonly sub: string }[];
    };
    readonly parentSim: {
      readonly chartTitle: string;
      readonly chartNote: string;
      readonly days: readonly { readonly day: string; readonly heightClass: string; readonly mins: string; readonly peak?: boolean }[];
      readonly logs: readonly { readonly title: string; readonly detail: string; readonly pill: string; readonly tone: 'emerald' | 'amber' }[];
    };
    readonly mobileSim: {
      readonly badge: string;
      readonly deviceTitle: string;
      readonly deviceSub: string;
      readonly snapshotAction: string;
      readonly toggleAction: string;
      readonly feed: readonly { readonly time: string; readonly text: string; readonly sub: string }[];
    };
  };
  readonly authorsApp: {
    readonly headerKicker: string;
    readonly headerTitle: string;
    readonly headerDesc: string;
    readonly members: readonly StudentAuthorProfile[];
    readonly coreValuesTitle: string;
    readonly coreValues: readonly { readonly title: string; readonly body: string }[];
  };
  readonly featuresApp: {
    readonly headerKicker: string;
    readonly headerTitle: string;
    readonly headerDesc: string;
    readonly filterTabs: readonly { readonly id: 'all' | 'protection' | 'vision' | 'remote' | 'analytics'; readonly label: string }[];
    readonly items: readonly FeatureModuleItem[];
  };
  readonly architectureApp: {
    readonly headerKicker: string;
    readonly headerTitle: string;
    readonly headerDesc: string;
    readonly subsystems: readonly ArchitectureSubsystem[];
    readonly comparisonTitle: string;
    readonly comparisonCols: readonly [string, string, string, string];
    readonly comparisonRows: readonly [string, string, string, string][];
    readonly workflowTitle: string;
    readonly workflowSteps: readonly { readonly num: string; readonly title: string; readonly desc: string }[];
  };
  readonly privacyApp: {
    readonly headerKicker: string;
    readonly headerTitle: string;
    readonly headerDesc: string;
    readonly commitmentsTitle: string;
    readonly commitments: readonly { readonly title: string; readonly detail: string }[];
    readonly boundariesTitle: string;
    readonly boundaries: readonly { readonly title: string; readonly detail: string }[];
  };
  readonly plansApp: {
    readonly headerKicker: string;
    readonly headerTitle: string;
    readonly headerDesc: string;
    readonly tiers: readonly PlanTier[];
    readonly offlineLeaseTitle: string;
    readonly offlineLeaseBody: string;
  };
  readonly faqApp: {
    readonly headerKicker: string;
    readonly headerTitle: string;
    readonly notesListLabel: string;
    readonly items: readonly JuryFaqNote[];
  };
  readonly dockTooltipSuffix: string;
  readonly copyrightLine: string;
}

export const MAC_APP_ORDER: readonly MacAppId[] = [
  'overview',
  'authors',
  'features',
  'architecture',
  'privacy',
  'plans',
  'faq',
];

export const MAC_DESKTOP_CONTENT: Record<Locale, MacLocaleData> = {
  vi: {
    metaTitle: 'EduFocus — Dự án Khoa học Kỹ thuật & Công nghệ Giáo dục',
    skipLink: 'Chuyển tới cửa sổ nội dung chính',
    menuBar: {
      systemTitle: 'EduFocus Workspace',
      fileMenu: 'Đề tài',
      viewMenu: 'Chế độ xem',
      windowMenu: 'Cửa sổ',
      helpMenu: 'Hội đồng',
      spotlightHint: 'Tìm nhanh',
      launchpadLabel: 'Tất cả ứng dụng',
      maximizeAction: 'Phóng to toàn màn hình',
      restoreAction: 'Thu về khung chuẩn',
      showAllAppsAction: 'Mở bảng ứng dụng (Launchpad)',
      resetDesktopAction: 'Về màn hình Tổng quan',
      aboutProjectTitle: 'Hồ sơ Đề tài Khoa học Kỹ thuật — EduFocus v2.8',
      aboutProjectBody:
        'Hệ sinh thái phần mềm đồng hành tập trung học tập trên Windows 11 & Android do hai học sinh Đào Duy Hưng (Lớp 11B5) và Nguyễn Trường Giang (Lớp 10C1) trực tiếp nghiên cứu và phát triển.',
      themeSwitchToLight: 'Chuyển sang chế độ Sáng',
      themeSwitchToDark: 'Chuyển sang chế độ Tối',
      themeLightLabel: 'Sáng',
      themeDarkLabel: 'Tối',
      themeSectionLabel: 'Giao diện Sáng / Tối',
      themeAutoLabel: 'Tự động',
    },
    widgets: {
      hintBanner: 'Nhấn vào các biểu tượng ứng dụng trên thanh Dock hoặc màn hình để khám phá dự án & nhóm tác giả',
      teamWidgetTitle: 'NHÓM HỌC SINH THỰC HIỆN',
      teamWidgetAction: 'Mở hồ sơ chi tiết →',
      statsWidgetTitle: 'CHỈ SỐ KỸ THUẬT THỰC NGHIỆM',
      stats: [
        { value: '1.300+', label: 'Kiểm thử tự động' },
        { value: '478 điểm', label: 'AI Ánh mắt & Ngáp RAM' },
        { value: 'E2EE', label: 'Xem nhanh Màn hình/Cam' },
        { value: 'SQLCipher', label: 'Mã hóa AES-256 cục bộ' },
      ],
      quickGuideTitle: 'GỢI Ý TRÌNH CHIẾU HỘI ĐỒNG',
      quickGuideBody:
        'Bấm nút màu xanh lá trên góc trái cửa sổ để phóng to toàn màn hình khi thuyết trình từng phần, hoặc mở Launchpad trên Dock để chuyển nhanh giữa 7 phân mục.',
    },
    apps: [
      {
        id: 'overview',
        shortName: 'EduFocus',
        windowTitle: 'EduFocus Studio — Tổng quan Đề tài & Mô phỏng Trực tiếp',
        subtitle: 'Giới thiệu chung & Demo tương tác',
        gradientClass: 'from-indigo-500 via-indigo-600 to-teal-500',
        badge: 'LIVE',
      },
      {
        id: 'authors',
        shortName: 'Tác giả',
        windowTitle: 'Hồ sơ Nhóm Tác giả — 2 Học sinh Thực hiện Đề tài',
        subtitle: 'Đào Duy Hưng (11B5) & Nguyễn Trường Giang (10C1)',
        gradientClass: 'from-sky-500 via-blue-600 to-indigo-600',
        badge: '02',
      },
      {
        id: 'features',
        shortName: 'Tính năng & AI',
        windowTitle: 'Tính năng Cốt lõi — Chặn Chatbot, AI Ánh mắt/Ngáp & Xem nhanh E2EE',
        subtitle: 'Các mô-đun chức năng sản phẩm',
        gradientClass: 'from-teal-400 via-emerald-500 to-cyan-600',
      },
      {
        id: 'architecture',
        shortName: 'Kiến trúc',
        windowTitle: 'Kiến trúc Hệ thống & Ma trận Đối chiếu Tính mới Khoa học',
        subtitle: '4 Phân hệ kỹ thuật & So sánh giải pháp',
        gradientClass: 'from-violet-500 via-purple-600 to-indigo-700',
      },
      {
        id: 'privacy',
        shortName: 'Bảo mật',
        windowTitle: 'An toàn Dữ liệu, Mật mã học & Tính Trung thực Khoa học',
        subtitle: 'SQLCipher, X25519 E2EE & Giới hạn thực tế',
        gradientClass: 'from-emerald-500 via-teal-600 to-slate-800',
      },
      {
        id: 'plans',
        shortName: 'Gói triển khai',
        windowTitle: 'Mô hình Triển khai — Gói Cá nhân Phụ huynh & Gói Tập thể Nhà trường',
        subtitle: 'Ứng dụng thực tiễn B2C & Trường học B2B',
        gradientClass: 'from-amber-400 via-orange-500 to-rose-500',
      },
      {
        id: 'faq',
        shortName: 'Hỏi đáp HĐ',
        windowTitle: 'Sổ tay Phản biện — Giải đáp Hội đồng Chấm điểm',
        subtitle: 'Câu hỏi chuyên môn & Sư phạm',
        gradientClass: 'from-amber-300 via-yellow-500 to-amber-600',
      },
    ],
    spotlightPlaceholder: 'Tìm nhanh: Đào Duy Hưng, Nguyễn Trường Giang, Ánh mắt & Ngáp, E2EE, Gói Nhà trường...',
    launchpadHeading: 'Không gian Ứng dụng Thuyết trình EduFocus',
    launchpadSubheading: 'Chọn một ứng dụng để trình bày chi tiết thông tin đề tài và đội ngũ thực hiện trước Hội đồng chấm điểm',
    overviewApp: {
      competitionPill: 'DỰ ÁN KHOA HỌC KỸ THUẬT & CÔNG NGHỆ GIÁO DỤC',
      headline: 'Hệ sinh thái đồng hành tập trung học tập số',
      headlineAccent: 'Minh bạch · Trí tuệ nhân tạo trên RAM · Bảo mật đầu-cuối',
      lead:
        'EduFocus giải quyết bài toán xao nhãng và lạm dụng Chatbot AI giải bài hộ khi học sinh tự học trên máy tính Windows 11, kết hợp nhận diện hướng nhìn ánh mắt & hành vi ngáp ngay trên bộ nhớ RAM, mã hóa cục bộ SQLCipher và ứng dụng phụ huynh trên điện thoại.',
      openAuthorsBtn: 'Xem hồ sơ 2 học sinh thực hiện',
      openFeaturesBtn: 'Khám phá AI Ánh mắt & Xem nhanh',
      openArchitectureBtn: 'Kiến trúc 4 phân hệ',
      syntheticNote:
        'Lưu ý minh bạch: Mọi số liệu hiển thị bên dưới là dữ liệu mẫu giả lập phục vụ trình diễn kiến trúc trước Hội đồng chấm điểm, không chứa dữ liệu cá nhân thật.',
      simulatorTabs: [
        { id: 'student', label: 'Không gian Học sinh', tag: 'Windows 11 WPF' },
        { id: 'parent', label: 'Báo cáo Parent Mode', tag: 'SQLCipher Analytics' },
        { id: 'mobile', label: 'App Phụ huynh', tag: 'Android · WSS & E2EE' },
      ],
      studentSim: {
        status: 'ĐANG BẢO VỆ GIỜ HỌC',
        notice:
          'Khung giờ tự học (19:30 – 21:00): Chatbot AI giải bài hộ đang tạm khóa; Google Meet, Wikipedia và công cụ lập trình luôn mở sẵn.',
        timerCaption: 'THỜI LƯỢNG PHIÊN TỰ HỌC HIỆN TẠI',
        classTag: 'Lớp trực tuyến: Google Meet',
        metrics: [
          {
            label: 'Ánh mắt & Tập trung (ước lượng)',
            value: '86,4%',
            sub: 'Iris Gaze ổn định · Độ phủ cam 88%',
          },
          {
            label: 'Chỉ số Mệt mỏi & Ngáp',
            value: '0 lần ngáp',
            sub: 'PERCLOS-60s: 9% (Tỉnh táo tốt)',
          },
          {
            label: 'Lượt chặn Chatbot ngoài lịch',
            value: '3 lượt',
            sub: 'Ghi nhận best-effort qua Local CA',
          },
        ],
      },
      parentSim: {
        chartTitle: 'Biểu đồ thời lượng tự học & Mức độ tỉnh táo 7 ngày',
        chartNote: 'Luôn hiển thị Độ phủ camera ngay cạnh chỉ số tập trung để phụ huynh đọc đúng ngữ cảnh',
        days: [
          { day: 'T2', heightClass: 'h-16', mins: '75p' },
          { day: 'T3', heightClass: 'h-20', mins: '92p' },
          { day: 'T4', heightClass: 'h-14', mins: '60p' },
          { day: 'T5', heightClass: 'h-24', mins: '110p', peak: true },
          { day: 'T6', heightClass: 'h-18', mins: '84p' },
          { day: 'T7', heightClass: 'h-12', mins: '50p' },
          { day: 'CN', heightClass: 'h-22', mins: '98p' },
        ],
        logs: [
          {
            title: 'Tối 19:30 – 20:55 · Tự học Toán & Tin học (85 phút)',
            detail: 'Ánh mắt tập trung 86,4% · Phát hiện 1 lần ngáp cuối giờ → Đã gợi ý nghỉ giải lao 3 phút',
            pill: 'Độ phủ camera 88%',
            tone: 'emerald',
          },
          {
            title: 'Chiều 15:00 – 16:30 · Học trực tuyến Google Meet (90 phút)',
            detail: 'Google Meet giữ quyền webcam → Hệ thống trung thực ghi nhận CameraUnavailable',
            pill: 'Độ phủ 38% · Không suy đoán',
            tone: 'amber',
          },
        ],
      },
      mobileSim: {
        badge: 'Kênh đẩy WSS Trực tiếp · Mã hóa X25519 E2EE',
        deviceTitle: 'Máy tính bàn học ở nhà · Đang trong khung giờ bảo vệ',
        deviceSub: 'Gói đang kích hoạt: Gói Tập thể Nhà trường (EDU-SCH) · Lệnh từ xa có TTL ngắn',
        snapshotAction: 'Xem nhanh Màn hình & Webcam (Sinh trắc học)',
        toggleAction: 'Tắt bảo vệ từ xa (Vân tay / Khuôn mặt)',
        feed: [
          {
            time: '20:42',
            text: 'Ảnh xem nhanh Màn hình & Webcam đã giải mã E2EE trên RAM',
            sub: 'Máy tính đã hiển thị thông báo minh bạch cho học sinh · Blob trên server đã tự hủy (Burn-on-Read)',
          },
          {
            time: '20:28',
            text: 'Cảnh báo mệt mỏi sớm: Học sinh ngáp 3 lần trong 10 phút qua',
            sub: 'Gợi ý phụ huynh nhắc con nghỉ mắt ngắn hoặc đi ngủ đúng giờ',
          },
          {
            time: '19:45',
            text: 'Tóm tắt hoạt động phiên học (Chỉ tên miền/ứng dụng đã làm sạch)',
            sub: 'meet.google.com (45p) · code.visualstudio (30p) · wikipedia.org (10p)',
          },
        ],
      },
    },
    authorsApp: {
      headerKicker: 'ĐỘI NGŨ TÁC GIẢ HỌC SINH',
      headerTitle: 'Hai học sinh trực tiếp nghiên cứu, thiết kế và lập trình dự án EduFocus',
      headerDesc:
        'Xuất phát từ thực tiễn tự học trên máy tính của học sinh phổ thông trước làn sóng AI tạo sinh, hai tác giả đã xây dựng trọn vẹn hệ sinh thái từ dịch vụ hệ điều hành, mô hình thị giác máy tính đến ứng dụng di động.',
      members: [
        {
          id: 'hung',
          initials: 'ĐH',
          fullName: 'Đào Duy Hưng',
          badge: 'ĐỒNG TÁC GIẢ & NHÀ PHÁT TRIỂN DỰ ÁN',
          roleTitle: 'Kiến trúc Hệ thống, Cơ chế Bảo vệ Nền & AI Thị giác Máy tính',
          className: '11B5',
          classLabel: 'Lớp học',
          birthDate: '10/03/2010',
          birthLabel: 'Ngày sinh',
          roleLabel: 'Vai trò',
          roleShort: 'Nhà phát triển phần mềm',
          bio:
            'Phụ trách thiết kế kiến trúc lõi Clean Architecture trên .NET 10, dịch vụ nền Windows Service chống tắt trái phép, bộ máy chặn tên miền đa tầng và thuật toán AI nhận diện hướng nhìn ánh mắt & hành vi ngáp trên bộ nhớ RAM.',
          responsibilities: [
            'Thiết kế Clean Architecture 6 tầng & dịch vụ nền EduFocusProtection giao tiếp qua Named-Pipe IPC có kiểm tra ACL và chữ ký tiến trình.',
            'Phát triển pipeline ONNX 2 tầng (YuNet + FaceMesh Iris 478 điểm) tính toán hướng nhìn mống mắt, chỉ số nhắm mắt EAR/PERCLOS và phát hiện cơn ngáp MAR ngay trên RAM.',
            'Xây dựng cơ chế mã hóa cơ sở dữ liệu cục bộ SQLCipher AES-256 kết hợp Windows DPAPI và giao thức mã hóa đầu-cuối X25519 + AES-256-GCM.',
          ],
          modulesOwned: [
            'Kiến trúc hệ thống',
            'Cơ chế bảo vệ & AI Camera',
            'Nhận diện Ánh mắt & Ngáp',
            'Mật mã học SQLCipher & E2EE',
          ],
          accent: 'indigo',
        },
        {
          id: 'giang',
          initials: 'TG',
          fullName: 'Nguyễn Trường Giang',
          badge: 'ĐỒNG TÁC GIẢ & NHÀ PHÁT TRIỂN DỰ ÁN',
          roleTitle: 'Giao diện & Trải nghiệm UI/UX, Phân tích Học tập & Ứng dụng Di động',
          className: '10C1',
          classLabel: 'Lớp học',
          birthDate: '04/12/2011',
          birthLabel: 'Ngày sinh',
          roleLabel: 'Vai trò',
          roleShort: 'Nhà phát triển phần mềm',
          bio:
            'Phụ trách hệ thống thiết kế giao diện thân thiện với tâm lý học sinh trên Windows WPF, bảng phân tích báo cáo học tập trực quan, ứng dụng di động EduFocus Phụ huynh trên Android và luồng kích hoạt gói bản quyền Cá nhân / Nhà trường.',
          responsibilities: [
            'Thiết kế song song Không gian Học sinh tích cực và trung tâm điều hành Parent Mode đạt chuẩn trợ năng bàn phím & trình đọc màn hình.',
            'Xây dựng hệ thống báo cáo học tập 7/30/365 ngày, hiệu chuẩn ánh mắt 3 giây, phân tách thời lượng lớp học trực tuyến và xuất báo cáo CSV.',
            'Phát triển ứng dụng Android EduFocus Phụ huynh: nhận cảnh báo WSS tức thì, trình xem nhanh màn hình/webcam chống chụp lại (FLAG_SECURE) và cổng kích hoạt Gói Cá nhân / Mã Nhà trường.',
          ],
          modulesOwned: [
            'Giao diện & Trải nghiệm (UI/UX)',
            'Báo cáo & Tối ưu học tập',
            'App Phụ huynh Android',
            'Gói Cá nhân & Nhà trường',
          ],
          accent: 'teal',
        },
      ],
      coreValuesTitle: 'Ba nguyên tắc cốt lõi của nhóm thực hiện',
      coreValues: [
        {
          title: 'Thiết kế vì tâm lý học sinh',
          body: 'Giao diện gần gũi, khích lệ tinh thần tự giác và luôn thông báo công khai mọi trạng thái bảo vệ trên màn hình máy tính.',
        },
        {
          title: 'Trí tuệ nhân tạo tôn trọng riêng tư',
          body: 'Phân tích ánh mắt và cơn ngáp định kỳ hoàn toàn trên RAM; tính năng xem ảnh nhanh theo yêu cầu dùng mã hóa đầu-cuối tự hủy ngay sau 1 lần đọc.',
        },
        {
          title: 'Sẵn sàng triển khai thực tiễn',
          body: 'Đáp ứng cả mô hình hộ gia đình độc lập lẫn triển khai đồng bộ theo lớp/trường học thông qua hệ thống mã cấp phép tập thể an toàn.',
        },
      ],
    },
    featuresApp: {
      headerKicker: 'HỆ THỐNG TÍNH NĂNG SẢN PHẨM',
      headerTitle: 'Giải pháp toàn diện cho kỷ luật tự học và đồng hành từ xa',
      headerDesc:
        'Kết hợp kiểm soát môi trường số trên máy tính, trí tuệ nhân tạo thị giác thế hệ mới và ứng dụng di động dành cho phụ huynh.',
      filterTabs: [
        { id: 'all', label: 'Tất cả mô-đun (6)' },
        { id: 'vision', label: 'AI Ánh mắt & Ngáp' },
        { id: 'remote', label: 'Xem nhanh & Điều khiển' },
        { id: 'protection', label: 'Bảo vệ & Lịch học' },
        { id: 'analytics', label: 'Báo cáo & Bản quyền' },
      ],
      items: [
        {
          id: 'gaze-yawn-ai',
          category: 'vision',
          badge: 'Điểm mới AI Thị giác',
          title: 'Nhận dạng Ánh mắt (Iris Gaze) & Phát hiện Ngáp (Yawn MAR) trên RAM',
          summary:
            'Sử dụng mô hình ONNX 2 tầng trích xuất 478 điểm mốc khuôn mặt và mống mắt ngay trong bộ nhớ RAM để đánh giá chính xác sự tập trung và mức độ mệt mỏi.',
          highlights: [
            'Hợp nhất góc quay đầu và vector mống mắt: phát hiện trường hợp đầu giữ thẳng nhưng mắt liếc sang điện thoại dưới bàn.',
            'Bộ lọc YawnBoutDetector (MAR ≥ 0.60 kéo dài 2.5–9 giây) phân biệt chính xác cơn ngáp buồn ngủ với việc nói phát biểu trong lớp học online.',
            'Tính chỉ số PERCLOS-60s và hiệu chuẩn hướng nhìn cá nhân trong 3 giây, không lưu khung hình định kỳ xuống đĩa.',
          ],
          metricTag: '478 Landmarks · P95 ≤ 14 ms · 0 Byte lưu đĩa định kỳ',
        },
        {
          id: 'live-snapshot-e2ee',
          category: 'remote',
          badge: 'Đồng hành Tức thời',
          title: 'Xem nhanh Màn hình & Webcam học sinh từ Điện thoại (E2EE)',
          summary:
            'Phụ huynh có thể yêu cầu chụp nhanh màn hình máy tính và ảnh webcam hiện tại của con ngay trên ứng dụng điện thoại khi cần kiểm tra thực tế.',
          highlights: [
            'Mã hóa đầu-cuối X25519 + AES-256-GCM: máy chủ trung gian không thể đọc ảnh và tự xóa gói tin ngay sau lần tải đầu tiên (Burn-on-Read).',
            'Chỉ cho phép chụp khi đang trong khung giờ Bảo vệ BẬT, yêu cầu Vân tay/Khuôn mặt trên điện thoại và luôn hiện Toast minh bạch cho học sinh biết.',
            'Trình xem trên Android bật FLAG_SECURE chống chụp lại màn hình và tự động xóa ảnh khỏi RAM sau 120 giây.',
          ],
          metricTag: 'X25519 + AES-256-GCM · Burn-on-Read · Minh bạch 100%',
        },
        {
          id: 'chatbot-shield',
          category: 'protection',
          badge: 'Kiểm soát Xao nhãng',
          title: 'Chặn Chatbot AI Giải bài hộ & Ứng dụng Giải trí theo Lịch',
          summary:
            'Tạm khóa các công cụ giải bài tức thì (ChatGPT, Claude, Gemini, Copilot, Perplexity, DeepSeek…) và trò chơi trong khung giờ tự học đã định.',
          highlights: [
            'Kết hợp tệp hosts, trang chặn cục bộ HTTP/HTTPS (chứng chỉ CA phiên tạm thời) và chính sách quản lý Secure DNS trình duyệt.',
            'Hỗ trợ Allowlist tạm thời có đồng hồ tự đóng khi giáo viên giao bài tập cần tra cứu tài liệu.',
            'Luôn bảo vệ danh sách trắng cho Google Meet, Microsoft Teams, Zoom và nền tảng học trực tuyến.',
          ],
          metricTag: 'Hosts Loopback · Ephemeral CA · Tự phục hồi',
        },
        {
          id: 'service-pin',
          category: 'protection',
          badge: 'Chống Can thiệp',
          title: 'Dịch vụ nền EduFocusProtection & Khóa Mã PIN PBKDF2',
          summary:
            'Duy trì bảo vệ ổn định ngay cả khi đóng cửa sổ giao diện và ngăn học sinh tự ý tắt hoặc sửa cấu hình khi chưa có sự đồng ý của phụ huynh.',
          highlights: [
            'Mã PIN 6–8 số băm PBKDF2-SHA256 ≥ 600.000 vòng kèm khóa chống dò 15 phút và mã khôi phục khẩn cấp một lần.',
            'Giao tiếp giữa giao diện và Windows Service qua Named Pipe có kiểm tra ACL và chữ ký đường dẫn thực thi.',
            'Hỗ trợ bật/tắt bảo vệ từ xa từ điện thoại phụ huynh với hiệu lực lệnh TTL 5 phút.',
          ],
          metricTag: 'PBKDF2 600K · Windows Service SCM · IPC ACL',
        },
        {
          id: 'study-analytics',
          category: 'analytics',
          badge: 'Đo lường Học tập',
          title: 'Báo cáo Đa chiều 7/30/365 Ngày & Nhận diện Lớp học Online',
          summary:
            'Bóc tách rõ thời gian thực học, thời gian nghỉ, thời lượng học trên Meet/Teams/Zoom, số lần ngáp mỏi và xu hướng tập trung theo tuần.',
          highlights: [
            'Luôn đặt chỉ số Độ phủ camera ngay cạnh tỷ lệ tập trung để tránh hiểu sai khi thiếu sáng hoặc camera bận.',
            'Xuất tệp báo cáo CSV tiếng Việt chuẩn UTF-8 có cơ chế chống chèn công thức độc hại khi mở bằng Excel.',
            'Đồng bộ thông báo đẩy thời gian thực qua kết nối WebSocket bảo mật (WSS) không phụ thuộc Google Play Services.',
          ],
          metricTag: 'Biểu đồ 7/30 ngày · Xuất CSV an toàn · WSS Push',
        },
        {
          id: 'b2c-b2b-licensing',
          category: 'analytics',
          badge: 'Triển khai Thực tế',
          title: 'Hệ thống Gói Cá nhân Gia đình & Gói Tập thể Nhà trường',
          summary:
            'Đáp ứng mô hình thương mại hóa linh hoạt cho cả phụ huynh mua lẻ trên ứng dụng lẫn nhà trường trang bị đồng bộ cho nhiều lớp học.',
          highlights: [
            'Phụ huynh kích hoạt nhanh gói Cá nhân (Tháng/Năm) qua mã thanh toán VietQR tự động xác nhận tức thì qua WSS.',
            'Nhà trường mua gói Tập thể theo số ghế (Seat Pool) và cấp mã EDU-SCH-XXXX-XXXX cho từng học sinh/lớp học.',
            'Chứng chỉ bản quyền ký số Ed25519 giúp máy tính học sinh duy trì đầy đủ tính năng ngay cả khi mất mạng nhiều ngày.',
          ],
          metricTag: 'VietQR & In-App · Mã trường EDU-SCH · Ed25519 Lease',
        },
      ],
    },
    architectureApp: {
      headerKicker: 'KIẾN TRÚC KỸ THUẬT & TÍNH MỚI KHOA HỌC',
      headerTitle: 'Thiết kế 4 phân hệ chuyên sâu đạt chuẩn kiểm định phần mềm thực tế',
      headerDesc:
        'Hơn 1.300 bài kiểm thử tự động xác minh toàn bộ luồng nghiệp vụ từ nhân dịch vụ Windows, suy luận ONNX trên RAM đến đồng bộ di động.',
      subsystems: [
        {
          id: 'os-service',
          code: 'PHÂN HỆ 01',
          title: 'Lõi Bảo vệ Hệ điều hành & Chặn Đa tầng',
          techLine: '.NET 10 · Windows Service (LocalSystem) · Named-Pipe IPC · Local HTTPS CA',
          overview:
            'Tách rời hoàn toàn giao diện hiển thị khỏi tiến trình bảo vệ nền, đảm bảo lịch học luôn được thực thi chính xác và tự khôi phục trạng thái mạng an toàn sau mọi sự cố mất điện.',
          specs: [
            { label: 'Kênh điều khiển', value: 'Named Pipe có ACL & xác minh ảnh nhị phân hai chiều' },
            { label: 'Chặn Web & AI', value: 'Hosts Loopback + Trang chặn HTTPS dễ hiểu + Tắt DoH' },
            { label: 'Kiểm soát App', value: 'Ưu tiên tín hiệu đóng an toàn WM_CLOSE trước khi thu hồi' },
            { label: 'Chống sửa giờ', value: 'Đối chiếu đồng hồ đơn điệu phát hiện chỉnh lùi giờ hệ thống' },
          ],
          guarantees: [
            'Chứng chỉ Root CA cục bộ chỉ tồn tại khi Bảo vệ đang BẬT và tự gỡ sạch khi TẮT hoặc gỡ cài đặt.',
            'Tự phục hồi phiên học đang dang dở khi máy tính khởi động lại trong khung giờ lịch học.',
          ],
        },
        {
          id: 'vision-ai',
          code: 'PHÂN HỆ 02',
          title: 'Pipeline Thị giác Máy tính 2 Tầng trên RAM',
          techLine: 'OpenCvSharp4 · ONNX Runtime · YuNet + FaceMesh Iris 478 điểm',
          overview:
            'Phân tích đồng thời tư thế đầu, hướng liếc mống mắt (Iris Gaze), tỷ lệ nhắm mắt (EAR/PERCLOS-60s) và cơn ngáp (MAR) ở tốc độ 1.5–2 FPS với chi phí CPU cực thấp.',
          specs: [
            { label: 'Độ trễ suy luận', value: 'P95 ≤ 14 ms trên CPU phổ thông (1 luồng ONNX INT8)' },
            { label: 'Tín hiệu sinh lý', value: 'Iris Gaze Vector · EAR/PERCLOS-60s · Yawn MAR Bout' },
            { label: 'Hiệu chuẩn nhanh', value: 'Hiệu chuẩn tâm nhìn 3 giây bù góc lệch lắp đặt webcam' },
            { label: 'Xử lý xung đột', value: 'Tự chuyển CameraUnavailable khi Meet/Teams giữ webcam' },
          ],
          guarantees: [
            'Toàn bộ ma trận điểm ảnh của luồng giám sát định kỳ bị giải phóng ngay trong khối finally.',
            'Không trích xuất vector nhận dạng khuôn mặt định danh (No Face Identity Embedding).',
          ],
        },
        {
          id: 'crypto-vault',
          code: 'PHÂN HỆ 03',
          title: 'Lưu trữ Mật mã học Cục bộ & Kênh Ảnh E2EE',
          techLine: 'SQLCipher AES-256 · Windows DPAPI · X25519 + HKDF + AES-256-GCM',
          overview:
            'Bảo vệ dữ liệu học tập ngay trên máy tính gia đình bằng SQLCipher và vận chuyển ảnh xem nhanh theo yêu cầu bằng mật mã khóa công khai đầu-cuối.',
          specs: [
            { label: 'Cơ sở dữ liệu', value: 'SQLCipher 256-bit mã hóa cả DB chính, WAL và bản sao lưu' },
            { label: 'Quản lý khóa PC', value: 'Khóa 32 byte bọc bởi Windows DPAPI + ACL hệ thống' },
            { label: 'Mã hóa Xem nhanh', value: 'Ephemeral X25519 + AES-256-GCM (Forward Secrecy)' },
            { label: 'Chứng chỉ Gói', value: 'Chữ ký số Ed25519 chống giả mạo bản quyền ngoại tuyến' },
          ],
          guarantees: [
            'Bộ lọc LogSanitizer tự động che khuất mã PIN, token và URL chi tiết trước khi ghi nhật ký chẩn đoán.',
            'Gói ảnh E2EE trên máy chủ có kích thước ≤ 512 KB, xóa cứng ngay sau lần tải đầu tiên (Burn-on-Read).',
          ],
        },
        {
          id: 'mobile-cloud',
          code: 'PHÂN HỆ 04',
          title: 'Ứng dụng Phụ huynh Android & Đồng bộ Thời gian thực',
          techLine: 'ASP.NET Core .NET 10 · .NET MAUI Android · Direct WSS · Billing Engine',
          overview:
            'Kết nối phụ huynh với máy tính học tập qua mã QR một lần, nhận cảnh báo tức thì qua kênh WSS tích hợp sẵn và quản lý gói thuê bao Cá nhân hoặc Tập thể Nhà trường.',
          specs: [
            { label: 'Thông báo đẩy', value: 'WebSocket bảo mật trực tiếp (WSS) không cần Play Services' },
            { label: 'Cổng Sinh trắc', value: 'AndroidX BiometricPrompt bắt buộc khi tắt bảo vệ / xem ảnh' },
            { label: 'Bảo vệ Màn hình', value: 'Cờ cửa sổ FLAG_SECURE + tự xóa ảnh RAM sau 120 giây' },
            { label: 'Cấp phép B2C/B2B', value: 'Thanh toán VietQR tự động & Mã ghế trường học EDU-SCH-*' },
          ],
          guarantees: [
            'Quản trị viên Nhà trường trong gói B2B bị cách ly hoàn toàn khỏi báo cáo và hình ảnh riêng của gia đình.',
            'Lệnh từ xa luôn có thời hạn hiệu lực ngắn (60 giây – 5 phút) để không bao giờ thực thi trễ ngoài ý muốn.',
          ],
        },
      ],
      comparisonTitle: 'Bảng đối chiếu tính mới với các nhóm giải pháp hiện có',
      comparisonCols: [
        'Tiêu chí kỹ thuật & sư phạm',
        'Chặn thủ công (Router / DNS)',
        'Phần mềm giám sát thông thường',
        'Giải pháp đề tài EduFocus',
      ],
      comparisonRows: [
        [
          'Nhận diện tập trung & mệt mỏi',
          'Không có',
          'Chỉ đếm thao tác chuột/phím hoặc quay lén webcam',
          'AI Ánh mắt (Iris Gaze) + Ngáp (MAR) + PERCLOS ngay trên RAM',
        ],
        [
          'Xem nhanh màn hình & webcam từ xa',
          'Không hỗ trợ',
          'Lưu ảnh rõ trên server hãng, thường chụp ngầm bí mật',
          'Mã hóa đầu-cuối E2EE tự hủy Burn-on-Read + Toast minh bạch cho con',
        ],
        [
          'Bảo mật dữ liệu tại gia đình',
          'Không có thống kê học tập',
          'Phụ thuộc tài khoản đám mây tập trung bắt buộc',
          'Local-first mã hóa SQLCipher + DPAPI; Cloud hoàn toàn theo đồng thuận',
        ],
        [
          'Triển khai cho Gia đình & Trường học',
          'Khó cấu hình đại trà',
          'Chi phí ngoại tệ cao, thiếu tách biệt quyền nhà trường',
          'Gói Cá nhân VietQR linh hoạt & Gói Tập thể EDU-SCH cách ly dữ liệu riêng',
        ],
      ],
      workflowTitle: 'Quy trình vận hành 5 bước lấy sự đồng thuận gia đình làm gốc',
      workflowSteps: [
        {
          num: '01',
          title: 'Đồng thuận & Khởi tạo',
          desc: 'Phụ huynh và học sinh cùng trao đổi, tạo mã PIN bảo mật và hiệu chuẩn góc nhìn webcam 3 giây.',
        },
        {
          num: '02',
          title: 'Kích hoạt Gói & Ghép nối',
          desc: 'Quét QR ghép nối điện thoại phụ huynh, kích hoạt Gói Cá nhân hoặc nhập Mã Tập thể Nhà trường.',
        },
        {
          num: '03',
          title: 'Tự học Trong Khung Giờ',
          desc: 'Tự động tạm khóa Chatbot AI theo lịch; giữ mở hoàn toàn Google Meet, Zoom và tài liệu học.',
        },
        {
          num: '04',
          title: 'Phân tích AI & Đồng hành',
          desc: 'Theo dõi ánh mắt, cơn ngáp trên RAM; phụ huynh nhận cảnh báo WSS hoặc xem nhanh E2EE minh bạch.',
        },
        {
          num: '05',
          title: 'Tổng kết & Rèn Thói quen',
          desc: 'Cùng xem biểu đồ tiến bộ cuối tuần để khích lệ tinh thần tự giác và điều chỉnh giờ nghỉ hợp lý.',
        },
      ],
    },
    privacyApp: {
      headerKicker: 'BẢO MẬT DỮ LIỆU & ĐẠO ĐỨC NGHIÊN CỨU',
      headerTitle: 'Bảo vệ nghiêm ngặt dữ liệu học sinh và công bố trung thực giới hạn kỹ thuật',
      headerDesc:
        'Dự án tuân thủ nguyên tắc tối thiểu hóa dữ liệu (Privacy by Design) và nêu rõ các ranh giới vật lý, hệ điều hành để phụ huynh và nhà trường sử dụng đúng mục đích sư phạm.',
      commitmentsTitle: 'Cam kết kiến trúc bảo mật & quyền riêng tư',
      commitments: [
        {
          title: 'Kiến trúc Local-first & Mã hóa SQLCipher 256-bit',
          detail:
            'Toàn bộ cơ sở dữ liệu lịch sử học tập trên máy tính được mã hóa SQLCipher với khóa 32 byte bảo vệ bằng Windows DPAPI gắn riêng theo máy.',
        },
        {
          title: 'Zero-Knowledge E2EE cho tính năng Xem nhanh Màn hình & Webcam',
          detail:
            'Ảnh xem nhanh chỉ chụp khi đang trong giờ bảo vệ, mã hóa trực tiếp bằng khóa X25519 của điện thoại phụ huynh, tự xóa ngay trên server sau lần tải đầu tiên và luôn hiện thông báo cho học sinh.',
        },
        {
          title: 'Cách ly tuyệt đối giữa Nhà trường và Gia đình',
          detail:
            'Khi sử dụng mã bản quyền tập thể do Nhà trường cấp, trường chỉ biết trạng thái kích hoạt suất học sinh — tuyệt đối không xem được ảnh chụp hay nhật ký học tập tại nhà.',
        },
        {
          title: 'Quyền chủ động xóa sạch dữ liệu bất kỳ lúc nào',
          detail:
            'Phụ huynh có thể xóa toàn bộ dữ liệu cục bộ bằng mã PIN hoặc xóa sạch dữ liệu gia đình trên Cloud ngay lập tức (kể cả khi gói thuê bao đã hết hạn).',
        },
      ],
      boundariesTitle: 'Giới hạn kỹ thuật thực tế (Công bố khoa học minh bạch)',
      boundaries: [
        {
          title: 'Chỉ số tập trung & ánh mắt từ webcam là giá trị ước lượng',
          detail:
            'Webcam phổ thông chịu ảnh hưởng của ánh sáng, kính mắt và góc đặt máy nên kết quả là ước lượng hỗ trợ thói quen tự học (luôn kèm độ phủ camera), không dùng làm bằng chứng kỷ luật tuyệt đối.',
        },
        {
          title: 'Ưu tiên nhường webcam khi học lớp trực tuyến',
          detail:
            'Trên máy tính chưa hỗ trợ Multi-App Camera, khi Google Meet hoặc Teams đang dùng webcam, hệ thống ghi nhận CameraUnavailable thay vì tranh chấp thiết bị hay suy đoán sai.',
        },
        {
          title: 'Cơ chế chặn tên miền và đếm lượt chặn ở mức best-effort',
          detail:
            'Chặn qua hosts và chính sách trình duyệt đạt hiệu quả cao với nhu cầu phổ thông nhưng có thể bị vượt qua nếu học sinh có quyền Administrator hệ điều hành hoặc dùng VPN ngoài chính sách.',
        },
      ],
    },
    plansApp: {
      headerKicker: 'MÔ HÌNH ỨNG DỤNG & CẤP PHÉP THỰC TIỄN',
      headerTitle: 'Linh hoạt cho từng Hộ gia đình và đồng bộ cho toàn Nhà trường',
      headerDesc:
        'Hệ thống cấp phép điện tử ký số Ed25519 cho phép triển khai nhanh chóng trên quy mô rộng từ phụ huynh cá nhân tới các trường THCS, THPT và trung tâm giáo dục.',
      tiers: [
        {
          id: 'individual',
          badge: 'B2C · DÀNH CHO PHỤ HUYNH',
          name: 'Gói Cá nhân & Gia đình',
          audience: 'Phụ huynh đăng ký trực tiếp trên ứng dụng EduFocus Phụ huynh (Tháng / Năm)',
          summary:
            'Phù hợp cho gia đình có 1–3 máy tính học tập ở nhà muốn đồng hành sát sao và rèn thói quen tự học mỗi tối cho con.',
          highlights: [
            'Mở khóa trọn bộ AI Nhận dạng Ánh mắt (Iris Gaze) & Phát hiện Ngáp / Buồn ngủ trên RAM.',
            'Ghép nối ứng dụng điện thoại nhận cảnh báo WSS tức thì, bật/tắt bảo vệ từ xa bằng sinh trắc học.',
            'Quyền Xem nhanh Màn hình & Webcam hiện tại với mã hóa đầu-cuối E2EE tự hủy an toàn.',
            'Thanh toán tự động qua mã VietQR hoặc cổng thanh toán tích hợp, kích hoạt ngay sau vài giây.',
          ],
          governanceNote: 'Hỗ trợ dùng thử trải nghiệm trước khi đăng ký; luôn đảm bảo quyền xuất CSV và xóa dữ liệu.',
          accent: 'indigo',
        },
        {
          id: 'school',
          badge: 'B2B · DÀNH CHO NHÀ TRƯỜNG & TỔ CHỨC',
          name: 'Gói Tập thể Nhà trường (Seat Pool)',
          audience: 'Trường THCS, THPT, Trường liên cấp & Trung tâm giáo dục mua theo năm học',
          summary:
            'Nhà trường trang bị công cụ tự học an toàn ở nhà cho hàng trăm tới hàng nghìn học sinh với chi phí tối ưu theo lô suất học sinh.',
          highlights: [
            'Cấp phát nhanh qua lô mã kích hoạt EDU-SCH-XXXX-XXXX theo từng lớp học (xuất danh sách CSV cho giáo viên chủ nhiệm).',
            'Phụ huynh chỉ cần nhập mã trường cấp trên ứng dụng điện thoại để mở khóa toàn bộ tính năng mà không phải tự thanh toán lẻ.',
            'Bảng thống kê dành cho nhà trường theo dõi tỷ lệ kích hoạt ghế bản quyền theo khối/lớp.',
            'Tùy chọn cấu hình bật/tắt nhóm tính năng phù hợp với quy chế sư phạm riêng của từng trường.',
          ],
          governanceNote:
            'Cam kết đạo đức: Nhà trường chỉ quản lý suất bản quyền, hoàn toàn không truy cập hình ảnh hay dữ liệu sinh hoạt riêng tại nhà của học sinh.',
          accent: 'teal',
        },
      ],
      offlineLeaseTitle: 'Công nghệ Chứng chỉ Bản quyền Ngoại tuyến (Ed25519 Offline Lease)',
      offlineLeaseBody:
        'Sau khi kích hoạt, máy tính học sinh được cấp chứng chỉ ký số mật mã Ed25519 lưu an toàn trong SQLCipher. Nhờ đó, ngay cả khi gia đình mất kết nối Internet nhiều ngày, mọi tính năng lịch học và AI nhận diện ánh mắt/ngáp vẫn vận hành mượt mà không gián đoạn, đồng thời chống can thiệp sửa tệp cục bộ.',
    },
    faqApp: {
      headerKicker: 'SỔ TAY HỎI – ĐÁP HỘI ĐỒNG CHẤM ĐIỂM',
      headerTitle: 'Giải đáp các câu hỏi phản biện trọng tâm',
      notesListLabel: 'DANH SÁCH CÂU HỎI PHẢN BIỆN',
      items: [
        {
          id: 'novelty',
          category: '01 · Tính mới & Sáng tạo',
          question: 'Điểm đột phá khoa học – kỹ thuật lớn nhất của đề tài EduFocus là gì?',
          summary: 'Kết hợp AI Ánh mắt/Ngáp trên RAM, Xem nhanh E2EE minh bạch và kiến trúc Local-first.',
          detailedAnswer:
            'Đề tài giải quyết trọn vẹn mâu thuẫn giữa hiệu quả giám sát học tập và quyền riêng tư trẻ em thông qua 3 đột phá: (1) Pipeline ONNX 2 tầng phân tích đồng thời hướng liếc ánh mắt (Iris Gaze), chỉ số nhắm mắt PERCLOS và cơn ngáp (Yawn MAR) ngay trên RAM với độ trễ dưới 14 ms, (2) Cơ chế xem nhanh màn hình & webcam theo yêu cầu sử dụng mã hóa đầu-cuối X25519 + AES-256-GCM tự hủy ngay sau 1 lần đọc kèm thông báo công khai cho học sinh, và (3) Mô hình cấp phép ký số Ed25519 phục vụ song song hộ gia đình và gói tập thể nhà trường.',
        },
        {
          id: 'yawn-vs-talk',
          category: '02 · Thuật toán AI',
          question: 'Làm sao hệ thống phân biệt được học sinh đang ngáp buồn ngủ với đang nói phát biểu trong lớp học trực tuyến?',
          summary: 'Dùng bộ lọc biên độ & thời lượng liên tục YawnBoutDetector (2.5–9 giây) kết hợp PERCLOS.',
          detailedAnswer:
            'Khi học sinh nói chuyện hoặc đọc bài, tỷ lệ mở miệng (MAR) dao động đóng–mở liên tục theo từng âm tiết trong vài trăm mili-giây. Ngược lại, thuật toán YawnBoutDetector của nhóm chỉ xác nhận cơn ngáp khi độ mở miệng vượt ngưỡng lớn (MAR ≥ 0.60) duy trì ổn định liên tục từ 2.5 đến 9.0 giây kèm thời gian trơ 8 giây, đồng thời kết hợp với chỉ số mí mắt PERCLOS-60s để đánh giá chính xác cơn buồn ngủ thực sự.',
        },
        {
          id: 'pedagogy',
          category: '03 · Tâm lý Sư phạm',
          question: 'Tính năng phụ huynh xem nhanh màn hình và webcam có gây tâm lý bị theo dõi lén cho học sinh không?',
          summary: 'Không chụp ngầm: chỉ hoạt động trong giờ học, bắt buộc đồng thuận trước và luôn báo Toast công khai.',
          detailedAnswer:
            'EduFocus loại bỏ hoàn toàn kiểu giám sát lén lút (stealth spyware): tính năng xem nhanh mặc định tắt, chỉ bật được khi phụ huynh và học sinh cùng xác nhận đồng thuận trên máy tính, bị khóa cứng hoàn toàn khi ngoài giờ học (Protection OFF), giới hạn tần suất tối đa 6 lần/giờ và mỗi lần phụ huynh xem đều hiển thị thông báo minh bạch trên màn hình học sinh để xây dựng sự tôn trọng hai chiều.',
        },
        {
          id: 'performance',
          category: '04 · Hiệu năng Máy tính',
          question: 'Chạy nhận diện ánh mắt 478 điểm và dịch vụ bảo vệ nền có làm nặng máy tính học tập phổ thông không?',
          summary: 'Chiếm dưới 4.5% CPU nhờ lấy mẫu thông minh 1.5–2 FPS và mô hình lượng tử hóa INT8.',
          detailedAnswer:
            'Nhóm sử dụng mô hình ONNX đã lượng tử hóa gọn nhẹ chạy 1 luồng CPU ở tần suất tối ưu 1.5–2 khung hình/giây (vừa đủ cho động học ánh mắt và cơn ngáp kéo dài hàng giây mà không cần 30 FPS tốn pin). Khi laptop yếu pin hoặc không trang bị webcam, hệ thống tự động điều chỉnh nhịp lấy mẫu hoặc lùi về chế độ bảo vệ không cần camera.',
        },
        {
          id: 'school-deploy',
          category: '05 · Thực tiễn Trường học',
          question: 'Khi triển khai Gói Tập thể cho một trường THPT, quy trình cấp phát và bảo mật dữ liệu diễn ra như thế nào?',
          summary: 'Phát mã EDU-SCH theo lớp qua CSV; trường quản lý ghế, phụ huynh giữ độc quyền dữ liệu gia đình.',
          detailedAnswer:
            'Nhà trường nhận lô mã kích hoạt EDU-SCH-XXXX-XXXX chia sẵn theo danh sách lớp để giáo viên chủ nhiệm gửi tới phụ huynh. Phụ huynh nhập mã trên ứng dụng điện thoại để mở khóa toàn bộ tính năng cho năm học đó. Về kiến trúc bảo mật, khóa giải mã E2EE chỉ trao đổi trực tiếp giữa máy tính gia đình và điện thoại phụ huynh, đảm bảo nhà trường không bao giờ tiếp cận hình ảnh hay sinh hoạt riêng tư tại nhà của học sinh.',
        },
      ],
    },
    dockTooltipSuffix: 'Nhấn để mở cửa sổ',
    copyrightLine:
      '© 2026 Dự án Khoa học Kỹ thuật EduFocus · Tác giả: Đào Duy Hưng (Lớp 11B5) & Nguyễn Trường Giang (Lớp 10C1)',
  },
  en: {
    metaTitle: 'EduFocus — Science & Educational Technology Research Project',
    skipLink: 'Skip to active application window',
    menuBar: {
      systemTitle: 'EduFocus Workspace',
      fileMenu: 'Project',
      viewMenu: 'View',
      windowMenu: 'Window',
      helpMenu: 'Jury',
      spotlightHint: 'Quick Search',
      launchpadLabel: 'All Apps',
      maximizeAction: 'Enter Full-Workspace Window',
      restoreAction: 'Restore Standard Window',
      showAllAppsAction: 'Open App Grid (Launchpad)',
      resetDesktopAction: 'Return to Overview App',
      aboutProjectTitle: 'STEM Research Project Profile — EduFocus v2.8',
      aboutProjectBody:
        'A comprehensive study-focus ecosystem for Windows 11 & Android researched and engineered by high-school students Đào Duy Hưng (Class 11B5) and Nguyễn Trường Giang (Class 10C1).',
      themeSwitchToLight: 'Switch to Light mode',
      themeSwitchToDark: 'Switch to Dark mode',
      themeLightLabel: 'Light',
      themeDarkLabel: 'Dark',
      themeSectionLabel: 'Appearance Mode',
      themeAutoLabel: 'Auto',
    },
    widgets: {
      hintBanner: 'Click any application icon on the Dock or Desktop to inspect the project and its two student creators',
      teamWidgetTitle: 'STUDENT RESEARCH AUTHORS',
      teamWidgetAction: 'Open full team profile →',
      statsWidgetTitle: 'VERIFIED ENGINEERING METRICS',
      stats: [
        { value: '1,300+', label: 'Automated Tests' },
        { value: '478 pts', label: 'In-RAM Gaze & Yawn AI' },
        { value: 'E2EE', label: 'Live Screen/Cam Check' },
        { value: 'SQLCipher', label: 'Local AES-256 Vault' },
      ],
      quickGuideTitle: 'JURY PRESENTATION TIP',
      quickGuideBody:
        'Click the green traffic-light button on any window to expand full screen for projector visibility, or click Launchpad on the Dock to jump across all 7 modules.',
    },
    apps: [
      {
        id: 'overview',
        shortName: 'EduFocus',
        windowTitle: 'EduFocus Studio — Project Overview & Interactive Live Simulator',
        subtitle: 'Executive pitch & 3-mode live demo',
        gradientClass: 'from-indigo-500 via-indigo-600 to-teal-500',
        badge: 'LIVE',
      },
      {
        id: 'authors',
        shortName: 'Authors',
        windowTitle: 'Student Authors — Meet the Two Creators of EduFocus',
        subtitle: 'Đào Duy Hưng (11B5) & Nguyễn Trường Giang (10C1)',
        gradientClass: 'from-sky-500 via-blue-600 to-indigo-600',
        badge: '02',
      },
      {
        id: 'features',
        shortName: 'Features & AI',
        windowTitle: 'Core Capabilities — AI Chatbot Shield, Gaze/Yawn AI & E2EE Snapshot',
        subtitle: 'Product modules & edge AI',
        gradientClass: 'from-teal-400 via-emerald-500 to-cyan-600',
      },
      {
        id: 'architecture',
        shortName: 'Architecture',
        windowTitle: 'System Architecture & Comparative Scientific Novelty Matrix',
        subtitle: '4 subsystems & evaluation matrix',
        gradientClass: 'from-violet-500 via-purple-600 to-indigo-700',
      },
      {
        id: 'privacy',
        shortName: 'Security',
        windowTitle: 'Data Security, Cryptography & Scientific Transparency',
        subtitle: 'SQLCipher, X25519 E2EE & technical boundaries',
        gradientClass: 'from-emerald-500 via-teal-600 to-slate-800',
      },
      {
        id: 'plans',
        shortName: 'Plans',
        windowTitle: 'Deployment Models — Family Subscriptions & School Institutional Seats',
        subtitle: 'B2C Family & B2B School licensing',
        gradientClass: 'from-amber-400 via-orange-500 to-rose-500',
      },
      {
        id: 'faq',
        shortName: 'Jury Q&A',
        windowTitle: 'Defense Notebook — Answers for the Judging Panel',
        subtitle: 'Technical & pedagogical Q&A',
        gradientClass: 'from-amber-300 via-yellow-500 to-amber-600',
      },
    ],
    spotlightPlaceholder: 'Search: Đào Duy Hưng, Nguyễn Trường Giang, Eye Gaze & Yawn, E2EE Snapshot, School Plan...',
    launchpadHeading: 'EduFocus Presentation Applications',
    launchpadSubheading: 'Select any application below to present project details and the student engineering team',
    overviewApp: {
      competitionPill: 'SCIENCE, ENGINEERING & EDUCATIONAL TECHNOLOGY PROJECT',
      headline: 'Intelligent Digital Study-Focus Ecosystem',
      headlineAccent: 'Transparent · In-RAM Vision AI · End-to-End Encrypted',
      lead:
        'EduFocus curbs digital distraction and AI homework-chatbot dependency on Windows 11 through two-stage RAM-only eye-gaze & yawn analysis, local SQLCipher encryption, and a biometric-protected Android parent companion.',
      openAuthorsBtn: 'Meet the 2 Student Authors',
      openFeaturesBtn: 'Explore Gaze AI & Live Snapshot',
      openArchitectureBtn: 'Inspect 4 Subsystems',
      syntheticNote:
        'Transparency note: All telemetry figures below use synthetic demonstration data prepared for the Judging Panel and contain zero personal student records.',
      simulatorTabs: [
        { id: 'student', label: 'Student Workspace', tag: 'Windows 11 WPF' },
        { id: 'parent', label: 'Parent Analytics', tag: 'SQLCipher Vault' },
        { id: 'mobile', label: 'Parent Mobile App', tag: 'Android · WSS & E2EE' },
      ],
      studentSim: {
        status: 'STUDY PROTECTION ON',
        notice:
          'Evening self-study window (19:30 – 21:00): AI homework-solving chatbots are paused; Google Meet, Wikipedia, and coding tools remain open.',
        timerCaption: 'ACTIVE FOCUSED STUDY SESSION',
        classTag: 'Online Class: Google Meet',
        metrics: [
          {
            label: 'Eye Gaze & Focus (estimate)',
            value: '86.4%',
            sub: 'Steady Iris Gaze · 88% cam coverage',
          },
          {
            label: 'Fatigue & Yawn Monitor',
            value: '0 yawns',
            sub: 'PERCLOS-60s: 9% (Alert posture)',
          },
          {
            label: 'Blocked Off-Task Attempts',
            value: '3 hits',
            sub: 'Best-effort count via Local CA',
          },
        ],
      },
      parentSim: {
        chartTitle: '7-Day Focused Study Duration & Alertness Overview',
        chartNote: 'Camera coverage is always displayed next to focus estimates to prevent out-of-context misinterpretation',
        days: [
          { day: 'Mon', heightClass: 'h-16', mins: '75m' },
          { day: 'Tue', heightClass: 'h-20', mins: '92m' },
          { day: 'Wed', heightClass: 'h-14', mins: '60m' },
          { day: 'Thu', heightClass: 'h-24', mins: '110m', peak: true },
          { day: 'Fri', heightClass: 'h-18', mins: '84m' },
          { day: 'Sat', heightClass: 'h-12', mins: '50m' },
          { day: 'Sun', heightClass: 'h-22', mins: '98m' },
        ],
        logs: [
          {
            title: 'Evening 19:30 – 20:55 · Math & CS Self-Study (85 min)',
            detail: '86.4% gaze focus · 1 late-session yawn detected → Suggested a 3-minute stretch break',
            pill: '88% Camera Coverage',
            tone: 'emerald',
          },
          {
            title: 'Afternoon 15:00 – 16:30 · Google Meet Group Class (90 min)',
            detail: 'Google Meet held webcam lock → Logged candidly as CameraUnavailable',
            pill: '38% Coverage · No Guessing',
            tone: 'amber',
          },
        ],
      },
      mobileSim: {
        badge: 'Direct WSS Stream · X25519 E2EE',
        deviceTitle: 'Home Study Desk PC · Active Protection Window',
        deviceSub: 'Active Plan: Institutional School Seat (EDU-SCH) · Short-TTL Remote Commands',
        snapshotAction: 'Live Screen & Webcam Check (Biometric)',
        toggleAction: 'Remote Disable (Fingerprint / Face)',
        feed: [
          {
            time: '20:42',
            text: 'On-Demand Screen & Webcam Snapshot decrypted in RAM via E2EE',
            sub: 'Student PC displayed a transparent toast notice · Server ciphertext purged immediately (Burn-on-Read)',
          },
          {
            time: '20:28',
            text: 'Early Fatigue Notice: 3 yawns detected within the past 10 minutes',
            sub: 'Prompts parent to encourage a short hydration or eye-rest break',
          },
          {
            time: '19:45',
            text: 'Sanitized Session Activity Summary (Hostnames & App Names Only)',
            sub: 'meet.google.com (45m) · code.visualstudio (30m) · wikipedia.org (10m)',
          },
        ],
      },
    },
    authorsApp: {
      headerKicker: 'STUDENT RESEARCH & ENGINEERING TEAM',
      headerTitle: 'Researched, architected, and programmed by two high-school students',
      headerDesc:
        'Inspired by firsthand student study challenges in the generative-AI era, the two co-authors engineered EduFocus across Windows system services, RAM-only computer vision, cryptography, and mobile sync.',
      members: [
        {
          id: 'hung',
          initials: 'ĐH',
          fullName: 'Đào Duy Hưng',
          badge: 'CO-AUTHOR & PROJECT DEVELOPER',
          roleTitle: 'System Architecture, Background Protection & On-Device Vision AI',
          className: '11B5',
          classLabel: 'Class',
          birthDate: '10/03/2010',
          birthLabel: 'Date of Birth',
          roleLabel: 'Role',
          roleShort: 'Student Software Developer',
          bio:
            'Architected the 6-layer .NET 10 Clean Architecture core, the tamper-resilient EduFocusProtection Windows Service, multi-layer domain blocking, and the two-stage ONNX eye-gaze & yawn analysis pipeline in RAM.',
          responsibilities: [
            'Designed Clean Architecture boundaries and the EduFocusProtection Windows Service over ACL- & binary-verified Named-Pipe IPC.',
            'Engineered the two-stage ONNX pipeline (YuNet + 478-point FaceMesh Iris) computing iris gaze vectors, EAR/PERCLOS drowsiness, and MAR yawn bouts purely in RAM.',
            'Implemented SQLCipher AES-256 + Windows DPAPI local storage and X25519 + AES-256-GCM end-to-end snapshot encryption.',
          ],
          modulesOwned: [
            'System Architecture',
            'Protection Engine & Vision AI',
            'Eye Gaze & Yawn Detection',
            'SQLCipher & E2EE Crypto',
          ],
          accent: 'indigo',
        },
        {
          id: 'giang',
          initials: 'TG',
          fullName: 'Nguyễn Trường Giang',
          badge: 'CO-AUTHOR & PROJECT DEVELOPER',
          roleTitle: 'UI/UX Design System, Study Analytics & Android Companion App',
          className: '10C1',
          classLabel: 'Class',
          birthDate: '04/12/2011',
          birthLabel: 'Date of Birth',
          roleLabel: 'Role',
          roleShort: 'Student Software Developer',
          bio:
            'Designed the student-friendly Windows WPF experience, accessible Parent Mode analytics, the .NET MAUI Android Parent Companion app, and Individual / School licensing workflows.',
          responsibilities: [
            'Crafted both the encouraging Student Workspace and keyboard/screen-reader accessible Parent Mode control center in WPF.',
            'Built 7/30/365-day study analytics, 3-second gaze calibration UI, online-class duration separation, and safe UTF-8 CSV exports.',
            'Developed the Android Parent Companion app featuring direct WSS alerts, FLAG_SECURE live snapshot viewing, and Family / School voucher activation.',
          ],
          modulesOwned: [
            'UI/UX Design System',
            'Analytics & Study Optimization',
            'Android Parent App',
            'Family & School Licensing',
          ],
          accent: 'teal',
        },
      ],
      coreValuesTitle: 'Three guiding principles of the student team',
      coreValues: [
        {
          title: 'Built for Student Well-Being',
          body: 'Supportive visuals foster intrinsic self-discipline while keeping every protection state openly visible to the student.',
        },
        {
          title: 'Privacy-Preserving Edge AI',
          body: 'Continuous gaze and yawn inference runs strictly in volatile RAM, while on-demand parent snapshots use burn-on-read E2EE.',
        },
        {
          title: 'Ready for Families & Schools',
          body: 'Supports both individual household subscriptions and school-wide seat deployments with strict family-data isolation.',
        },
      ],
    },
    featuresApp: {
      headerKicker: 'PRODUCT CAPABILITIES',
      headerTitle: 'End-to-end tools for focused self-study and transparent parental guidance',
      headerDesc:
        'Uniting desktop distraction control, physiological gaze/fatigue vision AI, and encrypted mobile accompaniment.',
      filterTabs: [
        { id: 'all', label: 'All Modules (6)' },
        { id: 'vision', label: 'Gaze & Yawn AI' },
        { id: 'remote', label: 'Live Snapshot & Control' },
        { id: 'protection', label: 'Protection & Schedules' },
        { id: 'analytics', label: 'Analytics & Licensing' },
      ],
      items: [
        {
          id: 'gaze-yawn-ai',
          category: 'vision',
          badge: 'Edge Vision Innovation',
          title: 'In-RAM Eye Gaze (Iris) & Yawn Fatigue Detection (MAR)',
          summary:
            'Two-stage ONNX inference extracts 478 facial and iris landmarks directly in RAM to evaluate screen gaze and early drowsiness.',
          highlights: [
            'Head-Pose + Iris Gaze fusion catches silent off-screen phone glancing even when the head stays facing forward.',
            'YawnBoutDetector (MAR ≥ 0.60 sustained 2.5–9s) separates true yawning from speaking during online classes.',
            'Computes PERCLOS-60s with a 3-second personal gaze calibration and zero periodic frames written to disk.',
          ],
          metricTag: '478 Landmarks · P95 ≤ 14 ms · 0 Periodic Disk Frames',
        },
        {
          id: 'live-snapshot-e2ee',
          category: 'remote',
          badge: 'Instant Accompaniment',
          title: 'On-Demand Screen & Webcam Check from Parent Phone (E2EE)',
          summary:
            'Licensed parents can request an instant screen and webcam check from the Android app during active study hours.',
          highlights: [
            'X25519 + AES-256-GCM end-to-end encryption ensures the relay server stays blind and deletes ciphertext on first read (Burn-on-Read).',
            'Strictly gated to active Protection hours, requires mobile biometric auth, and always shows a transparent toast to the student.',
            'Android viewer enforces FLAG_SECURE against screen recording and purges decrypted bitmaps after 120 seconds.',
          ],
          metricTag: 'X25519 + AES-256-GCM · Burn-on-Read · Full Transparency',
        },
        {
          id: 'chatbot-shield',
          category: 'protection',
          badge: 'Distraction Shield',
          title: 'Scheduled AI Chatbot & Entertainment App Blocking',
          summary:
            'Pauses instant homework-solving chatbots (ChatGPT, Claude, Gemini, Copilot, Perplexity, DeepSeek…) during scheduled study blocks.',
          highlights: [
            'Combines hosts loopback, a supportive local HTTP/HTTPS block page (ephemeral session CA), and browser DoH policy guards.',
            'Supports self-expiring temporary allowlists when assignments permit supervised research.',
            'Preserves default allowlists for Google Meet, Microsoft Teams, Zoom, and Classroom.',
          ],
          metricTag: 'Hosts Loopback · Ephemeral CA · Crash-Safe Rollback',
        },
        {
          id: 'service-pin',
          category: 'protection',
          badge: 'Tamper Resilience',
          title: 'EduFocusProtection Service & PBKDF2 Parent PIN',
          summary:
            'Maintains study schedules even if the UI window closes and protects configuration changes behind cryptographic parent authentication.',
          highlights: [
            '6–8 digit PIN hashed with ≥ 600,000 PBKDF2-SHA256 iterations, 15-minute lockout, and one-time recovery code.',
            'ACL- and binary-verified Named-Pipe IPC between the desktop UI and LocalSystem Windows Service.',
            '5-minute TTL remote protection toggles from the paired parent smartphone.',
          ],
          metricTag: 'PBKDF2 600K · Windows Service SCM · IPC ACL',
        },
        {
          id: 'study-analytics',
          category: 'analytics',
          badge: 'Contextual Insights',
          title: '7/30/365-Day Study Analytics & Online Class Tracking',
          summary:
            'Separates focused study, idle breaks, Meet/Teams/Zoom class time, yawn frequency, and weekly attention trends.',
          highlights: [
            'Always pairs attention estimates with Camera Coverage (%) so low light or busy cameras are never misread.',
            'Formula-injection-safe UTF-8 CSV exports for offline parent review.',
            'Built-in direct WSS real-time push channel requiring zero Google Play Services.',
          ],
          metricTag: '7/30-Day Charts · Safe CSV Export · Direct WSS',
        },
        {
          id: 'b2c-b2b-licensing',
          category: 'analytics',
          badge: 'Real-World Rollout',
          title: 'Individual Family Plans & Institutional School Seat Licensing',
          summary:
            'Designed for sustainable real-world adoption across both individual households and school-wide cohorts.',
          highlights: [
            'Parents purchase Monthly or Yearly Family plans directly in the app via instant QR/in-app checkout.',
            'Schools purchase bulk Seat Pools and distribute EDU-SCH-XXXX-XXXX activation codes by class.',
            'Ed25519 cryptographically signed offline license leases keep desktop features running smoothly during internet outages.',
          ],
          metricTag: 'Family & School Plans · EDU-SCH Vouchers · Ed25519 Lease',
        },
      ],
    },
    architectureApp: {
      headerKicker: 'SYSTEM ARCHITECTURE & SCIENTIFIC NOVELTY',
      headerTitle: 'Four cohesive subsystems verified by 1,300+ automated tests',
      headerDesc:
        'Engineered with strict Clean Architecture boundaries across Windows services, on-device neural inference, and encrypted mobile sync.',
      subsystems: [
        {
          id: 'os-service',
          code: 'SUBSYSTEM 01',
          title: 'OS Protection Core & Multi-Layer Blocking',
          techLine: '.NET 10 · Windows Service (LocalSystem) · Named-Pipe IPC · Local HTTPS CA',
          overview:
            'Decouples the WPF interface from a resilient background Windows Service that enforces study schedules and rolls back network policies cleanly after unexpected power loss.',
          specs: [
            { label: 'IPC Boundary', value: 'Named Pipes with ACLs & mutual binary path verification' },
            { label: 'Domain Guard', value: 'Hosts loopback + HTTPS block page + Browser DoH policy' },
            { label: 'App Guard', value: 'Graceful WM_CLOSE prioritized before process termination' },
            { label: 'Clock Integrity', value: 'Monotonic clock cross-check detects wall-clock tampering' },
          ],
          guarantees: [
            'Local session Root CA is trusted strictly while Protection is ON and removed immediately when OFF.',
            'Automatically resumes interrupted study sessions after mid-schedule system reboots.',
          ],
        },
        {
          id: 'vision-ai',
          code: 'SUBSYSTEM 02',
          title: 'Two-Stage In-RAM Computer Vision Pipeline',
          techLine: 'OpenCvSharp4 · ONNX Runtime · YuNet + 478-Point FaceMesh Iris',
          overview:
            'Evaluates head pose, iris gaze vectors, eyelid closure (EAR/PERCLOS-60s), and yawning bouts (MAR) at 1.5–2 FPS on mainstream CPUs.',
          specs: [
            { label: 'Inference Cost', value: 'P95 ≤ 14 ms on standard laptop CPUs (1-thread INT8 ONNX)' },
            { label: 'Signals', value: 'Iris Gaze Ratio · EAR/PERCLOS-60s · Yawn MAR Bout Filter' },
            { label: 'Calibration', value: '3-second center-screen gaze offset calibration' },
            { label: 'Contention Safe', value: 'Logs CameraUnavailable when Meet/Teams holds the webcam' },
          ],
          guarantees: [
            'All periodic monitoring frame buffers are deterministically disposed inside finally blocks.',
            'Zero facial identity embeddings are ever computed or stored.',
          ],
        },
        {
          id: 'crypto-vault',
          code: 'SUBSYSTEM 03',
          title: 'Local Cryptographic Vault & E2EE Snapshot Channel',
          techLine: 'SQLCipher AES-256 · Windows DPAPI · X25519 + HKDF + AES-256-GCM',
          overview:
            'Encrypts all local records with SQLCipher on the family PC and secures on-demand mobile snapshots with forward-secret end-to-end encryption.',
          specs: [
            { label: 'Local Storage', value: 'SQLCipher 256-bit across primary DB, WAL, and backups' },
            { label: 'Key Wrapping', value: '32-byte random key protected by Windows DPAPI + ACLs' },
            { label: 'Snapshot E2EE', value: 'Ephemeral X25519 + AES-256-GCM pinned per parent device' },
            { label: 'License Proof', value: 'Ed25519 asymmetric signatures prevent local tamper' },
          ],
          guarantees: [
            'LogSanitizer redacts PINs, tokens, and full URLs prior to writing diagnostic logs.',
            'Encrypted snapshot blobs (≤ 512 KB) are deleted immediately upon first mobile fetch (Burn-on-Read).',
          ],
        },
        {
          id: 'mobile-cloud',
          code: 'SUBSYSTEM 04',
          title: 'Android Parent Companion & Licensing Backend',
          techLine: 'ASP.NET Core .NET 10 · .NET MAUI Android · Direct WSS · Billing Engine',
          overview:
            'Connects parent smartphones via one-time QR pairing for real-time WSS alerts, biometric remote controls, and Individual or School subscription management.',
          specs: [
            { label: 'Push Stream', value: 'Direct secure WebSocket (WSS) with zero Play Services' },
            { label: 'Biometric Gate', value: 'AndroidX BiometricPrompt required for disable & snapshot' },
            { label: 'Screen Shield', value: 'Android FLAG_SECURE + 120-second RAM auto-purge' },
            { label: 'Plans', value: 'Individual B2C Checkout & Institutional EDU-SCH-* Seats' },
          ],
          guarantees: [
            'School administrators manage seat counts only and have zero cryptographic or API access to home student data.',
            'Short command TTLs (60s–5m) ensure offline commands never fire unexpectedly hours later.',
          ],
        },
      ],
      comparisonTitle: 'Comparative Evaluation Matrix',
      comparisonCols: [
        'Technical & Pedagogical Criterion',
        'Manual Router / DNS Rules',
        'Conventional Monitoring Tools',
        'EduFocus Project Solution',
      ],
      comparisonRows: [
        [
          'Focus & fatigue intelligence',
          'None',
          'Mouse/keyboard counters or intrusive recordings',
          'In-RAM Eye Gaze (Iris) + Yawn (MAR) + PERCLOS-60s',
        ],
        [
          'Remote screen & webcam check',
          'Unsupported',
          'Plaintext cloud uploads, often hidden stealth mode',
          'Burn-on-Read E2EE + Mandatory transparent student toast',
        ],
        [
          'Home data security',
          'No session analytics',
          'Mandatory centralized vendor cloud storage',
          'Local-first SQLCipher + DPAPI; opt-in encrypted sync',
        ],
        [
          'Family & school rollout',
          'Impractical at scale',
          'Lacks school-vs-family privacy isolation',
          'Individual Family plans & privacy-isolated School Seat Pools',
        ],
      ],
      workflowTitle: 'Five-step consensus-first family workflow',
      workflowSteps: [
        {
          num: '01',
          title: 'Dialogue & Setup',
          desc: 'Parent and student agree on study goals, set a secure PIN, and calibrate webcam gaze in 3 seconds.',
        },
        {
          num: '02',
          title: 'Plan & Pairing',
          desc: 'Pair the parent phone via QR and activate an Individual Plan or School Seat Code.',
        },
        {
          num: '03',
          title: 'Scheduled Focus',
          desc: 'AI homework chatbots pause automatically on schedule while online class tools stay open.',
        },
        {
          num: '04',
          title: 'RAM AI & Guidance',
          desc: 'Tracks gaze and yawning in RAM; supports WSS alerts and transparent E2EE parent checks.',
        },
        {
          num: '05',
          title: 'Review & Grow',
          desc: 'Celebrate weekly focus milestones together using objective coverage-contextualized charts.',
        },
      ],
    },
    privacyApp: {
      headerKicker: 'DATA SECURITY & RESEARCH ETHICS',
      headerTitle: 'Cryptographic child-data protection paired with candid scientific boundaries',
      headerDesc:
        'Engineered under strict Privacy-by-Design principles alongside honest disclosure of hardware and OS limits.',
      commitmentsTitle: 'Architectural security & privacy commitments',
      commitments: [
        {
          title: 'Local-First SQLCipher AES-256 Storage',
          detail:
            'Study history on the PC is encrypted at rest with SQLCipher using a 32-byte machine-bound Windows DPAPI key.',
        },
        {
          title: 'Zero-Knowledge E2EE for On-Demand Snapshots',
          detail:
            'Live snapshots work strictly during active protection hours, encrypt to the parent phone’s X25519 key, self-destruct on first read, and always notify the student.',
        },
        {
          title: 'Strict School-to-Family Data Isolation',
          detail:
            'Institutional school vouchers grant seat entitlements without giving school staff any access to home screenshots, webcam checks, or activity logs.',
        },
        {
          title: 'Unconditional Right to Erase Data',
          detail:
            'Parents can wipe local records via PIN or cascade-delete cloud family data anytime—even if a subscription has expired.',
        },
      ],
      boundariesTitle: 'Verified technical boundaries (Scientific disclosure)',
      boundaries: [
        {
          title: 'Consumer webcam focus metrics are supportive estimates',
          detail:
            'Standard webcams vary with lighting, eyewear, and posture; metrics are estimates paired with camera coverage, never absolute disciplinary proof.',
        },
        {
          title: 'Online class webcam priority',
          detail:
            'On Windows PCs without Multi-App Camera sharing, when Google Meet or Teams locks the webcam, EduFocus records CameraUnavailable rather than disrupting class.',
        },
        {
          title: 'Best-effort hosts & process boundaries',
          detail:
            'Local domain blocking is best-effort and can be bypassed if a student shares an OS Administrator account or uses external VPN tools.',
        },
      ],
    },
    plansApp: {
      headerKicker: 'DEPLOYMENT & LICENSING MODELS',
      headerTitle: 'Tailored for Individual Families and School-Wide Cohorts',
      headerDesc:
        'Ed25519 cryptographically signed licensing supports both direct household subscriptions and institutional school deployments.',
      tiers: [
        {
          id: 'individual',
          badge: 'B2C · FOR PARENTS & HOUSEHOLDS',
          name: 'Individual & Family Plan',
          audience: 'Subscribed directly inside the EduFocus Parent mobile app (Monthly / Yearly)',
          summary:
            'Ideal for families managing 1–3 study computers at home with full AI focus insights and mobile accompaniment.',
          highlights: [
            'Unlocks full 478-point In-RAM Eye Gaze & Yawn Fatigue AI analytics.',
            'Real-time WSS mobile alerts and biometric remote protection toggles.',
            'On-demand E2EE Live Screen & Webcam checks during active study hours.',
            'Instant activation via VietQR / in-app checkout.',
          ],
          governanceNote: 'Includes trial onboarding and unconditional access to data export and deletion.',
          accent: 'indigo',
        },
        {
          id: 'school',
          badge: 'B2B · FOR SCHOOLS & INSTITUTIONS',
          name: 'Institutional School Seat Plan',
          audience: 'Middle schools, high schools, and academies licensing cohorts per academic year',
          summary:
            'Equips hundreds or thousands of students with healthy home self-study habits under a unified school seat contract.',
          highlights: [
            'Batch issuance of EDU-SCH-XXXX-XXXX seat codes organized by class (CSV export for homeroom teachers).',
            'Parents redeem the school code on their phone in seconds with zero individual payment friction.',
            'School dashboard tracks aggregate seat activation rates by grade/class.',
            'Configurable feature policies aligned with school pedagogical guidelines.',
          ],
          governanceNote:
            'Privacy guarantee: School admins manage seat allocation only and never access private home snapshots or family study logs.',
          accent: 'teal',
        },
      ],
      offlineLeaseTitle: 'Offline-Resilient Ed25519 Signed License Leases',
      offlineLeaseBody:
        'Activated desktops cache an Ed25519-signed license lease inside SQLCipher. Weekly schedules and on-device Gaze/Yawn AI continue uninterrupted during multi-day internet outages while preventing local file tampering.',
    },
    faqApp: {
      headerKicker: 'JURY DEFENSE NOTEBOOK',
      headerTitle: 'Key Answers for the Judging Panel',
      notesListLabel: 'EVALUATION QUESTIONS',
      items: [
        {
          id: 'novelty',
          category: '01 · Core Innovation',
          question: 'What is the primary scientific and engineering breakthrough of EduFocus?',
          summary: 'Unites RAM-only Gaze/Yawn AI, Burn-on-Read E2EE checks, and local-first cryptography.',
          detailedAnswer:
            'EduFocus reconciles effective study guidance with child data protection through three innovations: (1) a two-stage ONNX pipeline computing iris gaze vectors, PERCLOS drowsiness, and yawn bouts purely in RAM in under 14 ms, (2) on-demand X25519 + AES-256-GCM end-to-end encrypted screen/webcam checks with burn-on-read server deletion and mandatory student notifications, and (3) Ed25519 offline-capable licensing supporting both families and privacy-isolated school cohorts.',
        },
        {
          id: 'yawn-vs-talk',
          category: '02 · Vision Algorithm',
          question: 'How does the AI distinguish yawning from normal speaking during an online class?',
          summary: 'Temporal YawnBoutDetector (MAR ≥ 0.60 sustained 2.5–9s) combined with PERCLOS.',
          detailedAnswer:
            'Speech causes rapid syllable-level mouth opening and closing oscillations every few hundred milliseconds. By contrast, YawnBoutDetector requires sustained wide mouth aperture (MAR ≥ 0.60) lasting continuously for 2.5 to 9.0 seconds followed by an 8-second refractory cooldown, cross-checked against 60-second eyelid closure (PERCLOS) to confirm genuine fatigue.',
        },
        {
          id: 'pedagogy',
          category: '03 · Student Trust',
          question: 'How do on-demand screen and webcam checks avoid becoming covert surveillance?',
          summary: 'Zero stealth mode: strictly active-hours only, dual consent, and visible student toast.',
          detailedAnswer:
            'Live snapshots are disabled by default, require explicit parent PIN setup and family dialogue, are hard-blocked whenever Protection is OFF outside study hours, enforce strict hourly rate limits, and display an immediate transparent banner on the student PC every single time a check occurs.',
        },
        {
          id: 'performance',
          category: '04 · Laptop Overhead',
          question: 'Does 478-point landmark inference slow down mainstream student laptops?',
          summary: 'Under 4.5% CPU via quantized INT8 single-thread ONNX at 1.5–2 FPS.',
          detailedAnswer:
            'Eye-gaze drift and multi-second yawning dynamics are captured accurately at 1.5–2 FPS without wasteful 30 FPS video processing. Single-thread quantized ONNX keeps CPU overhead under 4.5% and automatically throttles on low battery.',
        },
        {
          id: 'school-deploy',
          category: '05 · School Rollout',
          question: 'How does Institutional School Licensing protect family privacy at home?',
          summary: 'Schools distribute EDU-SCH seat codes; encryption keys stay strictly between parent & home PC.',
          detailedAnswer:
            'Schools issue class-grouped EDU-SCH activation codes that unlock parent entitlements. Because X25519 snapshot keys are exchanged directly between the home PC and the paired parent smartphone, school administrators have zero technical ability to view home screenshots, webcam images, or family study logs.',
        },
      ],
    },
    dockTooltipSuffix: 'Click to open app',
    copyrightLine:
      '© 2026 EduFocus STEM Project · Student Authors: Đào Duy Hưng (Class 11B5) & Nguyễn Trường Giang (Class 10C1)',
  },
};
