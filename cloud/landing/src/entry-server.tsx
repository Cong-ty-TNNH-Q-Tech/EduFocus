import { StrictMode } from 'react';
import { renderToString } from 'react-dom/server';
import { App } from './App';
import type { Locale, MacAppId } from './data/macDesktopData';

export function renderPage(locale: Locale, initialAppId?: MacAppId): string {
  return renderToString(
    <StrictMode>
      <App initialLocale={locale} initialAppId={initialAppId} />
    </StrictMode>,
  );
}
