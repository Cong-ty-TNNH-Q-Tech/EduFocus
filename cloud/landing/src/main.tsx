import { StrictMode } from 'react';
import { createRoot, hydrateRoot } from 'react-dom/client';
import { App, extractKnownRouteSlug, parseRouteOrHashAppId } from './App';
import type { Locale } from './data/macDesktopData';
import './styles/index.css';

function resolveInitialLocale(): Locale {
  const bodyAttr = document.body?.dataset?.locale;
  if (bodyAttr === 'en' || bodyAttr === 'vi') {
    return bodyAttr;
  }
  if (window.location.pathname.startsWith('/en')) {
    return 'en';
  }
  return 'vi';
}

const rootElement = document.getElementById('root');
if (rootElement) {
  const initialLocale = resolveInitialLocale();
  const initialAppId = parseRouteOrHashAppId(window.location.pathname, '') ?? undefined;
  const initialRouteSlug = extractKnownRouteSlug(window.location.pathname) ?? undefined;
  const appNode = (
    <StrictMode>
      <App
        initialLocale={initialLocale}
        initialAppId={initialAppId}
        initialRouteSlug={initialRouteSlug}
      />
    </StrictMode>
  );

  if (rootElement.firstElementChild) {
    hydrateRoot(rootElement, appNode);
  } else {
    createRoot(rootElement).render(appNode);
  }
}
