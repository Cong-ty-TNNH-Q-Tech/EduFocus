(function () {
  var STORAGE_KEY = 'edufocus-landing-theme';
  var LIGHT_COLOR = '#F5F5F7';
  var DARK_COLOR = '#0B0B0F';
  var theme = null;

  try {
    var saved = window.localStorage.getItem(STORAGE_KEY);
    if (saved === 'light' || saved === 'dark') {
      theme = saved;
    }
  } catch (_err) {
    // localStorage may be blocked in strict privacy contexts
  }

  if (!theme) {
    try {
      if (
        typeof window.matchMedia === 'function' &&
        window.matchMedia('(prefers-color-scheme: light)').matches
      ) {
        theme = 'light';
      }
    } catch (_err) {
      // matchMedia fallback
    }
  }

  var resolved = theme === 'light' ? 'light' : 'dark';
  document.documentElement.dataset.theme = resolved;

  var meta = document.querySelector('meta[name="theme-color"]');
  if (meta) {
    meta.setAttribute('content', resolved === 'light' ? LIGHT_COLOR : DARK_COLOR);
  }
})();
