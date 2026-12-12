import '@testing-library/jest-dom/vitest';
import { beforeEach } from 'vitest';
import { resetLandingThemeForTests } from '../theme/landingTheme';

beforeEach(() => {
  window.history.replaceState(null, '', '/');
  try {
    window.localStorage.clear();
  } catch {
    // ignore if mocked to throw
  }
  resetLandingThemeForTests();
});
