import { useCallback, useEffect, useSyncExternalStore } from 'react';

export type LandingTheme = 'light' | 'dark';
export type LandingThemePreference = LandingTheme | 'system';

export const LANDING_THEME_STORAGE_KEY = 'edufocus-landing-theme';
export const LANDING_THEME_LIGHT_COLOR = '#F5F5F7';
export const LANDING_THEME_DARK_COLOR = '#0B0B0F';

let memoryOverride: LandingTheme | null = null;
let memoryCleared = false;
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
    return memoryCleared ? null : memoryOverride;
  } catch {
    // Storage blocked or unavailable; fall back to in-memory override if set.
    return memoryOverride;
  }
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
  return readStoredThemePreference() ?? readSystemThemePreference();
}

export function readThemePreference(): LandingThemePreference {
  return readStoredThemePreference() ?? 'system';
}

/**
 * Temporarily disables CSS transitions while the appearance flips so every surface
 * (menu bar, widgets, windows, dock) switches in the same frame instead of fading
 * at different speeds and looking half-applied.
 */
function suppressTransitionsDuringSwitch(): void {
  if (typeof document === 'undefined' || typeof window === 'undefined') {
    return;
  }
  const root = document.documentElement;
  root.dataset.themeSwitching = 'true';
  const release = () => {
    delete root.dataset.themeSwitching;
  };
  if (typeof window.requestAnimationFrame === 'function') {
    window.requestAnimationFrame(() => window.requestAnimationFrame(release));
  } else {
    window.setTimeout(release, 50);
  }
}

export function applyThemeToDocument(theme: LandingTheme): void {
  if (typeof document === 'undefined') {
    return;
  }
  const root = document.documentElement;
  if (root.dataset.theme !== theme) {
    if (root.dataset.theme) {
      suppressTransitionsDuringSwitch();
    }
    root.dataset.theme = theme;
  }
  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) {
    meta.setAttribute(
      'content',
      theme === 'light' ? LANDING_THEME_LIGHT_COLOR : LANDING_THEME_DARK_COLOR,
    );
  }
}

export function setLandingThemePreference(next: LandingThemePreference): void {
  if (next === 'system') {
    memoryOverride = null;
    memoryCleared = true;
    if (typeof window !== 'undefined') {
      try {
        window.localStorage.removeItem(LANDING_THEME_STORAGE_KEY);
      } catch {
        // Storage blocked: in-memory state already cleared
      }
    }
    applyThemeToDocument(readSystemThemePreference());
    notifyListeners();
    return;
  }

  memoryOverride = next;
  memoryCleared = false;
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
  memoryCleared = false;
  if (typeof document !== 'undefined') {
    delete document.documentElement.dataset.theme;
    delete document.documentElement.dataset.themeSwitching;
  }
  notifyListeners();
}

function subscribeTheme(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function getClientThemeSnapshot(): string {
  return `${resolveEffectiveTheme()}|${readThemePreference()}`;
}

function getServerThemeSnapshot(): string {
  return 'dark|system';
}

export function useLandingTheme(): {
  readonly theme: LandingTheme;
  readonly preference: LandingThemePreference;
  readonly setTheme: (next: LandingThemePreference) => void;
  readonly toggleTheme: () => void;
} {
  const snapshot = useSyncExternalStore(
    subscribeTheme,
    getClientThemeSnapshot,
    getServerThemeSnapshot,
  );
  const [themePart, preferencePart] = snapshot.split('|');
  const theme: LandingTheme = themePart === 'light' ? 'light' : 'dark';
  const preference: LandingThemePreference =
    preferencePart === 'light' || preferencePart === 'dark' ? preferencePart : 'system';

  useEffect(() => {
    applyThemeToDocument(resolveEffectiveTheme());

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
      applyThemeToDocument(readSystemThemePreference());
      notifyListeners();
    };

    const handleStorage = (event: StorageEvent) => {
      if (event.key === LANDING_THEME_STORAGE_KEY || event.key === null) {
        applyThemeToDocument(resolveEffectiveTheme());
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

  const setTheme = useCallback((next: LandingThemePreference) => {
    setLandingThemePreference(next);
  }, []);

  const toggleTheme = useCallback(() => {
    setLandingThemePreference(resolveEffectiveTheme() === 'dark' ? 'light' : 'dark');
  }, []);

  return { theme, preference, setTheme, toggleTheme };
}
