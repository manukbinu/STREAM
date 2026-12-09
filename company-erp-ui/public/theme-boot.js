/*
 * Applies the saved appearance before the first paint, so someone who chose dark never sees a flash of light.
 *
 * It is an external, blocking script on purpose: it runs before the page is painted and, being a file, needs no exception in
 * the content security policy. It does only what must not wait; Angular's ThemeService takes over once the application starts.
 *
 * It must agree with src/app/theme/appearance.ts (storage key, attribute names, shape of the stored object).
 * tools/theme-boot.test.mjs proves that. If anything here is wrong it does nothing, and the application sets the theme itself.
 */
(function () {
  var root = document.documentElement;
  var settings = {};

  try {
    var stored = JSON.parse(window.localStorage.getItem('erp.appearance'));
    if (stored && stored.version === 1) {
      settings = stored;
    }
  } catch (error) {
    settings = {};
  }

  var mode = settings.mode === 'light' || settings.mode === 'dark' ? settings.mode : 'system';
  var dark = mode === 'dark';
  if (mode === 'system') {
    try {
      dark = window.matchMedia('(prefers-color-scheme: dark)').matches;
    } catch (error) {
      dark = false;
    }
  }

  root.setAttribute('data-theme', dark ? 'dark' : 'light');
  root.setAttribute('data-density', settings.density === 'compact' ? 'compact' : 'comfortable');
  root.setAttribute('data-effects', settings.effects === 'reduced' || settings.effects === 'off' ? settings.effects : 'full');

  // The text size. A fixed table, never the stored text: only these values can ever reach the stylesheet. The default is no override.
  var textScales = { small: '0.875', large: '1.125', larger: '1.25' };
  if (Object.prototype.hasOwnProperty.call(textScales, settings.textScale)) {
    root.style.setProperty('--erp-text-scale', textScales[settings.textScale]);
  }

  // The brand colour's derived tones, written by ThemeService. Only names and values of exactly the expected shape are applied.
  var cache = settings.cache;
  if (cache && typeof cache === 'object') {
    for (var name in cache) {
      if (
        Object.prototype.hasOwnProperty.call(cache, name) &&
        /^--erp-seed-primary-(light|dark)-(fill|hover|active|on|text)$/.test(name) &&
        /^#[0-9a-f]{6}$/i.test(String(cache[name]))
      ) {
        root.style.setProperty(name, cache[name]);
      }
    }
  }
})();
