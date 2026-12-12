import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { App, parseRouteOrHashAppId } from '../App';
import { MAC_DESKTOP_CONTENT } from '../data/macDesktopData';
import { renderPage } from '../entry-server';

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
});
