import { StrictMode } from 'react';
import { renderToString } from 'react-dom/server';
import { App } from './App';
import type { Locale } from './data/landingContent';

export function renderPage(locale: Locale): string {
  return renderToString(
    <StrictMode>
      <App initialLocale={locale} />
    </StrictMode>,
  );
}
