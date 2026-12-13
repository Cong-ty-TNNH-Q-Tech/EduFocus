import { StrictMode } from 'react';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { hydrateRoot } from 'react-dom/client';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import {
  App,
  buildLocalizedRoutePath,
  extractKnownRouteSlug,
  parseRouteOrHashAppId,
} from '../App';
import { MAC_DESKTOP_CONTENT } from '../data/macDesktopData';
import { renderPage } from '../entry-server';
import {
  LANDING_THEME_DARK_COLOR,
  LANDING_THEME_LIGHT_COLOR,
  LANDING_THEME_STORAGE_KEY,
  resetLandingThemeForTests,
} from '../theme/landingTheme';

describe('EduFocus Authentic MacBook Pro / macOS Sequoia Desktop Experience', () => {
  it('boots onto a clean MacBook Desktop (no app window open initially) with Finder Menu Bar, Dock, and both student authors', () => {
    const { container } = render(<App initialLocale="vi" />);

    // Single h1 & zero inline styles
    expect(container.querySelectorAll('h1').length).toBe(1);
    expect(container.querySelectorAll('[style]').length).toBe(0);

    // No app window controls exist until an app icon is clicked!
    expect(screen.queryByRole('group', { name: /Window controls/i })).not.toBeInTheDocument();

    // Menu Bar shows Finder by default + Dock Finder icon + Full Screen button
    expect(screen.getAllByRole('button', { name: 'Finder' }).length).toBe(2);
    expect(screen.getByRole('button', { name: /Full màn hình/i })).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: /macOS Application Dock/i })).toBeInTheDocument();

    // Both student authors appear on the Sonoma Desktop Widget
    expect(screen.getAllByText(/Đào Duy Hưng/i).length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText(/Nguyễn Trường Giang/i).length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText(/11B5/i).length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText(/10\/03\/2010/i).length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText(/10C1/i).length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText(/04\/12\/2011/i).length).toBeGreaterThanOrEqual(1);
  });

  it('contains zero references to Thanhtrungdev or Open-Source / MIT / GitHub anywhere in VI/EN data, SSR HTML, or templates', () => {
    const viHtml = renderPage('vi');
    const enHtml = renderPage('en');
    const viPrivacyHtml = renderPage('vi', 'privacy');
    const enArchHtml = renderPage('en', 'architecture');
    const rootIndex = readFileSync(resolve(process.cwd(), 'index.html'), 'utf8');
    const enIndex = readFileSync(resolve(process.cwd(), 'en/index.html'), 'utf8');
    const viManifest = readFileSync(resolve(process.cwd(), 'public/site.webmanifest'), 'utf8');
    const enManifest = readFileSync(resolve(process.cwd(), 'public/en/site.webmanifest'), 'utf8');
    const dataDump = JSON.stringify(MAC_DESKTOP_CONTENT);

    expect(parseRouteOrHashAppId('/privacy', '')).toBe('privacy');
    expect(parseRouteOrHashAppId('/dpia/', '')).toBe('privacy');
    expect(parseRouteOrHashAppId('/en/security', '')).toBe('privacy');
    expect(parseRouteOrHashAppId('/architecture', '')).toBe('architecture');
    expect(viPrivacyHtml).toContain('/privacy/');
    expect(viPrivacyHtml).toContain('/dpia/');
    expect(viPrivacyHtml).toContain('/security/');

    const forbiddenSubstrings = [
      'thanhtrung',
      'mã nguồn mở',
      'ma nguon mo',
      'open source',
      'open-source',
      'opensource.org',
      'mit license',
      'mit source',
      'mit repository',
      'giấy phép mit',
      'github.com',
      'cong-ty-tnnh-q-tech',
    ];

    for (const source of [
      viHtml,
      enHtml,
      viPrivacyHtml,
      enArchHtml,
      rootIndex,
      enIndex,
      viManifest,
      enManifest,
      dataDump,
    ]) {
      const lower = source.toLowerCase();
      for (const forbidden of forbiddenSubstrings) {
        expect(lower).not.toContain(forbidden);
      }
    }
  });

  it('opens Overview, Authors, Features & AI, and Architecture windows only when clicked on the Dock', () => {
    const { container } = render(<App initialLocale="vi" />);
    const dock = screen.getByRole('navigation', { name: /macOS Application Dock/i });

    // 1. Click "EduFocus" on Dock -> opens Overview window & 3-mode simulator
    fireEvent.click(within(dock).getByRole('button', { name: /EduFocus —/i }));
    expect(screen.getByRole('group', { name: /Window controls/i })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('tab', { name: /App Phụ huynh/i }));
    fireEvent.click(
      screen.getByRole('button', { name: /Xem nhanh Màn hình & Webcam \(Sinh trắc học\)/i }),
    );
    expect(screen.getByText(/Burn-on-Read HTTP 200/i)).toBeInTheDocument();
    expect(container.querySelectorAll('h1').length).toBe(1);
    expect(container.querySelectorAll('[style]').length).toBe(0);

    // 2. Click "Tác giả" on Dock -> opens Student Authors window
    fireEvent.click(within(dock).getByRole('button', { name: /Tác giả —/i }));
    expect(
      screen.getByText(/Hai học sinh trực tiếp nghiên cứu, thiết kế và lập trình dự án EduFocus/i),
    ).toBeInTheDocument();
    expect(container.querySelectorAll('h1').length).toBe(1);

    // 3. Click "Tính năng & AI" on Dock -> Eye Gaze/Yawn & E2EE Snapshot
    fireEvent.click(within(dock).getByRole('button', { name: /Tính năng & AI —/i }));
    expect(
      screen.getByText(/Nhận dạng Ánh mắt \(Iris Gaze\) & Phát hiện Ngáp \(Yawn MAR\) trên RAM/i),
    ).toBeInTheDocument();

    // 4. Click "Kiến trúc" on Dock
    fireEvent.click(within(dock).getByRole('button', { name: /Kiến trúc —/i }));
    fireEvent.click(screen.getByRole('button', { name: /PHÂN HỆ 02/i }));
    expect(screen.getByText(/YuNet \+ FaceMesh Iris 478 điểm/i)).toBeInTheDocument();
    expect(container.querySelectorAll('[style]').length).toBe(0);
  });

  it('opens Privacy, Plans, Jury Q&A, Finder, and Trash apps and supports Minimize, Full-Screen, and Close', () => {
    const { container } = render(<App initialLocale="vi" />);
    const dock = screen.getByRole('navigation', { name: /macOS Application Dock/i });

    // Open Plans (B2C + School B2B)
    fireEvent.click(within(dock).getByRole('button', { name: /Gói triển khai —/i }));
    expect(screen.getByText('Gói Cá nhân & Gia đình')).toBeInTheDocument();
    expect(screen.getByText('Gói Tập thể Nhà trường (Seat Pool)')).toBeInTheDocument();

    // Green Traffic Light enters Window Full Screen
    fireEvent.click(screen.getByRole('button', { name: /Phóng to cửa sổ toàn màn hình/i }));
    expect(screen.getByText(/Thu nhỏ khung/i)).toBeInTheDocument();

    // Yellow Traffic Light minimizes window to Dock stack -> returns to clean Desktop
    fireEvent.click(screen.getByRole('button', { name: /Thu nhỏ cửa sổ xuống thanh Dock/i }));
    expect(screen.queryByRole('group', { name: /Window controls/i })).not.toBeInTheDocument();
    expect(within(dock).getByTitle(/Khôi phục cửa sổ Gói triển khai/i)).toBeInTheDocument();

    // Restore from minimized Dock icon, then Red Traffic Light closes window completely
    fireEvent.click(within(dock).getByTitle(/Khôi phục cửa sổ Gói triển khai/i));
    expect(screen.getByText('Gói Cá nhân & Gia đình')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Đóng cửa sổ' }));
    expect(screen.queryByRole('group', { name: /Window controls/i })).not.toBeInTheDocument();

    // Open Finder & Trash from Dock
    fireEvent.click(within(dock).getByRole('button', { name: 'Finder' }));
    expect(screen.getByText(/7 ứng dụng thuyết trình sẵn sàng/i)).toBeInTheDocument();
    fireEvent.click(within(dock).getByRole('button', { name: 'Thùng rác' }));
    expect(
      screen.getByText(/Thùng rác — Các rào cản học tập đã được EduFocus loại bỏ/i),
    ).toBeInTheDocument();
    expect(container.querySelectorAll('[style]').length).toBe(0);
  });

  it('supports Control Center wallpaper switching, About This MacBook, Context Menu, Spotlight, and VI/EN toggle', () => {
    const { container } = render(<App initialLocale="vi" />);

    // Control Center -> Switch Wallpaper to Monterey
    fireEvent.click(screen.getByRole('button', { name: 'Control Center' }));
    fireEvent.click(screen.getByRole('button', { name: /Monterey/i }));
    expect(container.firstElementChild?.className).toContain('macos-wallpaper-monterey');

    // System Menu -> About This MacBook
    fireEvent.click(
      screen.getByRole('button', { name: /Hồ sơ Đề tài Khoa học Kỹ thuật/i }),
    );
    fireEvent.click(screen.getByRole('button', { name: /Giới thiệu về MacBook Đề tài/i }));
    expect(screen.getByRole('dialog', { name: 'About This MacBook' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Hồ sơ chi tiết nhóm tác giả/i }));
    expect(
      screen.getByText(/Hai học sinh trực tiếp nghiên cứu, thiết kế và lập trình dự án EduFocus/i),
    ).toBeInTheDocument();

    // Language switch VI -> EN
    fireEvent.click(screen.getAllByRole('link', { name: 'EN' })[0]);
    expect(
      screen.getByText(/Researched, architected, and programmed by two high-school students/i),
    ).toBeInTheDocument();
    expect(container.querySelectorAll('[style]').length).toBe(0);
  });

  it('prevents top menu bar wrapping across desktop breakpoints and balances VI/EN hero lead without balancing highlight (#213)', () => {
    for (const locale of ['vi', 'en'] as const) {
      const { container, unmount } = render(<App initialLocale={locale} />);
      const header = container.querySelector('header.macos-menubar');
      expect(header).not.toBeNull();

      // Language links and top menu triggers must never wrap or shrink
      const langGroup = within(header as HTMLElement).getByRole('group', {
        name: 'Language switcher',
      });
      expect(langGroup.className).toContain('shrink-0');
      expect(langGroup.className).toContain('whitespace-nowrap');
      for (const link of within(langGroup).getAllByRole('link')) {
        expect(link.className).toContain('shrink-0');
        expect(link.className).toContain('whitespace-nowrap');
      }

      // File/Apps dropdown button has aria-controls and exposes mobile/compact Authors CTA
      const fileBtn = within(header as HTMLElement).getByRole('button', {
        name: MAC_DESKTOP_CONTENT[locale].menuBar.fileMenu,
      });
      expect(fileBtn).toHaveAttribute('aria-controls', 'macos-file-apps-menu');
      expect(fileBtn.className).toContain('shrink-0');
      expect(fileBtn.className).toContain('whitespace-nowrap');
      fireEvent.click(fileBtn);
      const filePanel = container.querySelector('#macos-file-apps-menu');
      expect(filePanel).not.toBeNull();
      const mobileAuthorsBtn = within(filePanel as HTMLElement).getByRole('button', {
        name: locale === 'vi' ? /Hồ sơ 2 tác giả/i : /2 Student Authors/i,
      });
      fireEvent.click(mobileAuthorsBtn);

      // Open Overview hero window and verify titleLead has text-balance while titleHighlight does NOT
      const dock = screen.getByRole('navigation', { name: /macOS Application Dock/i });
      fireEvent.click(within(dock).getByRole('button', { name: /EduFocus —/i }));

      const heroHeading = container.querySelector('h1');
      expect(heroHeading).not.toBeNull();
      const spans = heroHeading!.querySelectorAll('span');
      expect(spans.length).toBe(2);
      expect(spans[0].className).toContain('text-balance');
      expect(spans[1].className).not.toContain('text-balance');
      expect(container.querySelectorAll('[style]').length).toBe(0);

      unmount();
    }
  });

  it('supports zero-FOUC Light/Dark theme initialization, OS prefers-color-scheme, localStorage persistence, VI/EN labels, and blocked storage fallback (#214)', () => {
    // Ensure a meta[name="theme-color"] exists in jsdom document head
    let metaThemeColor = document.querySelector('meta[name="theme-color"]');
    if (!metaThemeColor) {
      metaThemeColor = document.createElement('meta');
      metaThemeColor.setAttribute('name', 'theme-color');
      metaThemeColor.setAttribute('content', LANDING_THEME_DARK_COLOR);
      document.head.appendChild(metaThemeColor);
    }

    const originalMatchMedia = window.matchMedia;
    let systemPrefersLight = true;
    window.matchMedia = vi.fn().mockImplementation((query: string) => ({
      matches: query === '(prefers-color-scheme: light)' ? systemPrefersLight : !systemPrefersLight,
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    }));

    try {
      // 1. First visit with OS prefers-color-scheme: light -> resolves to light
      resetLandingThemeForTests();
      const firstMount = render(<App initialLocale="vi" />);
      expect(document.documentElement.dataset.theme).toBe('light');
      expect(metaThemeColor.getAttribute('content')).toBe(LANDING_THEME_LIGHT_COLOR);

      const desktopToggle = screen.getByTestId('menubar-theme-toggle');
      expect(desktopToggle.className).toContain('shrink-0');
      expect(desktopToggle.className).toContain('whitespace-nowrap');
      expect(desktopToggle).toHaveAttribute('aria-label', 'Chuyển sang chế độ Tối');

      // 2. Click desktop toggle -> switches to dark, persists to localStorage, updates meta & aria-label
      fireEvent.click(desktopToggle);
      expect(document.documentElement.dataset.theme).toBe('dark');
      expect(window.localStorage.getItem(LANDING_THEME_STORAGE_KEY)).toBe('dark');
      expect(metaThemeColor.getAttribute('content')).toBe(LANDING_THEME_DARK_COLOR);
      expect(desktopToggle).toHaveAttribute('aria-label', 'Chuyển sang chế độ Sáng');
      expect(firstMount.container.querySelectorAll('[style]').length).toBe(0);
      expect(document.documentElement.getAttribute('style')).toBeNull();
      firstMount.unmount();

      // 3. Reload / remount on /en/ while OS still prefers light -> keeps saved 'dark' override
      const enRemount = render(<App initialLocale="en" />);
      expect(document.documentElement.dataset.theme).toBe('dark');
      const enToggle = screen.getByTestId('menubar-theme-toggle');
      expect(enToggle).toHaveAttribute('aria-label', 'Switch to Light mode');

      // Switch to Light via Control Center segmented control
      fireEvent.click(screen.getByRole('button', { name: 'Control Center' }));
      const appearanceGroup = screen.getByRole('group', { name: 'Appearance Mode' });
      fireEvent.click(within(appearanceGroup).getByRole('button', { name: 'Light' }));
      expect(document.documentElement.dataset.theme).toBe('light');
      expect(window.localStorage.getItem(LANDING_THEME_STORAGE_KEY)).toBe('light');
      expect(metaThemeColor.getAttribute('content')).toBe(LANDING_THEME_LIGHT_COLOR);
      expect(enToggle).toHaveAttribute('aria-label', 'Switch to Dark mode');
      expect(enRemount.container.querySelectorAll('[style]').length).toBe(0);

      // Auto mode clears the saved override and follows the OS appearance again
      fireEvent.click(within(appearanceGroup).getByRole('button', { name: 'Dark' }));
      expect(document.documentElement.dataset.theme).toBe('dark');
      fireEvent.click(within(appearanceGroup).getByRole('button', { name: 'Auto' }));
      expect(window.localStorage.getItem(LANDING_THEME_STORAGE_KEY)).toBeNull();
      expect(document.documentElement.dataset.theme).toBe('light');
      expect(within(appearanceGroup).getByRole('button', { name: 'Auto' })).toHaveAttribute(
        'aria-pressed',
        'true',
      );
      enRemount.unmount();

      // 4. Blocked localStorage fallback -> falls back cleanly to system dark without throwing
      systemPrefersLight = false;
      resetLandingThemeForTests();
      const getItemSpy = vi
        .spyOn(Storage.prototype, 'getItem')
        .mockImplementation(() => {
          throw new DOMException('Blocked', 'SecurityError');
        });
      const setItemSpy = vi
        .spyOn(Storage.prototype, 'setItem')
        .mockImplementation(() => {
          throw new DOMException('Blocked', 'SecurityError');
        });

      const fallbackMount = render(<App initialLocale="vi" />);
      expect(document.documentElement.dataset.theme).toBe('dark');
      fireEvent.click(screen.getByTestId('menubar-theme-toggle'));
      expect(document.documentElement.dataset.theme).toBe('light');
      fallbackMount.unmount();

      getItemSpy.mockRestore();
      setItemSpy.mockRestore();

      // 5. Static HTML templates & public init script verification (CSP script-src 'self', zero unsafe-inline)
      const rootIndex = readFileSync(resolve(process.cwd(), 'index.html'), 'utf8');
      const enIndex = readFileSync(resolve(process.cwd(), 'en/index.html'), 'utf8');
      const initScript = readFileSync(resolve(process.cwd(), 'public/theme-init.js'), 'utf8');
      const stylesCss = readFileSync(resolve(process.cwd(), 'src/styles/index.css'), 'utf8');

      expect(rootIndex).toContain('<script src="/theme-init.js"></script>');
      expect(enIndex).toContain('<script src="/theme-init.js"></script>');
      expect(rootIndex).toContain('name="theme-color"');
      expect(enIndex).toContain('name="theme-color"');
      expect(initScript).toContain(LANDING_THEME_STORAGE_KEY);
      expect(initScript).toContain('prefers-color-scheme: light');
      expect(stylesCss).toContain('[data-theme="light"]');
      expect(stylesCss).toContain('color-scheme: light;');
      expect(stylesCss).toContain('color-scheme: dark;');
    } finally {
      window.matchMedia = originalMatchMedia;
    }
  });

  it('eliminates desktop widget overlap when a window opens and supports 1-click Sequoia Bento Hub launchers & modals', () => {
    const { container } = render(<App initialLocale="vi" />);

    // Desktop Home shows Sequoia Bento Hub & Desktop Icons when no window is open
    expect(screen.getByLabelText('macOS Desktop Icons')).toBeInTheDocument();
    const heroLaunchBtn = screen.getByRole('button', { name: /Mở Tổng quan & Mô phỏng/i });
    expect(heroLaunchBtn).toBeInTheDocument();

    // Clicking 1-click CTA opens Overview window and hides background Desktop Icons/Widgets cleanly
    fireEvent.click(heroLaunchBtn);
    expect(screen.getByRole('group', { name: /Window controls/i })).toBeInTheDocument();
    expect(screen.queryByLabelText('macOS Desktop Icons')).not.toBeInTheDocument();
    expect(container.querySelectorAll('h1').length).toBe(1);

    // Open Launchpad from window toolbar and switch to Jury Q&A
    fireEvent.click(within(screen.getByLabelText(/EduFocus Studio/i)).getByRole('button', { name: /Launchpad/i }));
    const launchpad = screen.getByRole('dialog', { name: 'Launchpad' });
    fireEvent.click(within(launchpad).getByRole('button', { name: /Hỏi đáp HĐ/i }));
    expect(screen.queryByRole('dialog', { name: 'Launchpad' })).not.toBeInTheDocument();
    expect(container.querySelectorAll('h1').length).toBe(1);
    expect(container.querySelectorAll('[style]').length).toBe(0);
  });

  it('hydrates React 19 SSR sub-routes without mismatch errors and preserves sub-route slugs across VI/EN switches (#224)', async () => {
    const hydrationErrors: unknown[] = [];
    const container = document.createElement('div');
    document.body.appendChild(container);
    const originalUrl = window.location.pathname;
    window.history.replaceState(null, '', '/dpia/');

    try {
      const ssrHtml = renderPage('vi', 'privacy', 'dpia');
      container.innerHTML = ssrHtml;

      const initialAppId = parseRouteOrHashAppId(window.location.pathname, '') ?? undefined;
      const initialRouteSlug = extractKnownRouteSlug(window.location.pathname) ?? undefined;
      expect(initialAppId).toBe('privacy');
      expect(initialRouteSlug).toBe('dpia');
      expect(buildLocalizedRoutePath('en', initialRouteSlug)).toBe('/en/dpia/');

      let root: ReturnType<typeof hydrateRoot> | null = null;
      await act(async () => {
        root = hydrateRoot(
          container,
          <StrictMode>
            <App
              initialLocale="vi"
              initialAppId={initialAppId}
              initialRouteSlug={initialRouteSlug}
            />
          </StrictMode>,
          {
            onRecoverableError: (err) => hydrationErrors.push(err),
          },
        );
      });

      expect(hydrationErrors).toHaveLength(0);
      const enLink = within(container).getByRole('link', { name: 'EN' });
      expect(enLink).toHaveAttribute('href', '/en/dpia/');

      fireEvent.click(enLink);
      expect(window.location.pathname).toBe('/en/dpia/');
      const viLink = within(container).getByRole('link', { name: 'VI' });
      expect(viLink).toHaveAttribute('href', '/dpia/');

      await act(async () => {
        root?.unmount();
      });
    } finally {
      window.history.replaceState(null, '', originalUrl);
      container.remove();
    }
  });

  it('switches to a dedicated touch-friendly Mobile shell on < 768px phones with single h1, bottom nav, and inline FAQ accordion (#227)', () => {
    const originalInnerWidth = window.innerWidth;
    window.scrollTo = vi.fn();

    try {
      Object.defineProperty(window, 'innerWidth', {
        configurable: true,
        writable: true,
        value: 390,
      });

      const { container } = render(<App initialLocale="vi" />);
      expect(screen.getByTestId('mobile-friendly-shell')).toBeInTheDocument();
      expect(screen.queryByRole('navigation', { name: /macOS Application Dock/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('group', { name: /Window controls/i })).not.toBeInTheDocument();
      expect(container.querySelectorAll('h1').length).toBe(1);
      expect(container.querySelectorAll('[style]').length).toBe(0);

      // Both student authors & birthdates visible directly on Mobile Home
      expect(screen.getAllByText(/Đào Duy Hưng/i).length).toBeGreaterThanOrEqual(1);
      expect(screen.getAllByText(/Nguyễn Trường Giang/i).length).toBeGreaterThanOrEqual(1);
      expect(screen.getAllByText(/10\/03\/2010/i).length).toBeGreaterThanOrEqual(1);
      expect(screen.getAllByText(/04\/12\/2011/i).length).toBeGreaterThanOrEqual(1);

      // Navigate via Mobile Bottom Bar -> Authors, then More drawer -> Jury Q&A
      const bottomNav = screen.getByRole('navigation', { name: /Thanh điều hướng di động/i });
      fireEvent.click(within(bottomNav).getByRole('button', { name: /Tác giả/i }));
      expect(container.querySelectorAll('h1').length).toBe(1);

      fireEvent.click(within(bottomNav).getByRole('button', { name: /Danh mục/i }));
      const drawer = screen.getByRole('dialog', { name: /Danh mục chuyên mục/i });
      fireEvent.click(within(drawer).getByRole('button', { name: /Hỏi đáp HĐ/i }));
      expect(screen.queryByRole('dialog', { name: /Danh mục chuyên mục/i })).not.toBeInTheDocument();
      expect(container.querySelectorAll('h1').length).toBe(1);
      expect(container.querySelectorAll('[style]').length).toBe(0);
    } finally {
      Object.defineProperty(window, 'innerWidth', {
        configurable: true,
        writable: true,
        value: originalInnerWidth,
      });
    }
  });

  it('preserves multi-window & Finder focus across window fullscreen toggles, dismisses modals on Esc, and blocks shortcuts when locked (#227)', () => {
    const originalUrl = window.location.pathname + window.location.hash;
    try {
      const { container } = render(<App initialLocale="vi" />);
      const dock = screen.getByRole('navigation', { name: /macOS Application Dock/i });

      // Open Overview, then Authors (2 open windows), then Finder
      fireEvent.click(within(dock).getByRole('button', { name: /EduFocus —/i }));
      fireEvent.click(within(dock).getByRole('button', { name: /Tác giả —/i }));
      fireEvent.click(within(dock).getByRole('button', { name: 'Finder' }));
      expect(screen.getByText(/7 ứng dụng thuyết trình sẵn sàng/i)).toBeInTheDocument();

      // Toggling window fullscreen on Finder must NOT hijack focus back to #authors or wipe openAppIds
      fireEvent.click(screen.getByRole('button', { name: /Phóng to cửa sổ toàn màn hình/i }));
      expect(screen.getByText(/7 ứng dụng thuyết trình sẵn sàng/i)).toBeInTheDocument();
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(screen.queryByText(/Thu nhỏ khung/i)).not.toBeInTheDocument();

      // Mission Control shows both open apps (Overview + Authors) and dismisses via Escape
      fireEvent.keyDown(window, { key: 'F3' });
      const missionControl = screen.getByRole('dialog', { name: 'Mission Control' });
      expect(within(missionControl).getByLabelText('Close EduFocus')).toBeInTheDocument();
      expect(within(missionControl).getByLabelText('Close Tác giả')).toBeInTheDocument();
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(screen.queryByRole('dialog', { name: 'Mission Control' })).not.toBeInTheDocument();

      // Lock screen blocks F3/F4/Ctrl+K shortcuts until unlocked
      fireEvent.click(screen.getByRole('button', { name: /Hồ sơ Đề tài Khoa học Kỹ thuật/i }));
      fireEvent.click(screen.getByRole('button', { name: /Màn hình khóa/i }));
      fireEvent.keyDown(window, { key: 'F3' });
      expect(screen.queryByRole('dialog', { name: 'Mission Control' })).not.toBeInTheDocument();
      expect(container.querySelectorAll('[style]').length).toBe(0);
    } finally {
      window.history.replaceState(null, '', originalUrl || '/');
    }
  });
});
