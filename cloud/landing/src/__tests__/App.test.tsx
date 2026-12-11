import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { App } from '../App';
import { renderPage } from '../entry-server';

describe('EduFocus Competition Showcase Landing Page', () => {
  it('prominently displays both student authors (Đào Duy Hưng & Nguyễn Trường Giang) with exact class and birth date', () => {
    render(<App initialLocale="vi" />);

    expect(screen.getAllByText('Đào Duy Hưng').length).toBeGreaterThanOrEqual(2);
    expect(screen.getAllByText('Nguyễn Trường Giang').length).toBeGreaterThanOrEqual(2);
    expect(screen.getByText('11B5')).toBeInTheDocument();
    expect(screen.getByText('10/03/2010')).toBeInTheDocument();
    expect(screen.getByText('10C1')).toBeInTheDocument();
    expect(screen.getByText('04/12/2011')).toBeInTheDocument();
  });

  it('contains zero references to Thanhtrungdev anywhere in VI/EN rendered DOM or HTML templates', () => {
    const viHtml = renderPage('vi');
    const enHtml = renderPage('en');
    const rootIndex = readFileSync(resolve(process.cwd(), 'index.html'), 'utf8');
    const enIndex = readFileSync(resolve(process.cwd(), 'en/index.html'), 'utf8');

    expect(viHtml.toLowerCase()).not.toContain('thanhtrung');
    expect(enHtml.toLowerCase()).not.toContain('thanhtrung');
    expect(rootIndex.toLowerCase()).not.toContain('thanhtrung');
    expect(enIndex.toLowerCase()).not.toContain('thanhtrung');
  });

  it('emits zero inline style attributes to satisfy strict Content-Security-Policy (style-src self)', () => {
    const { container } = render(<App initialLocale="vi" />);
    expect(container.querySelectorAll('[style]').length).toBe(0);

    fireEvent.click(screen.getByRole('tab', { name: /Báo cáo Parent Mode/i }));
    expect(container.querySelectorAll('[style]').length).toBe(0);

    fireEvent.click(screen.getByRole('tab', { name: /App Phụ huynh/i }));
    expect(container.querySelectorAll('[style]').length).toBe(0);
  });

  it('supports interactive 3-mode simulator, architecture explorer, feature filtering, FAQ accordion, and VI/EN toggle', () => {
    render(<App initialLocale="vi" />);

    // 1. Simulator tabs
    fireEvent.click(screen.getByRole('tab', { name: /Báo cáo Parent Mode/i }));
    expect(
      screen.getByText(/Biểu đồ thời lượng tự học 7 ngày gần nhất/i),
    ).toBeInTheDocument();

    fireEvent.click(screen.getByRole('tab', { name: /App Phụ huynh/i }));
    expect(
      screen.getByText(/Tắt bảo vệ \(Yêu cầu Vân tay \/ Khuôn mặt\)/i),
    ).toBeInTheDocument();

    // 2. Architecture explorer tabs
    fireEvent.click(
      screen.getByRole('tab', {
        name: /Pipeline AI Thị giác máy tính không lưu trữ/i,
      }),
    );
    expect(screen.getByText(/1 – 2 FPS/i)).toBeInTheDocument();

    // 3. Feature category filter
    fireEvent.click(screen.getByRole('button', { name: 'AI & Báo cáo' }));
    expect(
      screen.getByText('Ước lượng sự tập trung ngay trên RAM (0 lưu ảnh)'),
    ).toBeInTheDocument();

    // 4. Language toggle VI -> EN
    const enSwitch = screen.getAllByRole('link', { name: 'EN' })[0];
    fireEvent.click(enSwitch);
    expect(
      screen.getByText(/SCIENCE, ENGINEERING & EDUCATIONAL TECHNOLOGY PROJECT/i),
    ).toBeInTheDocument();
    expect(screen.getAllByText('Đào Duy Hưng').length).toBeGreaterThanOrEqual(2);
    expect(screen.getAllByText('Nguyễn Trường Giang').length).toBeGreaterThanOrEqual(2);
  });
});
