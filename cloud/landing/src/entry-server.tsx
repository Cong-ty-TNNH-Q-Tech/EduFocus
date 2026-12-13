import { StrictMode } from 'react';
import { renderToString } from 'react-dom/server';
import { App, type LandingRouteSlug } from './App';
import type { Locale, MacAppId } from './data/macDesktopData';

export function renderPage(
  locale: Locale,
  initialAppId?: MacAppId,
  initialRouteSlug?: LandingRouteSlug,
): string {
  return renderToString(
    <StrictMode>
      <App
        initialLocale={locale}
        initialAppId={initialAppId}
        initialRouteSlug={initialRouteSlug}
      />
    </StrictMode>,
  );
}
