export type Locale = 'vi' | 'en';

export type FeatureCategory = 'all' | 'protection' | 'intelligence' | 'privacy';

export interface StudentAuthor {
  readonly id: 'hung' | 'giang';
  readonly initials: string;
  readonly badge: string;
  readonly fullName: string;
  readonly subtitle: string;
  readonly className: string;
  readonly classLabel: string;
  readonly birthDate: string;
  readonly birthLabel: string;
  readonly role: string;
  readonly roleLabel: string;
  readonly summary: string;
  readonly contributions: readonly string[];
  readonly tags: readonly string[];
  readonly accent: 'indigo' | 'teal';
}

export interface ArchitectureLayer {
  readonly id: string;
  readonly code: string;
  readonly title: string;
  readonly subtitle: string;
  readonly description: string;
  readonly specs: readonly { readonly label: string; readonly value: string }[];
  readonly highlights: readonly string[];
}

export interface FeatureItem {
  readonly id: string;
  readonly category: Exclude<FeatureCategory, 'all'>;
  readonly iconName: 'shield' | 'eye' | 'key' | 'sliders' | 'clock' | 'barChart' | 'smartphone';
  readonly span: 'wide' | 'normal';
  readonly accent: 'indigo' | 'teal' | 'amber';
  readonly tag: string;
  readonly title: string;
  readonly description: string;
  readonly footer: string;
}

export interface ComparisonRow {
  readonly criterion: string;
  readonly manual: string;
  readonly spyware: string;
  readonly edufocus: string;
}

export interface WorkflowStep {
  readonly step: string;
  readonly title: string;
  readonly actor: string;
  readonly description: string;
  readonly technicalNote: string;
}

export interface FaqItem {
  readonly question: string;
  readonly tag: string;
  readonly answer: string;
}

export interface LandingLocaleContent {
  readonly metaTitle: string;
  readonly skipLink: string;
  readonly nav: {
    readonly projectBadge: string;
    readonly items: readonly { readonly label: string; readonly href: string }[];
    readonly authorsCta: string;
    readonly downloadCta: string;
    readonly menuLabel: string;
  };
  readonly hero: {
    readonly competitionTag: string;
    readonly versionTag: string;
    readonly titleLead: string;
    readonly titleHighlight: string;
    readonly subtitle: string;
    readonly primaryCta: string;
    readonly secondaryCta: string;
    readonly sourceCta: string;
    readonly juryNote: string;
    readonly metrics: readonly {
      readonly value: string;
      readonly label: string;
      readonly detail: string;
    }[];
    readonly simulator: {
      readonly caption: string;
      readonly tabs: readonly {
        readonly id: 'student' | 'parent' | 'mobile';
        readonly label: string;
        readonly platform: string;
      }[];
      readonly studentView: {
        readonly windowTitle: string;
        readonly statusBadge: string;
        readonly transparencyTitle: string;
        readonly transparencyBody: string;
        readonly timerLabel: string;
        readonly timerValue: string;
        readonly scheduleText: string;
        readonly activeClassBadge: string;
        readonly cards: readonly {
          readonly label: string;
          readonly value: string;
          readonly sub: string;
        }[];
      };
      readonly parentView: {
        readonly windowTitle: string;
        readonly statusBadge: string;
        readonly chartTitle: string;
        readonly chartSubtitle: string;
        readonly weeklyBars: readonly {
          readonly day: string;
          readonly heightClass: string;
          readonly minutes: string;
          readonly active?: boolean;
        }[];
        readonly sessions: readonly {
          readonly title: string;
          readonly meta: string;
          readonly badge: string;
          readonly tone: 'good' | 'warn';
        }[];
      };
      readonly mobileView: {
        readonly headerTitle: string;
        readonly streamBadge: string;
        readonly deviceName: string;
        readonly deviceMeta: string;
        readonly biometricAction: string;
        readonly events: readonly {
          readonly time: string;
          readonly title: string;
          readonly detail: string;
        }[];
      };
    };
  };
  readonly authors: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly countBadge: string;
    readonly members: readonly StudentAuthor[];
    readonly valuesHeading: string;
    readonly coreValues: readonly {
      readonly title: string;
      readonly description: string;
    }[];
  };
  readonly problem: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly contextCards: readonly {
      readonly stat: string;
      readonly title: string;
      readonly body: string;
    }[];
    readonly matrixTitle: string;
    readonly matrixHeaders: {
      readonly criterion: string;
      readonly manual: string;
      readonly spyware: string;
      readonly edufocus: string;
    };
    readonly rows: readonly ComparisonRow[];
  };
  readonly architecture: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly layers: readonly ArchitectureLayer[];
  };
  readonly features: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly filters: readonly { readonly id: FeatureCategory; readonly label: string }[];
    readonly items: readonly FeatureItem[];
  };
  readonly workflow: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly steps: readonly WorkflowStep[];
  };
  readonly privacy: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly commitmentsTitle: string;
    readonly commitmentsBadge: string;
    readonly commitments: readonly { readonly title: string; readonly detail: string }[];
    readonly limitsTitle: string;
    readonly limitsBadge: string;
    readonly limits: readonly { readonly title: string; readonly detail: string }[];
    readonly docLinks: readonly { readonly label: string; readonly href: string }[];
  };
  readonly faq: {
    readonly kicker: string;
    readonly heading: string;
    readonly description: string;
    readonly items: readonly FaqItem[];
  };
  readonly footer: {
    readonly tagline: string;
    readonly projectColTitle: string;
    readonly docsColTitle: string;
    readonly authorsColTitle: string;
    readonly copyright: string;
    readonly privacyFootnote: string;
  };
}

const REPO_URL = 'https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus';

export const LANDING_CONTENT: Record<Locale, LandingLocaleContent> = {
  vi: {
    metaTitle:
      'EduFocus — Dự án Khoa học Kỹ thuật & Công nghệ Giáo dục | Đồng hành học tập tập trung trên Windows',
    skipLink: 'Chuyển tới nội dung chính',
    nav: {
      projectBadge: 'Dự án KHKT · MIT',
      items: [
        { label: 'Nhóm tác giả', href: '#nhom-tac-gia' },
        { label: 'Tính cấp thiết', href: '#van-de' },
        { label: 'Kiến trúc & Điểm mới', href: '#kien-truc' },
        { label: 'Tính năng', href: '#tinh-nang' },
        { label: 'Đạo đức & Riêng tư', href: '#quyen-rieng-tu' },
        { label: 'Phản biện FAQ', href: '#faq' },
      ],
      authorsCta: 'Hồ sơ 2 tác giả',
      downloadCta: 'Bản phát hành',
      menuLabel: 'Mở menu điều hướng',
    },
    hero: {
      competitionTag: 'DỰ ÁN KHOA HỌC KỸ THUẬT & CÔNG NGHỆ GIÁO DỤC',
      versionTag: '.NET 10 LTS · Windows 11 & Android',
      titleLead: 'Đồng hành rèn luyện sự tập trung khi tự học trên máy tính —',
      titleHighlight: 'minh bạch, bảo mật cục bộ và không do thám.',
      subtitle:
        'Đề tài nghiên cứu và xây dựng hệ sinh thái Local-first giúp học sinh chủ động quản lý khung giờ tự học, kiểm soát truy cập chatbot AI gây lệ thuộc, ước lượng mức độ tập trung bằng thị giác máy tính ngay trên bộ nhớ RAM (0 ảnh/video lưu đĩa) và mã hóa toàn bộ cơ sở dữ liệu bằng SQLCipher ngay tại máy tính gia đình.',
      primaryCta: 'Khám phá điểm mới kỹ thuật',
      secondaryCta: 'Xem đội ngũ 2 học sinh thực hiện',
      sourceCta: 'Tải bộ cài & Mã nguồn (MSI / APK)',
      juryNote:
        'Hồ sơ thuyết trình trực tuyến phục vụ Hội đồng chấm điểm: mọi số liệu trên khung mô phỏng là dữ liệu giả lập minh họa kiến trúc, tuyệt đối không thu thập dữ liệu thật của học sinh.',
      metrics: [
        {
          value: '1.300+',
          label: 'Kiểm thử tự động (Unit & Integration)',
          detail: 'Xác minh xuyên suốt Desktop, Windows Service, Cloud API và Android Core',
        },
        {
          value: '0 Byte',
          label: 'Ảnh / Video webcam lưu xuống ổ cứng',
          detail: 'Xử lý 1–2 FPS bằng OpenCV + ONNX trên RAM rồi hủy vùng nhớ tức thì',
        },
        {
          value: 'SQLCipher',
          label: 'Mã hóa AES-256 + Khóa Windows DPAPI',
          detail: 'Kết hợp băm mã PIN PBKDF2-SHA256 ≥ 600.000 vòng lặp chống dò mật khẩu',
        },
        {
          value: '4 Phân hệ',
          label: 'Hệ sinh thái phần mềm hoàn chỉnh',
          detail: 'WPF UI · Windows Service nền · Cloud Relay Docker · App Android .NET MAUI',
        },
      ],
      simulator: {
        caption:
          'Mô phỏng tương tác 3 góc nhìn thực tế của hệ thống EduFocus (bấm chuyển tab để kiểm chứng luồng minh bạch giữa Học sinh & Phụ huynh).',
        tabs: [
          { id: 'student', label: 'Không gian Học sinh', platform: 'Windows 11 WPF' },
          { id: 'parent', label: 'Báo cáo Parent Mode', platform: 'Phân tích cục bộ' },
          { id: 'mobile', label: 'App Phụ huynh', platform: 'Android · WSS Live' },
        ],
        studentView: {
          windowTitle: 'EduFocus · Không gian Học sinh (Dữ liệu mô phỏng)',
          statusBadge: 'BẢO VỆ ĐANG BẬT',
          transparencyTitle: 'Thông báo đồng thuận minh bạch:',
          transparencyBody:
            'Khung giờ tự học buổi tối (19:30 – 21:00) đang hoạt động. Các tên miền chatbot AI giải bài hộ tạm khóa; Google Meet, Wikipedia và VS Code luôn trong danh sách cho phép.',
          timerLabel: 'PHIÊN TỰ HỌC ĐANG GHI NHẬN CỤC BỘ',
          timerValue: '01:24:18',
          scheduleText: 'Lưu trữ mã hóa SQLCipher · Không gửi URL hay hình ảnh ra ngoài',
          activeClassBadge: 'Lớp trực tuyến: Google Meet',
          cards: [
            {
              label: 'Ước lượng tập trung',
              value: '84,5%',
              sub: 'Độ phủ camera: 88% (Tin cậy cao)',
            },
            {
              label: 'Thời lượng lớp online',
              value: '46 phút',
              sub: 'Nhận diện Meet / Teams / Zoom',
            },
            {
              label: 'Truy cập ngoài lịch đã chặn',
              value: '3 lượt',
              sub: 'Trang chặn cục bộ không phán xét',
            },
          ],
        },
        parentView: {
          windowTitle: 'EduFocus · Bảng điều khiển Parent Mode (Mở khóa PBKDF2 PIN)',
          statusBadge: 'TỰ KHÓA SAU 5 PHÚT IDLE',
          chartTitle: 'Biểu đồ thời lượng tự học 7 ngày gần nhất',
          chartSubtitle: 'Luôn hiển thị Độ phủ camera ngay cạnh tỷ lệ tập trung để tránh suy diễn sai ngữ cảnh',
          weeklyBars: [
            { day: 'T2', heightClass: 'h-20', minutes: '75p' },
            { day: 'T3', heightClass: 'h-24', minutes: '92p' },
            { day: 'T4', heightClass: 'h-16', minutes: '60p' },
            { day: 'T5', heightClass: 'h-28', minutes: '110p', active: true },
            { day: 'T6', heightClass: 'h-22', minutes: '84p' },
            { day: 'T7', heightClass: 'h-14', minutes: '50p' },
            { day: 'CN', heightClass: 'h-26', minutes: '98p' },
          ],
          sessions: [
            {
              title: 'Phiên tối 19:30 – 20:55 · Tự học Toán & Lập trình (85 phút)',
              meta: 'Tập trung ước lượng: 84,5% · Đã xuất chuẩn CSV UTF-8 an toàn công thức',
              badge: 'Độ phủ camera 88%',
              tone: 'good',
            },
            {
              title: 'Phiên chiều 15:00 – 16:30 · Học nhóm trên Google Meet (90 phút)',
              meta: 'Google Meet giữ quyền webcam → Hệ thống tự ghi nhận CameraUnavailable',
              badge: 'Độ phủ 38% · Không suy đoán',
              tone: 'warn',
            },
          ],
        },
        mobileView: {
          headerTitle: 'EduFocus Phụ huynh · Android 8.0+ (Tùy chọn ghép nối QR)',
          streamBadge: 'WSS Trực tiếp · 0 Google Play Services',
          deviceName: 'Máy tính bàn học ở nhà · Đang bảo vệ',
          deviceMeta: 'Lệnh điều khiển từ xa có TTL 5 phút · Không bao giờ lưu mã PIN trên máy chủ',
          biometricAction: 'Tắt bảo vệ (Yêu cầu Vân tay / Khuôn mặt)',
          events: [
            {
              time: '20:55',
              title: 'Tóm tắt hoạt động phiên #24 (Chỉ tên miền/ứng dụng đã làm sạch)',
              detail: 'meet.google.com (45p) · code.visualstudio (30p) · wikipedia.org (10p)',
            },
            {
              time: '20:12',
              title: 'Ghi nhận 1 lượt chặn chatbot AI trong khung giờ tự học',
              detail: 'Không gửi URL đầy đủ, không gửi tiêu đề cửa sổ hay nội dung gõ phím',
            },
            {
              time: '22:00',
              title: 'Chế độ Giờ yên lặng (Quiet Hours 22:00 – 06:00)',
              detail: 'Tự động gộp thông báo tổng kết để không làm phiền giấc ngủ gia đình',
            },
          ],
        },
      },
    },
    authors: {
      kicker: 'Đội ngũ thực hiện đề tài',
      heading: 'Hai học sinh trực tiếp nghiên cứu, thiết kế kiến trúc và lập trình toàn bộ hệ thống',
      description:
        'Xuất phát từ chính trải nghiệm tự học trên máy tính của học sinh phổ thông trong kỷ nguyên trí tuệ nhân tạo tạo sinh, hai tác giả đã phối hợp xây dựng EduFocus từ tầng dịch vụ hệ điều hành, mô hình thị giác máy tính trên RAM đến giao diện đa nền tảng.',
      countBadge: '02 Tác giả Học sinh',
      members: [
        {
          id: 'hung',
          initials: 'ĐH',
          badge: 'ĐỒNG TÁC GIẢ & NHÀ PHÁT TRIỂN DỰ ÁN',
          fullName: 'Đào Duy Hưng',
          subtitle: 'Nghiên cứu Kiến trúc Hệ thống, Bảo mật Cục bộ & AI Thị giác máy tính',
          className: '11B5',
          classLabel: 'Lớp học',
          birthDate: '10/03/2010',
          birthLabel: 'Ngày sinh',
          role: 'Nhà phát triển phần mềm',
          roleLabel: 'Vai trò đề tài',
          summary:
            'Phụ trách thiết kế lõi Clean Architecture (.NET 10), dịch vụ nền Windows Service chống tắt trái phép, cơ chế chặn đa tầng và pipeline suy luận sự tập trung bằng ONNX Runtime ngay trên bộ nhớ RAM.',
          contributions: [
            'Thiết kế Clean Architecture 6 tầng & dịch vụ nền EduFocusProtection giao tiếp qua Named-Pipe IPC có kiểm tra ACL và chữ ký tiến trình.',
            'Xây dựng bộ máy chặn tên miền Chatbot AI kết hợp Local HTTPS Block Page (ECDSA Root CA tạm thời) và chính sách chống vượt rào DoH.',
            'Tích hợp OpenCvSharp4 + ONNX MediaPipe Face/Iris xử lý 1–2 FPS hoàn toàn trên RAM, kèm mã hóa cơ sở dữ liệu SQLCipher + khóa DPAPI.',
          ],
          tags: ['Kiến trúc hệ thống', 'Cơ chế bảo vệ & AI Camera', 'SQLCipher & Windows Service'],
          accent: 'indigo',
        },
        {
          id: 'giang',
          initials: 'TG',
          badge: 'ĐỒNG TÁC GIẢ & NHÀ PHÁT TRIỂN DỰ ÁN',
          fullName: 'Nguyễn Trường Giang',
          subtitle: 'Thiết kế Giao diện UI/UX, Phân tích Báo cáo Học tập & Ứng dụng Di động',
          className: '10C1',
          classLabel: 'Lớp học',
          birthDate: '04/12/2011',
          birthLabel: 'Ngày sinh',
          role: 'Nhà phát triển phần mềm',
          roleLabel: 'Vai trò đề tài',
          summary:
            'Phụ trách ngôn ngữ thiết kế giao diện thân thiện với tâm lý học sinh trên Windows WPF, hệ thống báo cáo học tập đa chiều, ứng dụng di động EduFocus Phụ huynh (.NET MAUI) và đồng bộ thời gian thực.',
          contributions: [
            'Thiết kế song song Không gian Học sinh không gây áp lực tâm lý và Parent Mode trực quan đạt chuẩn trợ năng bàn phím & đọc màn hình.',
            'Xây dựng thuật toán tổng hợp báo cáo ngày/tuần, phân tách thời lượng lớp học trực tuyến (Meet/Teams/Zoom) và xuất báo cáo CSV chuẩn hóa.',
            'Phát triển ứng dụng Android EduFocus Phụ huynh ghép nối mã QR một lần, nhận thông báo đẩy qua kênh WSS trực tiếp và xác thực sinh trắc học.',
          ],
          tags: ['Giao diện & Trải nghiệm (UI/UX)', 'Báo cáo & Tối ưu học tập', '.NET MAUI Android & WSS'],
          accent: 'teal',
        },
      ],
      valuesHeading: 'Ba trụ cột giá trị từ góc nhìn học sinh phát triển cho học sinh',
      coreValues: [
        {
          title: 'Thiết kế vì tâm lý học sinh',
          description:
            'Không dùng thông điệp đe dọa hay giám sát ngầm; giao diện trực quan giúp học sinh tự nhận thức thói quen làm việc sâu (Deep Work) mỗi khi ngồi vào bàn học.',
        },
        {
          title: 'An toàn & Mật mã học cục bộ',
          description:
            'Mặc định vận hành 100% ngoại tuyến không cần tài khoản; không bao giờ lưu ảnh, video hay nội dung gõ phím; mọi bản ghi đều mã hóa SQLCipher trên máy.',
        },
        {
          title: 'Đồng hành minh bạch cùng gia đình',
          description:
            'Mọi thay đổi trạng thái bảo vệ hoặc lệnh điều khiển từ xa đều hiển thị công khai trên màn hình học sinh, xây dựng sự tin tưởng thay vì đối phó.',
        },
      ],
    },
    problem: {
      kicker: 'Đặt vấn đề & Tính cấp thiết',
      heading: 'Máy tính là không gian học tập thiết yếu — nhưng chỉ cách sự xao nhãng và lệ thuộc AI đúng một thẻ trình duyệt',
      description:
        'Sự bùng nổ của các công cụ AI giải bài tức thì cùng mạng xã hội khiến học sinh dễ mất khả năng tự tư duy độc lập, trong khi các công cụ kiểm soát hiện có lại rơi vào hai thái cực: hoặc quá phức tạp kỹ thuật, hoặc xâm phạm nghiêm trọng quyền riêng tư trẻ em.',
      contextCards: [
        {
          stat: 'Thách thức #1',
          title: 'Lạm dụng Chatbot AI giải bài hộ',
          body: 'Trong giờ tự học, việc chép lời giải từ ChatGPT, Claude, Gemini hay DeepSeek làm suy giảm tư duy phản biện, nhưng phụ huynh vẫn cần mở lại nhanh khi bài tập cho phép tra cứu.',
        },
        {
          stat: 'Thách thức #2',
          title: 'Khoảng trống minh bạch thời lượng thực học',
          body: 'Ngồi trước màn hình 2 giờ không đồng nghĩa với 2 giờ tập trung: rất khó phân biệt thời gian học trên Google Meet/Zoom với thời gian mở tab giải trí hay rời khỏi bàn học.',
        },
        {
          stat: 'Thách thức #3',
          title: 'Rủi ro đạo đức từ phần mềm gián điệp thương mại',
          body: 'Nhiều phần mềm giám sát chụp ảnh màn hình định kỳ, ghi hình webcam và tải toàn bộ lịch sử URL lên đám mây bên thứ ba — tiềm ẩn nguy cơ lộ dữ liệu nhạy cảm và phá vỡ niềm tin gia đình.',
        },
      ],
      matrixTitle: 'Bảng đối chiếu giải pháp phục vụ Hội đồng đánh giá tính mới',
      matrixHeaders: {
        criterion: 'Tiêu chí đánh giá kỹ thuật & giáo dục',
        manual: 'Chặn thủ công (Router / Firewall)',
        spyware: 'Phần mềm giám sát thương mại',
        edufocus: 'Giải pháp đề tài EduFocus',
      },
      rows: [
        {
          criterion: 'Kiểm soát theo lịch học & mở quyền tạm thời (Allowlist)',
          manual: 'Phức tạp, phải đăng nhập quản trị mạng mỗi lần đổi',
          spyware: 'Có nhưng khóa cứng qua tài khoản thuê bao đám mây',
          edufocus: 'Tự động theo lịch tuần; cấp quyền tạm thời có thời hạn bằng PIN ngay trên máy',
        },
        {
          criterion: 'Bảo vệ dữ liệu hình ảnh & quyền riêng tư của học sinh',
          manual: 'Không có tính năng nhận diện tập trung',
          spyware: 'Chụp màn hình / lưu ảnh webcam hoặc gửi dữ liệu thô lên server',
          edufocus: 'Suy luận tập trung trên RAM ở 1–2 FPS rồi hủy frame ngay — 0 ảnh/video lưu đĩa',
        },
        {
          criterion: 'Kiến trúc lưu trữ & chủ quyền dữ liệu gia đình',
          manual: 'Không có báo cáo thống kê phiên học',
          spyware: 'Bắt buộc tạo tài khoản & lưu trữ tập trung trên máy chủ hãng',
          edufocus: 'Local-first mặc định với SQLCipher + DPAPI; Cloud Relay hoàn toàn tùy chọn & tự host được',
        },
        {
          criterion: 'Sự đồng thuận tâm lý & tính minh bạch với học sinh',
          manual: 'Báo lỗi mạng khó hiểu khi trang bị chặn',
          spyware: 'Thường chạy ẩn (stealth mode), dễ gây tâm lý chống đối',
          edufocus: 'Bắt buộc cam kết đồng thuận khi cài; trang chặn thân thiện & banner thông báo công khai',
        },
      ],
    },
    architecture: {
      kicker: 'Điểm mới Khoa học – Kỹ thuật',
      heading: 'Kiến trúc 4 phân hệ chuyên sâu: kết hợp an toàn hệ điều hành, AI trên thiết bị và mật mã học',
      description:
        'Bấm vào từng phân hệ bên dưới để xem chi tiết thiết kế kỹ thuật, giao thức bảo mật và cơ chế xử lý lỗi thực tế đã được nhóm tác giả hiện thực hóa trong mã nguồn.',
      layers: [
        {
          id: 'service',
          code: 'PHÂN HỆ 01',
          title: 'Dịch vụ nền EduFocusProtection & Cơ chế chặn đa tầng',
          subtitle: 'Windows Service (LocalSystem) + Named-Pipe IPC xác thực tiến trình + Local HTTPS Block Page',
          description:
            'Tách biệt hoàn toàn giao diện người dùng (WPF) với lõi bảo vệ chạy dưới dạng Windows Service nền. Ngay cả khi cửa sổ giao diện đóng hoặc gặp sự cố, dịch vụ vẫn duy trì chính sách bảo vệ và tự phục hồi qua Windows Service Control Manager (SCM).',
          specs: [
            { label: 'Giao thức IPC', value: 'Named Pipe + Kiểm tra ACL & đường dẫn ảnh thực thi' },
            { label: 'Chặn tên miền', value: 'Hosts Loopback + Trang chặn HTTP/HTTPS (ECDSA CA tạm thời)' },
            { label: 'Chống vượt DoH', value: 'Quản lý chính sách Secure DNS Chrome / Edge / Brave / Firefox' },
            { label: 'Đóng ứng dụng', value: 'Ưu tiên tín hiệu WM_CLOSE an toàn dữ liệu trước khi thu hồi' },
          ],
          highlights: [
            'Chứng chỉ Root CA cục bộ chỉ được cài đặt khi Bảo vệ BẬT và tự động gỡ sạch ngay khi TẮT hoặc gỡ cài đặt MSI.',
            'Tự động khôi phục trạng thái tệp hosts và chính sách trình duyệt an toàn nếu máy tính mất điện đột ngột.',
          ],
        },
        {
          id: 'ai-ram',
          code: 'PHÂN HỆ 02',
          title: 'Pipeline AI Thị giác máy tính không lưu trữ (Zero-Storage RAM AI)',
          subtitle: 'OpenCvSharp4 + ONNX Runtime (MediaPipe Face / Iris) chạy 100% ngoại tuyến trên CPU',
          description:
            'Giải quyết mâu thuẫn giữa nhận diện mất tập trung và quyền riêng tư hình ảnh: luồng khung hình độ phân giải thấp chỉ tồn tại trong bộ nhớ khả biến (RAM) vài chục mili-giây để trích xuất góc nhìn/trạng thái, sau đó bị giải phóng ngay lập tức.',
          specs: [
            { label: 'Tần suất lấy mẫu', value: '1 – 2 FPS (Tiết kiệm CPU < 3–5% trên máy phổ thông)' },
            { label: '5 Trạng thái suy luận', value: 'Tập trung · Xao nhãng · Vắng mặt · Buồn ngủ · Camera bận' },
            { label: 'Chống suy diễn sai', value: 'Luôn gắn kèm Độ phủ camera (%) & Hệ số tin cậy' },
            { label: 'Tương thích học online', value: 'Tự chuyển CameraUnavailable khi Meet/Teams giữ webcam' },
          ],
          highlights: [
            'Tuyệt đối không tạo vector định danh khuôn mặt (No Face Embedding), không ghi file tạm, không truyền luồng hình qua mạng.',
            'Có công cụ kiểm tra ánh sáng và góc ngồi trực tiếp (Camera Check) chỉ mở khi người dùng thao tác cấu hình.',
          ],
        },
        {
          id: 'crypto',
          code: 'PHÂN HỆ 03',
          title: 'Bảo mật Mật mã học Cục bộ & Toàn vẹn Dữ liệu',
          subtitle: 'SQLCipher AES-256 + Windows DPAPI Key Wrapping + PBKDF2-SHA256',
          description:
            'Toàn bộ nhật ký phiên học, cấu hình lịch và bản sao lưu đều nằm trong cơ sở dữ liệu SQLite mã hóa SQLCipher. Khóa mã hóa 32 byte gắn chặt với phần cứng máy tính qua Windows DPAPI và thư mục dữ liệu được khóa quyền ACL.',
          specs: [
            { label: 'Mã hóa lưu trữ', value: 'SQLCipher 256-bit (mã hóa cả tệp DB chính, WAL và Backup)' },
            { label: 'Bảo vệ khóa gốc', value: 'Windows DPAPI LocalMachine + ACL Administrators/SYSTEM' },
            { label: 'Xác thực Phụ huynh', value: 'PBKDF2-SHA256 (≥ 600.000 vòng) + Khóa chống dò 15 phút' },
            { label: 'Chống sửa giờ máy', value: 'Phát hiện nhảy đồng hồ hệ thống (Clock-Jump Tamper Audit)' },
          ],
          highlights: [
            'Bộ lọc LogSanitizer tự động che khuất mã PIN, mã khôi phục, bearer token và đường dẫn URL đầy đủ trước khi ghi log kỹ thuật.',
            'Hỗ trợ mã khôi phục khẩn cấp một lần (One-Time Recovery Code) phòng trường hợp phụ huynh quên PIN.',
          ],
        },
        {
          id: 'cloud-mobile',
          code: 'PHÂN HỆ 04',
          title: 'Cloud Relay Tùy chọn & Ứng dụng Phụ huynh .NET MAUI Android',
          subtitle: 'ASP.NET Core .NET 10 + Outbox chống mất mạng + Đẩy thông báo WSS trực tiếp',
          description:
            'Khi gia đình có nhu cầu đồng hành từ xa, máy tính ghép nối với điện thoại Android qua mã QR một lần có hạn ngắn. Hệ thống chỉ gửi tối đa 8 loại sự kiện tổng hợp đã làm sạch và nhận lệnh bật/tắt bảo vệ có TTL 5 phút.',
          specs: [
            { label: 'Kênh thông báo đẩy', value: 'WebSocket bảo mật trực tiếp (WSS /v1/push/stream)' },
            { label: 'Độc lập hạ tầng', value: 'Không cần Google Play Services · Hỗ trợ UnifiedPush dự phòng' },
            { label: 'Xác thực lệnh tắt', value: 'Bắt buộc Sinh trắc học / Khóa màn hình trên Android' },
            { label: 'Quyền xóa tức thì', value: 'Thu hồi thiết bị hoặc xóa sạch Cascade bằng lệnh XÓA' },
          ],
          highlights: [
            'Lệnh điều khiển từ xa hết hạn sau 5 phút để không bao giờ tự động tắt/bật trễ ngoài ý muốn khi máy tính vừa có mạng trở lại.',
            'Đóng gói sẵn Docker Compose + Caddy TLS + Nginx Unprivileged để nhà trường hoặc gia đình tự vận hành độc lập.',
          ],
        },
      ],
    },
    features: {
      kicker: 'Hệ thống tính năng thực tiễn',
      heading: 'Đầy đủ công cụ cho một buổi tự học hiệu quả và lành mạnh',
      description:
        'Mỗi tính năng đều được kiểm chứng bằng bộ kiểm thử đơn vị và tích hợp nghiêm ngặt, hướng tới độ ổn định của một sản phẩm sẵn sàng triển khai thực tế.',
      filters: [
        { id: 'all', label: 'Tất cả tính năng (7)' },
        { id: 'protection', label: 'Bảo vệ & Lịch học' },
        { id: 'intelligence', label: 'AI & Báo cáo' },
        { id: 'privacy', label: 'Bảo mật & Di động' },
      ],
      items: [
        {
          id: 'chatbot-blocker',
          category: 'protection',
          iconName: 'shield',
          span: 'wide',
          accent: 'indigo',
          tag: 'Kiểm soát xao nhãng',
          title: 'Chặn Chatbot AI & Ứng dụng ngoài phạm vi học tập',
          description:
            'Tích hợp sẵn danh mục các chatbot phổ biến (ChatGPT, Claude, Gemini, Copilot, Perplexity, Character.AI, DeepSeek…) cùng trang chặn cục bộ HTTP/HTTPS thân thiện, kèm tiện ích trình duyệt và cơ chế đóng ứng dụng giải trí an toàn.',
          footer: 'Hosts Loopback · Local ECDSA CA · Tắt DoH tự động khi bật bảo vệ',
        },
        {
          id: 'ram-attention',
          category: 'intelligence',
          iconName: 'eye',
          span: 'wide',
          accent: 'teal',
          tag: 'AI trên thiết bị',
          title: 'Ước lượng sự tập trung ngay trên RAM (0 lưu ảnh)',
          description:
            'Phân tích tư thế hướng nhìn và trạng thái hiện diện ở tốc độ thấp 1–2 FPS để nhận biết Tập trung, Xao nhãng kéo dài, Rời bàn học hoặc Buồn ngủ mà không lưu bất kỳ khung hình nào.',
          footer: 'OpenCvSharp4 + ONNX · Hỗ trợ chế độ chỉ bật khi học lớp online',
        },
        {
          id: 'pin-security',
          category: 'privacy',
          iconName: 'key',
          span: 'normal',
          accent: 'indigo',
          tag: 'Kiểm soát truy cập',
          title: 'Mã PIN Phụ huynh & Khôi phục một lần',
          description:
            'PIN 6–8 chữ số băm PBKDF2-SHA256 ≥ 600.000 vòng, tự khóa Parent Mode sau 5 phút không tương tác và yêu cầu PIN khi thoát từ khay hệ thống.',
          footer: 'Chống brute-force khóa tạm 15 phút sau 5 lần sai',
        },
        {
          id: 'allowlist',
          category: 'protection',
          iconName: 'sliders',
          span: 'normal',
          accent: 'amber',
          tag: 'Linh hoạt sư phạm',
          title: 'Allowlist tạm thời & Bảo vệ lớp học Online',
          description:
            'Mở quyền truy cập có thời hạn tự đóng khi giáo viên giao bài cần tra cứu; luôn ưu tiên danh sách trắng cho Google Meet, Microsoft Teams, Zoom và Classroom.',
          footer: 'Allowlist luôn có độ ưu tiên cao hơn Blocklist',
        },
        {
          id: 'schedule-service',
          category: 'protection',
          iconName: 'clock',
          span: 'normal',
          accent: 'teal',
          tag: 'Tự động hóa',
          title: 'Lịch học thông minh & Tự phục hồi phiên',
          description:
            'Tự động kích hoạt bảo vệ theo từng khung giờ các ngày trong tuần, duy trì bởi Windows Service nền và tự khôi phục phiên học dở dang sau khi khởi động lại máy.',
          footer: 'SCM tự khởi động lại dịch vụ khi gặp sự cố',
        },
        {
          id: 'analytics-csv',
          category: 'intelligence',
          iconName: 'barChart',
          span: 'wide',
          accent: 'indigo',
          tag: 'Đo lường minh bạch',
          title: 'Báo cáo 7/30 ngày, nhận diện lớp học & Xuất CSV an toàn',
          description:
            'Thống kê trực quan thời gian thực học, thời gian nghỉ (idle), thời lượng tham gia lớp trực tuyến, top ứng dụng/tên miền đã làm sạch và xuất tệp CSV tiếng Việt chống lỗi chèn công thức Excel.',
          footer: 'Lưu chi tiết 30–90 ngày · Lưu tóm tắt 365 ngày',
        },
        {
          id: 'mobile-companion',
          category: 'privacy',
          iconName: 'smartphone',
          span: 'wide',
          accent: 'teal',
          tag: 'Đồng hành từ xa',
          title: 'Ứng dụng Android EduFocus Phụ huynh & Điều khiển Sinh trắc học',
          description:
            'Ghép nối qua mã QR một lần để nhận cảnh báo tức thì qua kênh WSS tích hợp sẵn, xem báo cáo phiên học và bật/tắt bảo vệ từ xa có xác thực vân tay/khuôn mặt.',
          footer: '.NET MAUI Android 8.0+ · Lệnh TTL 5 phút không lưu PIN trên Cloud',
        },
      ],
    },
    workflow: {
      kicker: 'Quy trình ứng dụng thực tế',
      heading: '5 bước vận hành đặt sự đồng thuận gia đình làm trung tâm',
      description:
        'Khác với các công cụ kiểm soát áp đặt, EduFocus bắt đầu từ cuộc trò chuyện cởi mở giữa phụ huynh và học sinh để biến kỷ luật bên ngoài thành thói quen tự giác bên trong.',
      steps: [
        {
          step: '01',
          title: 'Đồng thuận & Khởi tạo bảo mật',
          actor: 'Phụ huynh & Học sinh',
          description:
            'Cài đặt gói MSI chuẩn Windows, cùng đọc Thông báo quyền riêng tư ngay trên màn hình thiết lập, xác nhận đã trao đổi với học sinh, tạo mã PIN 6–8 số và lưu mã khôi phục.',
          technicalNote: 'Sinh khóa SQLCipher 32 byte ngẫu nhiên và bọc bằng DPAPI LocalMachine.',
        },
        {
          step: '02',
          title: 'Thiết lập lịch tự học & Danh mục chặn',
          actor: 'Parent Mode',
          description:
            'Chọn nhóm chatbot AI/ứng dụng giải trí cần tạm khóa trong giờ học, cấu hình khung giờ tự động theo ngày trong tuần và kiểm tra nhanh góc chiếu webcam nếu bật ước lượng tập trung.',
          technicalNote: 'Kiểm tra xung đột khung giờ và chuẩn hóa tên miền chính xác.',
        },
        {
          step: '03',
          title: 'Kích hoạt không gian học tập trung',
          actor: 'Tự động / PIN / Từ xa',
          description:
            'Bảo vệ tự bật đúng giờ học (hoặc bật từ ứng dụng phụ huynh). Học sinh nhìn thấy rõ đồng hồ phiên học và trạng thái bảo vệ minh bạch trên màn hình chính cùng khay hệ thống.',
          technicalNote: 'EduFocusProtection áp dụng hosts loopback, chứng chỉ CA phiên và chính sách DoH.',
        },
        {
          step: '04',
          title: 'Ghi nhận cục bộ & Xử lý AI trên RAM',
          actor: 'Lõi xử lý nền',
          description:
            'Thời lượng hoạt động, lớp học Google Meet/Teams/Zoom và trạng thái tập trung được ghi nhận liên tục vào cơ sở dữ liệu mã hóa; mọi khung hình webcam bị hủy ngay trong bộ nhớ RAM.',
          technicalNote: 'Outbox bất đồng bộ chỉ đẩy dữ liệu tổng hợp nếu phụ huynh đã bật Cloud Relay.',
        },
        {
          step: '05',
          title: 'Nhìn lại báo cáo & Điều chỉnh thói quen',
          actor: 'Đồng hành cuối ngày / cuối tuần',
          description:
            'Phụ huynh và học sinh cùng xem biểu đồ tiến bộ 7/30 ngày kèm độ phủ camera khách quan để khen ngợi sự cố gắng và điều chỉnh lịch nghỉ ngơi hợp lý.',
          technicalNote: 'Hỗ trợ xuất báo cáo CSV cục bộ hoặc xóa sạch lịch sử bất kỳ lúc nào bằng PIN.',
        },
      ],
    },
    privacy: {
      kicker: 'Đạo đức nghiên cứu & Tính trung thực khoa học',
      heading: 'Bảo vệ tuyệt đối dữ liệu trẻ em — và công bố thẳng thắn các giới hạn kỹ thuật',
      description:
        'Một đề tài khoa học nghiêm túc không hứa hẹn sự hoàn hảo tuyệt đối. Nhóm tác giả xây dựng đầy đủ Hồ sơ đánh giá tác động dữ liệu cá nhân (DPIA) và công khai rõ những gì hệ thống làm được cũng như giới hạn vật lý/hệ điều hành.',
      commitmentsTitle: 'Cam kết kiến trúc bảo vệ quyền riêng tư',
      commitmentsBadge: 'Privacy by Design',
      commitments: [
        {
          title: '100% Local-first ở cấu hình mặc định',
          detail:
            'Không yêu cầu tạo tài khoản, không máy chủ bắt buộc, không telemetry ngầm. Toàn bộ tệp DB, WAL và bản sao lưu đều mã hóa SQLCipher trên máy.',
        },
        {
          title: 'Không thu thập hình ảnh, âm thanh hay nội dung riêng tư',
          detail:
            'Không chụp màn hình, không lưu ảnh/video webcam, không nhận diện danh tính sinh trắc, không đọc nội dung trang web, tin nhắn hay clipboard.',
        },
        {
          title: 'Tối thiểu hóa dữ liệu khi ghép nối điện thoại',
          detail:
            'Chỉ tối đa 8 loại sự kiện tổng hợp rời máy qua HTTPS khi phụ huynh chủ động bật; có thể tắt chia sẻ tên miền/ứng dụng theo phiên hoặc xóa toàn bộ gia đình bằng lệnh XÓA.',
        },
        {
          title: 'Trang thuyết trình không theo dõi người xem',
          detail:
            'Chính trang web này tự đóng gói toàn bộ phông chữ và mã nguồn, không dùng cookie theo dõi, không nhúng Google Analytics và áp dụng chính sách CSP nghiêm ngặt.',
        },
      ],
      limitsTitle: 'Giới hạn kỹ thuật đã kiểm chứng (Công bố khoa học)',
      limitsBadge: 'Scientific Transparency',
      limits: [
        {
          title: 'Ước lượng webcam không phải thiết bị y tế hay chống gian lận thi cử',
          detail:
            'Webcam phổ thông phụ thuộc ánh sáng, góc đặt màn hình và không phải eye-tracker hồng ngoại; kết quả chỉ dùng để hỗ trợ rèn thói quen tự học và luôn đi kèm chỉ số độ phủ camera.',
        },
        {
          title: 'Xung đột quyền camera đơn luồng khi học trực tuyến',
          detail:
            'Trên các máy Windows chưa hỗ trợ Multi-App Camera, khi Google Meet hoặc Teams chiếm webcam, EduFocus trung thực ghi nhận trạng thái CameraUnavailable thay vì đoán sai.',
        },
        {
          title: 'Ranh giới quyền quản trị hệ điều hành & VPN',
          detail:
            'Cơ chế chặn qua tệp hosts là best-effort: học sinh có thể vượt qua nếu dùng VPN/proxy ngoài chính sách hoặc nếu dùng chung tài khoản Windows có quyền Administrator với phụ huynh.',
        },
        {
          title: 'Thời hạn hiệu lực lệnh điều khiển từ xa (5 phút)',
          detail:
            'Khi máy tính mất kết nối Internet, các lệnh bật/tắt từ điện thoại quá 5 phút sẽ tự hủy hiệu lực để đảm bảo an toàn và tránh thay đổi trạng thái bất ngờ.',
        },
      ],
      docLinks: [
        { label: 'Thông báo Quyền riêng tư (privacy-notice.md)', href: `${REPO_URL}/blob/master/docs/privacy-notice.md` },
        { label: 'Đánh giá tác động DPIA (dpia.md)', href: `${REPO_URL}/blob/master/docs/dpia.md` },
        { label: 'Kiến trúc Hệ thống (system_architecture.md)', href: `${REPO_URL}/blob/master/docs/system_architecture.md` },
        { label: 'Chính sách Bảo mật (SECURITY.md)', href: `${REPO_URL}/blob/master/SECURITY.md` },
      ],
    },
    faq: {
      kicker: 'Hỏi – Đáp Phản biện Hội đồng & Triển khai',
      heading: 'Giải đáp các câu hỏi trọng tâm về kỹ thuật, tính khả thi và giáo dục',
      description:
        'Tổng hợp các câu hỏi phản biện chuyên môn thường gặp từ Hội đồng giám khảo, giáo viên và phụ huynh khi đánh giá thực nghiệm dự án EduFocus.',
      items: [
        {
          tag: 'Tính mới & Sáng tạo',
          question: 'Điểm khác biệt cốt lõi nhất của EduFocus so với các phần mềm quản lý thời gian màn hình hiện nay là gì?',
          answer:
            'EduFocus kết hợp ba yếu tố hiếm khi cùng xuất hiện trong một giải pháp miễn phí mã nguồn mở: (1) Thiết kế chuyên biệt cho bối cảnh học tập thời đại AI (chặn chọn lọc chatbot giải bài hộ theo lịch nhưng bảo toàn công cụ học trực tuyến), (2) Ước lượng mức độ tập trung bằng mô hình ONNX ngay trên RAM với cam kết 0 byte ảnh/video lưu đĩa và luôn hiển thị độ phủ camera chống hiểu sai, và (3) Kiến trúc Local-first mã hóa SQLCipher + dịch vụ nền Windows Service kết hợp kênh đẩy WSS độc lập không phụ thuộc Google Play Services.',
        },
        {
          tag: 'Tâm lý sư phạm',
          question: 'Làm thế nào để phần mềm không tạo cảm giác bị giám sát cực đoan hay gây phản ứng ngược ở học sinh?',
          answer:
            'Ngay từ thiết kế nghiệp vụ, EduFocus loại bỏ hoàn toàn chế độ chạy ngầm bí mật (stealth mode), không chụp màn hình và không đọc tin nhắn/URL chi tiết. Màn hình Không gian Học sinh luôn công khai rõ trạng thái bảo vệ, trạng thái camera và hiển thị thông báo minh bạch mỗi khi phụ huynh điều khiển từ xa — giúp học sinh cảm nhận được sự tôn trọng và chủ động đồng hành.',
        },
        {
          tag: 'Hiệu năng thực tế',
          question: 'Chạy mô hình AI nhận diện tập trung và Windows Service nền có làm chậm máy tính học tập cấu hình phổ thông không?',
          answer:
            'Không đáng kể. Pipeline thị giác máy tính chỉ lấy mẫu ở tần suất thấp 1–2 khung hình/giây ở độ phân giải tối ưu trên CPU thông qua ONNX Runtime và có thể cấu hình chỉ kích hoạt khi đang trong lớp học trực tuyến hoặc tắt hoàn toàn trên các máy không có webcam.',
        },
        {
          tag: 'Triển khai & Phân quyền',
          question: 'Yêu cầu hệ thống và cách thiết lập tài khoản Windows tối ưu nhất khi triển khai tại gia đình là gì?',
          answer:
            'Nền tảng chính là Windows 11 23H2+ (64-bit) (hỗ trợ best-effort trên Windows 10 22H2) cùng ứng dụng phụ huynh tùy chọn trên Android 8.0+. Bản cài MSI cài đặt dịch vụ EduFocusProtection và bảo vệ thư mục cơ sở dữ liệu %ProgramData%\\EduFocus bằng ACL Administrators/SYSTEM; mô hình khuyến nghị là phụ huynh giữ quyền Administrator và học sinh sử dụng tài khoản Standard User riêng.',
        },
        {
          tag: 'Khả năng mở rộng',
          question: 'Nhà trường hoặc gia đình có thể tự triển khai máy chủ Cloud Relay riêng không?',
          answer:
            'Hoàn toàn được. Mặc định phần mềm không cần bất kỳ máy chủ nào. Khi muốn dùng ứng dụng điện thoại, toàn bộ Cloud Relay API (.NET 10 + SQLite), Caddy TLS và giao diện Web đã được đóng gói sẵn trong Docker Compose không cần quyền root, khởi chạy chỉ bằng một lệnh duy nhất.',
        },
      ],
    },
    footer: {
      tagline:
        'Dự án Khoa học Kỹ thuật & Công nghệ Giáo dục — Hệ sinh thái mã nguồn mở đồng hành rèn luyện sự tập trung học tập có trách nhiệm, an toàn mật mã học cục bộ và tôn trọng quyền riêng tư học sinh.',
      projectColTitle: 'Sản phẩm & Mã nguồn',
      docsColTitle: 'Hồ sơ Kỹ thuật & Pháp lý',
      authorsColTitle: 'Nhóm Học sinh Thực hiện',
      copyright:
        '© 2026 Nhóm tác giả học sinh Đào Duy Hưng (Lớp 11B5) & Nguyễn Trường Giang (Lớp 10C1) · Mã nguồn mở theo giấy phép MIT.',
      privacyFootnote:
        '0 Cookie theo dõi · 0 Analytics bên thứ ba · Phông chữ tự đóng gói cục bộ · Số liệu minh họa là dữ liệu mẫu giả lập.',
    },
  },
  en: {
    metaTitle:
      'EduFocus — Science & Educational Technology Project | Responsible Study Focus for Windows',
    skipLink: 'Skip to main content',
    nav: {
      projectBadge: 'STEM Research · MIT',
      items: [
        { label: 'Student Authors', href: '#nhom-tac-gia' },
        { label: 'Problem & Matrix', href: '#van-de' },
        { label: 'Architecture', href: '#kien-truc' },
        { label: 'Features', href: '#tinh-nang' },
        { label: 'Ethics & Privacy', href: '#quyen-rieng-tu' },
        { label: 'Jury FAQ', href: '#faq' },
      ],
      authorsCta: 'Meet the 2 Students',
      downloadCta: 'Releases',
      menuLabel: 'Toggle navigation menu',
    },
    hero: {
      competitionTag: 'SCIENCE, ENGINEERING & EDUCATIONAL TECHNOLOGY PROJECT',
      versionTag: '.NET 10 LTS · Windows 11 & Android',
      titleLead: 'Empowering focused self-study on home computers —',
      titleHighlight: 'transparent, locally encrypted, and never spyware.',
      subtitle:
        'An end-to-end local-first software ecosystem researched and engineered by two high-school students to curb AI chatbot over-reliance during study hours, estimate attention in volatile RAM via on-device computer vision (zero saved photos or video), and protect family study data with SQLCipher encryption.',
      primaryCta: 'Explore Technical Innovations',
      secondaryCta: 'Meet the 2 Student Authors',
      sourceCta: 'Releases & Source Code (MSI / APK)',
      juryNote:
        'Official project showcase prepared for the Judging Panel: all dashboard figures below use synthetic demonstration data and contain zero personal student records.',
      metrics: [
        {
          value: '1,300+',
          label: 'Automated Unit & Integration Tests',
          detail: 'Verified across Desktop WPF, Windows Service, Cloud API, and Android Core',
        },
        {
          value: '0 Bytes',
          label: 'Webcam Photos or Video Written to Disk',
          detail: '1–2 FPS OpenCV + ONNX inference in RAM with immediate frame disposal',
        },
        {
          value: 'SQLCipher',
          label: 'AES-256 Encryption + Windows DPAPI',
          detail: 'Paired with ≥ 600,000-iteration PBKDF2-SHA256 parent PIN hashing',
        },
        {
          value: '4 Subsystems',
          label: 'Complete Multi-Platform Engineering',
          detail: 'WPF Desktop · LocalSystem Service · Docker Cloud Relay · .NET MAUI Android',
        },
      ],
      simulator: {
        caption:
          'Interactive 3-angle product simulation of the EduFocus ecosystem (switch tabs to inspect transparent Student, Parent, and Mobile workflows).',
        tabs: [
          { id: 'student', label: 'Student Workspace', platform: 'Windows 11 WPF' },
          { id: 'parent', label: 'Parent Analytics', platform: 'Local SQLCipher' },
          { id: 'mobile', label: 'Parent Companion', platform: 'Android · Live WSS' },
        ],
        studentView: {
          windowTitle: 'EduFocus · Student Workspace (Synthetic Demo Data)',
          statusBadge: 'PROTECTION ACTIVE',
          transparencyTitle: 'Transparent Consent Notice:',
          transparencyBody:
            'Evening self-study schedule (19:30 – 21:00) is active. AI homework-solving chatbots are paused; Google Meet, Wikipedia, and VS Code remain allowlisted.',
          timerLabel: 'ACTIVE STUDY SESSION RECORDED LOCALLY',
          timerValue: '01:24:18',
          scheduleText: 'Encrypted in SQLCipher · Zero URLs or frames leave this PC by default',
          activeClassBadge: 'Online Class: Google Meet',
          cards: [
            {
              label: 'Estimated Attention',
              value: '84.5%',
              sub: 'Camera coverage: 88% (High confidence)',
            },
            {
              label: 'Online Class Duration',
              value: '46 min',
              sub: 'Detects Meet / Teams / Zoom',
            },
            {
              label: 'Observed Blocked Attempts',
              value: '3 hits',
              sub: 'Supportive local HTTPS block page',
            },
          ],
        },
        parentView: {
          windowTitle: 'EduFocus · Parent Mode Analytics (Unlocked via PBKDF2 PIN)',
          statusBadge: 'AUTO-LOCKS AFTER 5M IDLE',
          chartTitle: '7-Day Focused Study Duration Overview',
          chartSubtitle: 'Camera coverage is always paired next to attention estimates to prevent misinterpretation',
          weeklyBars: [
            { day: 'Mon', heightClass: 'h-20', minutes: '75m' },
            { day: 'Tue', heightClass: 'h-24', minutes: '92m' },
            { day: 'Wed', heightClass: 'h-16', minutes: '60m' },
            { day: 'Thu', heightClass: 'h-28', minutes: '110m', active: true },
            { day: 'Fri', heightClass: 'h-22', minutes: '84m' },
            { day: 'Sat', heightClass: 'h-14', minutes: '50m' },
            { day: 'Sun', heightClass: 'h-26', minutes: '98m' },
          ],
          sessions: [
            {
              title: 'Evening 19:30 – 20:55 · Math & Programming Self-Study (85 min)',
              meta: 'Estimated focus: 84.5% · Formula-safe UTF-8 CSV export ready',
              badge: '88% Camera Coverage',
              tone: 'good',
            },
            {
              title: 'Afternoon 15:00 – 16:30 · Google Meet Group Lesson (90 min)',
              meta: 'Google Meet held exclusive webcam lock → Logged honestly as CameraUnavailable',
              badge: '38% Coverage · No Guessing',
              tone: 'warn',
            },
          ],
        },
        mobileView: {
          headerTitle: 'EduFocus Parent · Android 8.0+ (Optional One-Time QR Pairing)',
          streamBadge: 'Direct WSS · Zero Play Services',
          deviceName: 'Study Desk PC · Protection Enabled',
          deviceMeta: '5-minute command TTL · Parent PIN never transmitted or stored in cloud',
          biometricAction: 'Disable Protection (Biometric Auth Required)',
          events: [
            {
              time: '20:55',
              title: 'Session #24 Sanitized Summary (Hostnames & App Names Only)',
              detail: 'meet.google.com (45m) · code.visualstudio (30m) · wikipedia.org (10m)',
            },
            {
              time: '20:12',
              title: '1 AI Chatbot Access Blocked During Scheduled Study Window',
              detail: 'Full URLs, window titles, page content, and keystrokes are never synced',
            },
            {
              time: '22:00',
              title: 'Quiet Hours Active (22:00 – 06:00)',
              detail: 'Non-urgent daily digests automatically deferred until morning',
            },
          ],
        },
      },
    },
    authors: {
      kicker: 'Student Research & Engineering Team',
      heading: 'Researched, architected, and built from scratch by two high-school student developers',
      description:
        'Motivated by real student challenges when studying on computers in the generative-AI era, the two co-authors engineered EduFocus across operating-system services, RAM-only computer vision, local cryptography, and mobile synchronization.',
      countBadge: '02 Student Authors',
      members: [
        {
          id: 'hung',
          initials: 'ĐH',
          badge: 'CO-AUTHOR & PROJECT DEVELOPER',
          fullName: 'Đào Duy Hưng',
          subtitle: 'System Architecture, Local Security & On-Device RAM Computer Vision',
          className: '11B5',
          classLabel: 'Class',
          birthDate: '10/03/2010',
          birthLabel: 'Date of Birth',
          role: 'Student Software Developer',
          roleLabel: 'Project Role',
          summary:
            'Led the 6-layer Clean Architecture (.NET 10), the tamper-resilient EduFocusProtection Windows Service, multi-layered domain/process blocking, and RAM-only ONNX Runtime attention estimation.',
          contributions: [
            'Architected Clean Architecture boundaries and the EduFocusProtection Windows Service communicating over ACL- & binary-verified Named-Pipe IPC.',
            'Engineered AI chatbot blocking via hosts loopback, a local HTTP/HTTPS block page with an ephemeral ECDSA Root CA, and browser DoH policy guards.',
            'Implemented OpenCvSharp4 + ONNX MediaPipe Face/Iris inference at 1–2 FPS purely in RAM, alongside SQLCipher AES-256 + Windows DPAPI key wrapping.',
          ],
          tags: ['System Architecture', 'Protection Engine & AI Camera', 'SQLCipher & Windows Service'],
          accent: 'indigo',
        },
        {
          id: 'giang',
          initials: 'TG',
          badge: 'CO-AUTHOR & PROJECT DEVELOPER',
          fullName: 'Nguyễn Trường Giang',
          subtitle: 'UI/UX Design System, Study Analytics & Mobile Companion App',
          className: '10C1',
          classLabel: 'Class',
          birthDate: '04/12/2011',
          birthLabel: 'Date of Birth',
          role: 'Student Software Developer',
          roleLabel: 'Project Role',
          summary:
            'Led the student-friendly Windows WPF interface design, accessible Parent Mode analytics, online-class breakdown reporting, and the .NET MAUI Android Parent Companion app with real-time push.',
          contributions: [
            'Designed both the encouraging Student Workspace and full keyboard/screen-reader accessible Parent Mode control center in WPF.',
            'Built daily/weekly study aggregation, Google Meet/Teams/Zoom session tracking, and formula-injection-safe UTF-8 CSV reporting.',
            'Developed the .NET MAUI Android companion app featuring one-time QR pairing, direct WebSocket (WSS) push notifications, and biometric command gating.',
          ],
          tags: ['UI/UX Design System', 'Analytics & Study Optimization', '.NET MAUI Android & WSS'],
          accent: 'teal',
        },
      ],
      valuesHeading: 'Three guiding principles — built by students, for students and families',
      coreValues: [
        {
          title: 'Designed for Student Well-Being',
          description:
            'Approachable, non-punitive feedback encourages students to build intrinsic deep-work habits rather than feeling surveilled.',
        },
        {
          title: 'Local-First Cryptographic Safety',
          description:
            'Operates 100% offline by default with zero cloud accounts, zero stored images or videos, and full SQLCipher encryption on the family PC.',
        },
        {
          title: 'Transparent Family Partnership',
          description:
            'Every protection toggle and remote parent action displays a clear notice to the student, replacing covert monitoring with mutual trust.',
        },
      ],
    },
    problem: {
      kicker: 'Problem Statement & Relevance',
      heading: 'A computer is today’s primary classroom — yet distraction and AI shortcutting sit one browser tab away',
      description:
        'Instant AI homework solvers and entertainment feeds make sustained self-study difficult for adolescents, while existing parental tools force families to choose between brittle network tweaks and invasive cloud spyware.',
      contextCards: [
        {
          stat: 'Challenge #1',
          title: 'Over-Reliance on Generative AI Chatbots',
          body: 'Copying instant answers from ChatGPT, Claude, Gemini, or DeepSeek erodes critical thinking during homework hours, yet students still need flexible temporary access when teachers allow research.',
        },
        {
          stat: 'Challenge #2',
          title: 'No Visibility into Meaningful Study Time',
          body: 'Two hours at a desk rarely equals two hours of active learning without distinguishing online classes (Meet/Zoom), focused work, idle breaks, and off-task browsing.',
        },
        {
          stat: 'Challenge #3',
          title: 'Privacy Risks of Commercial Monitoring Suites',
          body: 'Many commercial tools capture silent screenshots, record webcam clips, and upload full browsing histories to third-party servers—creating severe child-privacy risks.',
        },
      ],
      matrixTitle: 'Comparative Evaluation Matrix for the Judging Panel',
      matrixHeaders: {
        criterion: 'Technical & Pedagogical Criterion',
        manual: 'Manual Router / Firewall Rules',
        spyware: 'Commercial Monitoring Suites',
        edufocus: 'EduFocus Research Solution',
      },
      rows: [
        {
          criterion: 'Weekly study schedules & timed temporary allowlists',
          manual: 'Rigid; requires router admin login for every exception',
          spyware: 'Available, but locked behind paid cloud subscriptions',
          edufocus: 'Automated weekly schedules + timed temporary allowlists unlocked via local PIN',
        },
        {
          criterion: 'Visual data protection & child privacy guarantees',
          manual: 'No focus estimation capability',
          spyware: 'Often stores screenshots, webcam snapshots, or full URL logs',
          edufocus: '1–2 FPS RAM-only inference with immediate disposal — 0 photos/videos saved',
        },
        {
          criterion: 'Data ownership & storage architecture',
          manual: 'No study session reporting',
          spyware: 'Mandatory vendor cloud account & centralized storage',
          edufocus: 'Strictly local-first SQLCipher + DPAPI; optional self-hostable Cloud Relay',
        },
        {
          criterion: 'Student consent & psychological transparency',
          manual: 'Cryptic browser network error screens',
          spyware: 'Often runs in hidden stealth mode, eroding family trust',
          edufocus: 'Mandatory onboarding consent, supportive block page & visible status banners',
        },
      ],
    },
    architecture: {
      kicker: 'Scientific & Engineering Innovations',
      heading: 'Four integrated subsystems combining OS security, RAM-only edge AI, and cryptography',
      description:
        'Select each subsystem below to inspect the concrete architectural patterns, security boundaries, and fault-recovery mechanisms implemented in the repository.',
      layers: [
        {
          id: 'service',
          code: 'SUBSYSTEM 01',
          title: 'EduFocusProtection Service & Multi-Layer Blocking Engine',
          subtitle: 'LocalSystem Windows Service + Binary-Verified Named-Pipe IPC + Local HTTPS Block Page',
          description:
            'Decouples the WPF presentation shell from a privileged background Windows Service. Even if the UI closes or crashes, protection schedules persist and auto-recover via Windows Service Control Manager (SCM).',
          specs: [
            { label: 'IPC Security', value: 'Named Pipes with ACLs & caller executable path verification' },
            { label: 'Domain Blocking', value: 'Hosts loopback + HTTP/HTTPS block page (ephemeral ECDSA CA)' },
            { label: 'DoH Mitigation', value: 'Managed Secure DNS policy for Chrome / Edge / Brave / Firefox' },
            { label: 'Process Guard', value: 'Graceful WM_CLOSE signal prioritized before process termination' },
          ],
          highlights: [
            'The local Root CA is trusted strictly while Protection is ON and automatically removed when turned OFF or uninstalled.',
            'Crash-safe rollback restores hosts and browser policies cleanly after power loss or unexpected reboots.',
          ],
        },
        {
          id: 'ai-ram',
          code: 'SUBSYSTEM 02',
          title: 'Zero-Storage In-RAM Computer Vision Pipeline',
          subtitle: 'OpenCvSharp4 + ONNX Runtime (MediaPipe Face / Iris) running 100% offline on CPU',
          description:
            'Resolves the tension between attention feedback and visual privacy: low-resolution frames exist in RAM for milliseconds solely to classify posture/gaze state and are disposed in a deterministic finally block.',
          specs: [
            { label: 'Sampling Rate', value: '1 – 2 FPS (< 3–5% CPU overhead on student laptops)' },
            { label: '5 Inferred States', value: 'Focused · Distracted · Away · Drowsy · CameraUnavailable' },
            { label: 'Anti-Bias Reporting', value: 'Always paired with Camera Coverage (%) & Confidence metrics' },
            { label: 'Online Class Safe', value: 'Records CameraUnavailable when Meet/Teams holds the webcam' },
          ],
          highlights: [
            'Zero face identity embeddings, zero temporary image files, and zero video frames ever written to disk or network.',
            'Includes an explicit interactive Camera Check preview available only while configuring setup.',
          ],
        },
        {
          id: 'crypto',
          code: 'SUBSYSTEM 03',
          title: 'Local Cryptographic Storage & Tamper Auditing',
          subtitle: 'SQLCipher AES-256 + Windows DPAPI Key Wrapping + PBKDF2-SHA256',
          description:
            'All study sessions, schedules, and rolling backups live inside a SQLCipher-encrypted SQLite database whose 32-byte random key is wrapped by Windows DPAPI and protected by Administrators/SYSTEM filesystem ACLs.',
          specs: [
            { label: 'At-Rest Encryption', value: 'SQLCipher 256-bit across primary DB, WAL, and backups' },
            { label: 'Key Protection', value: 'Windows DPAPI LocalMachine + strict directory ACLs' },
            { label: 'Parent Auth', value: 'PBKDF2-SHA256 (≥ 600,000 iterations) + 15-min lockout' },
            { label: 'Integrity Audit', value: 'Monotonic vs wall-clock jump detection & tamper audit trail' },
          ],
          highlights: [
            'Dedicated LogSanitizer redacts PINs, recovery codes, bearer tokens, and full URLs before writing diagnostic logs.',
            'Issues a single-use cryptographic Recovery Code during onboarding to prevent accidental parent lockout.',
          ],
        },
        {
          id: 'cloud-mobile',
          code: 'SUBSYSTEM 04',
          title: 'Optional Cloud Relay & .NET MAUI Android Companion',
          subtitle: 'ASP.NET Core .NET 10 + Offline Outbox + Direct WSS Real-Time Push Stream',
          description:
            'Families who opt in can pair an Android phone via a short-lived one-time QR code. Only up to 8 sanitized summary event types sync over HTTPS, and remote toggle commands expire after 5 minutes.',
          specs: [
            { label: 'Push Transport', value: 'Built-in secure WebSocket stream (WSS /v1/push/stream)' },
            { label: 'De-Googled Ready', value: 'No Google Play Services required · UnifiedPush fallback' },
            { label: 'Remote Disable Gate', value: 'Mandatory Android Biometric / Device Credential check' },
            { label: 'Instant Erasure', value: 'One-tap unlink or full cascade family wipe via XÓA confirmation' },
          ],
          highlights: [
            '5-minute command TTL prevents stale remote commands from firing unexpectedly when an offline PC reconnects hours later.',
            'Ships with a rootless Docker Compose + Caddy TLS + unprivileged Nginx stack for effortless school or home self-hosting.',
          ],
        },
      ],
    },
    features: {
      kicker: 'Comprehensive Capabilities',
      heading: 'Purpose-built tools for healthy, distraction-free home study',
      description:
        'Every capability is backed by automated regression tests and engineered to production reliability standards.',
      filters: [
        { id: 'all', label: 'All Capabilities (7)' },
        { id: 'protection', label: 'Protection & Schedules' },
        { id: 'intelligence', label: 'Edge AI & Analytics' },
        { id: 'privacy', label: 'Security & Mobile' },
      ],
      items: [
        {
          id: 'chatbot-blocker',
          category: 'protection',
          iconName: 'shield',
          span: 'wide',
          accent: 'indigo',
          tag: 'Distraction Control',
          title: 'AI Chatbot & Off-Task Application Blocking',
          description:
            'Blocks major AI homework chatbots (ChatGPT, Claude, Gemini, Copilot, Perplexity, Character.AI, DeepSeek…) via hosts loopback + a calm local HTTP/HTTPS block page, paired with gentle WM_CLOSE app guarding.',
          footer: 'Hosts Loopback · Ephemeral Local CA · Automatic DoH Policy Guard',
        },
        {
          id: 'ram-attention',
          category: 'intelligence',
          iconName: 'eye',
          span: 'wide',
          accent: 'teal',
          tag: 'On-Device AI',
          title: 'RAM-Only Attention Estimation (Zero Stored Frames)',
          description:
            'Evaluates presence and screen orientation at 1–2 FPS to estimate Focused, Distracted, Away, or Drowsy states without ever saving photos or video.',
          footer: 'OpenCvSharp4 + ONNX · Supports Online-Class-Only camera mode',
        },
        {
          id: 'pin-security',
          category: 'privacy',
          iconName: 'key',
          span: 'normal',
          accent: 'indigo',
          tag: 'Access Control',
          title: 'PBKDF2 Parent PIN & One-Time Recovery',
          description:
            '6–8 digit PIN hashed with ≥ 600,000 PBKDF2-SHA256 iterations, 5-minute Parent Mode idle auto-lock, and PIN-gated system tray exit.',
          footer: '15-minute lockout after 5 failed attempts',
        },
        {
          id: 'allowlist',
          category: 'protection',
          iconName: 'sliders',
          span: 'normal',
          accent: 'amber',
          tag: 'Pedagogical Flexibility',
          title: 'Timed Temporary Allowlists & Class Defaults',
          description:
            'Grant self-expiring domain exceptions for research assignments while always preserving Google Meet, Microsoft Teams, Zoom, and Classroom.',
          footer: 'Allowlist rules always override Blocklist rules',
        },
        {
          id: 'schedule-service',
          category: 'protection',
          iconName: 'clock',
          span: 'normal',
          accent: 'teal',
          tag: 'Resilient Automation',
          title: 'Weekly Study Schedules & Crash Recovery',
          description:
            'Automatically enables protection during configured weekly study windows, backed by the Windows Service and automatic session recovery after power loss.',
          footer: 'Windows SCM automatic service restart',
        },
        {
          id: 'analytics-csv',
          category: 'intelligence',
          iconName: 'barChart',
          span: 'wide',
          accent: 'indigo',
          tag: 'Contextual Insights',
          title: '7/30-Day Reports, Online Class Tracking & Safe CSV Export',
          description:
            'Separates active study, idle breaks, and online class time alongside sanitized top domains/apps and Excel-injection-safe UTF-8 CSV exports.',
          footer: '30–90 day detailed retention · 365 day session summaries',
        },
        {
          id: 'mobile-companion',
          category: 'privacy',
          iconName: 'smartphone',
          span: 'wide',
          accent: 'teal',
          tag: 'Remote Partnership',
          title: 'Android Parent Companion & Biometric Remote Control',
          description:
            'One-time QR pairing unlocks instant WSS push alerts, 7/31-day summaries, and 5-minute TTL remote protection toggles protected by Android biometrics.',
          footer: '.NET MAUI Android 8.0+ · Zero cloud PIN storage',
        },
      ],
    },
    workflow: {
      kicker: 'Consensus-First Workflow',
      heading: 'Five transparent steps centered on family dialogue',
      description:
        'EduFocus begins with an explicit family conversation so technology supports self-discipline rather than secrecy.',
      steps: [
        {
          step: '01',
          title: 'Family Consent & Security Bootstrap',
          actor: 'Parent & Student Together',
          description:
            'Install the signed Windows MSI, review the built-in Privacy Notice, confirm open discussion with the student, set a 6–8 digit PIN, and store the one-time recovery code.',
          technicalNote: 'Generates a 32-byte random SQLCipher key wrapped via Windows DPAPI.',
        },
        {
          step: '02',
          title: 'Configure Schedules & Blocklists',
          actor: 'Parent Mode',
          description:
            'Select AI chatbot domains and distracting apps to pause during homework hours, define weekly schedules, and run an optional lighting check for the webcam.',
          technicalNote: 'Validates schedule overlaps and normalizes exact domain rules.',
        },
        {
          step: '03',
          title: 'Activate Focused Study Session',
          actor: 'Scheduled / Local PIN / Remote',
          description:
            'Protection activates on schedule or via parent toggle. The Student Workspace clearly displays the live study timer, camera indicator, and active protection state.',
          technicalNote: 'EduFocusProtection applies hosts loopback, session CA, and DoH policies.',
        },
        {
          step: '04',
          title: 'Encrypted Local Logging & RAM Inference',
          actor: 'Background Engine',
          description:
            'Study activity, Meet/Teams/Zoom duration, and attention states stream into SQLCipher storage while every webcam frame is immediately discarded in RAM.',
          technicalNote: 'Transactional outbox queues sanitized summaries only if Cloud Relay is opted in.',
        },
        {
          step: '05',
          title: 'Review Progress & Refine Habits',
          actor: 'Evening / Weekly Check-In',
          description:
            'Parents and students review 7/30-day charts alongside objective camera coverage metrics to celebrate focus milestones and tune break schedules.',
          technicalNote: 'Export local UTF-8 CSV reports or wipe all historical data anytime with PIN.',
        },
      ],
    },
    privacy: {
      kicker: 'Research Ethics & Scientific Honesty',
      heading: 'Strict child-data protection — paired with candid disclosure of technical boundaries',
      description:
        'Rigorous engineering requires stating both what a system guarantees and where physical or OS boundaries lie. Full DPIA and Privacy Notice documentation ship directly in the open-source repository.',
      commitmentsTitle: 'Architectural Privacy Commitments',
      commitmentsBadge: 'Privacy by Design',
      commitments: [
        {
          title: 'Strictly Local-First by Default',
          detail:
            'No mandatory account, no cloud server, and no background telemetry. Database, WAL, and backups are encrypted with SQLCipher on the local machine.',
        },
        {
          title: 'Zero Stored Images, Audio, or Content Surveillance',
          detail:
            'Never takes screenshots, never saves webcam photos/videos, never computes facial identity embeddings, and never inspects page text, messages, or clipboard.',
        },
        {
          title: 'Minimized Opt-In Cloud Synchronization',
          detail:
            'Only up to 8 sanitized summary event types sync over HTTPS when paired; per-session domain/app sharing can be toggled off and cloud data wiped via cascade delete anytime.',
        },
        {
          title: 'Zero-Tracking Showcase Website',
          detail:
            'This presentation site self-hosts all fonts and assets locally, sets zero tracking cookies, loads zero third-party analytics, and enforces a strict Content-Security-Policy.',
        },
      ],
      limitsTitle: 'Verified Technical Boundaries (Scientific Disclosure)',
      limitsBadge: 'Scientific Transparency',
      limits: [
        {
          title: 'Consumer Webcam Estimates Are Not Exam Proctoring',
          detail:
            'Standard webcams are sensitive to lighting and posture and are not infrared eye trackers; estimates support study habits and always display camera coverage context.',
        },
        {
          title: 'Single-Consumer Webcam Contention in Video Calls',
          detail:
            'On Windows PCs without Multi-App Camera support, when Google Meet or Teams locks the webcam, EduFocus records CameraUnavailable rather than guessing distraction.',
        },
        {
          title: 'OS Administrator & VPN Boundaries',
          detail:
            'Hosts-based blocking is best-effort: VPNs, proxies, or sharing an Administrator Windows account with the student can bypass local restrictions.',
        },
        {
          title: '5-Minute Remote Command Expiration',
          detail:
            'If the desktop is offline, remote parent toggle commands expire after 5 minutes so stale toggles never execute unexpectedly hours later.',
        },
      ],
      docLinks: [
        { label: 'Privacy Notice (privacy-notice.md)', href: `${REPO_URL}/blob/master/docs/privacy-notice.md` },
        { label: 'Technical DPIA (dpia.md)', href: `${REPO_URL}/blob/master/docs/dpia.md` },
        { label: 'System Architecture (system_architecture.md)', href: `${REPO_URL}/blob/master/docs/system_architecture.md` },
        { label: 'Security Policy (SECURITY.md)', href: `${REPO_URL}/blob/master/SECURITY.md` },
      ],
    },
    faq: {
      kicker: 'Jury Defense & Deployment FAQ',
      heading: 'Key answers on novelty, pedagogy, performance, and deployment',
      description:
        'Prepared responses to the technical and educational evaluation questions most frequently raised by judging panels, teachers, and families.',
      items: [
        {
          tag: 'Novelty & Innovation',
          question: 'What differentiates EduFocus from conventional screen-time or parental-control tools?',
          answer:
            'EduFocus unites three capabilities rarely combined in an open-source student-built platform: (1) AI-era study protection that selectively pauses homework-solving chatbots on schedule while keeping online classroom tools open, (2) RAM-only ONNX attention estimation with zero stored frames and mandatory camera-coverage context, and (3) a local-first SQLCipher + Windows Service architecture paired with a de-Googled direct WSS mobile push channel.',
        },
        {
          tag: 'Pedagogy & Trust',
          question: 'How does EduFocus prevent psychological reactance or feelings of covert surveillance in students?',
          answer:
            'By banning stealth mode altogether, never capturing screenshots or private messages, requiring explicit parent-student discussion during onboarding, and displaying transparent status banners whenever protection or remote toggles occur.',
        },
        {
          tag: 'System Overhead',
          question: 'Does running on-device AI inference and a Windows Service slow down mainstream student laptops?',
          answer:
            'Overhead remains minimal (< 3–5% CPU) because computer-vision sampling runs at just 1–2 FPS on low-resolution frames via ONNX Runtime, and can be restricted to online-class windows or disabled entirely on PCs without a webcam.',
        },
        {
          tag: 'OS Setup',
          question: 'What is the recommended Windows account configuration for home deployment?',
          answer:
            'Windows 11 23H2+ (64-bit) is the primary target (Windows 10 22H2 best-effort), paired with optional Android 8.0+ mobile support. Because the SQLCipher database in %ProgramData%\\EduFocus is protected by Administrators/SYSTEM ACLs, parents should retain Administrator rights while students study on a separate Windows Standard User account.',
        },
        {
          tag: 'Self-Hosting',
          question: 'Can schools or families self-host the optional Cloud Relay server independently?',
          answer:
            'Yes. No server is needed for core desktop operation. For mobile sync, the entire ASP.NET Core .NET 10 API, Caddy TLS reverse proxy, and unprivileged Nginx landing container deploy in a single rootless Docker Compose command.',
        },
      ],
    },
    footer: {
      tagline:
        'Science, Engineering & Educational Technology Research Project — An open-source local-first ecosystem fostering focused study habits while safeguarding student privacy.',
      projectColTitle: 'Project & Releases',
      docsColTitle: 'Engineering & Governance',
      authorsColTitle: 'Student Research Authors',
      copyright:
        '© 2026 Student Co-Authors Đào Duy Hưng (Class 11B5) & Nguyễn Trường Giang (Class 10C1) · Released under the MIT License.',
      privacyFootnote:
        '0 Tracking Cookies · 0 Third-Party Analytics · Self-Hosted Local Fonts · Synthetic Demonstration Metrics.',
    },
  },
};

export const EXTERNAL_LINKS = {
  repo: REPO_URL,
  releases: `${REPO_URL}/releases`,
  changelog: `${REPO_URL}/blob/master/CHANGELOG.md`,
  contributing: `${REPO_URL}/blob/master/CONTRIBUTING.md`,
  license: `${REPO_URL}/blob/master/LICENSE`,
  thirdParty: `${REPO_URL}/blob/master/THIRD-PARTY-NOTICES.md`,
} as const;
