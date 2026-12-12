import { useCallback, useEffect, useSyncExternalStore } from 'react';

export type LandingTheme = 'light' | 'dark';

export const LANDING_THEME_STORAGE_KEY = 'edufocus-landing-theme';
export const LANDING_THEME_LIGHT_COLOR = '#F5F7FB';
export const LANDING_THEME_DARK_COLOR = '#050814';

let memoryOverride: LandingTheme | null = null;
const listeners = new Set<() => void>();

function notifyListeners(): void {
  for (const listener of listeners) {
    listener();
  }
}

export function readStoredThemePreference(): LandingTheme | null {
  if (typeof window === 'undefined') {
    return null;
  }
  try {
    const raw = window.localStorage.getItem(LANDING_THEME_STORAGE_KEY);
    if (raw === 'light' || raw === 'dark') {
      return raw;
    }
  } catch {
    // Storage blocked or unavailable; fall back to in-memory override if set.
    return memoryOverride;
  }
  return memoryOverride;
}

export function readSystemThemePreference(): LandingTheme {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return 'dark';
  }
  try {
    return window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
  } catch {
    return 'dark';
  }
}

export function resolveEffectiveTheme(): LandingTheme {
  const stored = readStoredThemePreference();
  if (stored) {
    return stored;
  }
  return readSystemThemePreference();
}

export function applyThemeToDocument(theme: LandingTheme): void {
  if (typeof document === 'undefined') {
    return;
  }
  document.documentElement.dataset.theme = theme;
  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) {
    meta.setAttribute(
      'content',
      theme === 'light' ? LANDING_THEME_LIGHT_COLOR : LANDING_THEME_DARK_COLOR,
    );
  }
}

export function setLandingThemePreference(next: LandingTheme): void {
  memoryOverride = next;
  if (typeof window !== 'undefined') {
    try {
      window.localStorage.setItem(LANDING_THEME_STORAGE_KEY, next);
    } catch {
      // Keep memoryOverride when localStorage is blocked
    }
  }
  applyThemeToDocument(next);
  notifyListeners();
}

export function resetLandingThemeForTests(): void {
  memoryOverride = null;
  if (typeof document !== 'undefined') {
    delete document.documentElement.dataset.theme;
  }
  notifyListeners();
}

function subscribeTheme(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function getClientThemeSnapshot(): LandingTheme {
  return resolveEffectiveTheme();
}

function getServerThemeSnapshot(): LandingTheme {
  return 'dark';
}

export function useLandingTheme(): {
  readonly theme: LandingTheme;
  readonly setTheme: (next: LandingTheme) => void;
  readonly toggleTheme: () => void;
} {
  const theme = useSyncExternalStore(
    subscribeTheme,
    getClientThemeSnapshot,
    getServerThemeSnapshot,
  );

  useEffect(() => {
    const effective = resolveEffectiveTheme();
    applyThemeToDocument(effective);

    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return;
    }

    let mql: MediaQueryList | null = null;
    try {
      mql = window.matchMedia('(prefers-color-scheme: light)');
    } catch {
      return;
    }

    const handleSystemChange = () => {
      if (readStoredThemePreference() !== null) {
        return;
      }
      const sys = readSystemThemePreference();
      applyThemeToDocument(sys);
      notifyListeners();
    };

    const handleStorage = (event: StorageEvent) => {
      if (event.key === LANDING_THEME_STORAGE_KEY) {
        const next =
          event.newValue === 'light' || event.newValue === 'dark'
            ? event.newValue
            : readSystemThemePreference();
        applyThemeToDocument(next);
        notifyListeners();
      }
    };

    if (typeof mql.addEventListener === 'function') {
      mql.addEventListener('change', handleSystemChange);
    }
    window.addEventListener('storage', handleStorage);

    return () => {
      if (mql && typeof mql.removeEventListener === 'function') {
        mql.removeEventListener('change', handleSystemChange);
      }
      window.removeEventListener('storage', handleStorage);
    };
  }, [theme]);

  const setTheme = useCallback((next: LandingTheme) => {
    setLandingThemePreference(next);
  }, []);

  const toggleTheme = useCallback(() => {
    const current = resolveEffectiveTheme();
    setLandingThemePreference(current === 'dark' ? 'light' : 'dark');
  }, []);

  return { theme, setTheme, toggleTheme };
}
