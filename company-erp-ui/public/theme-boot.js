/*
 * Applies the saved appearance before the first paint, so someone who chose dark never sees a flash of light.
 *
 * It is an external, blocking script on purpose: it runs before the page is painted and, being a file, needs no exception in
 * the content security policy. It does only what must not wait; Angular's ThemeService takes over once the application starts
 * (and loads the files of a bundled font, which the stylesheet names but this script does not fetch: the system font shows until they arrive).
 *
 * It must agree with src/app/theme/appearance.ts and palette.ts (storage key, attribute names, shape of the stored object, names of the
 * custom properties). tools/theme-boot.test.mjs proves that. If anything here is wrong it does nothing, and the application sets the
 * theme itself. What reaches the page comes only from the fixed tables below, never from the stored text itself.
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

  var has = function (object, name) {
    return Object.prototype.hasOwnProperty.call(object, name);
  };

  // The custom properties of the colours the person chose, as ThemeService wrote them. Only names and values of exactly the expected shape are applied.
  var namePattern =
    /^--erp-seed-(?:(?:primary|secondary|accent|success|warning|danger|info)-(?:light|dark)-(?:fill|hover|active|on|text)|text-(?:light|dark)-(?:base|muted|disabled|inverse)|(?:bg|surface|surface-raised|surface-sunken|reference|reference-text|border-strong|disabled-bg|disabled-border)|glow-(?:secondary|accent)-(?:light|dark)|shade-rgb|glass-rgb)$/;
  var colourPattern = /^#[0-9a-f]{6}$/i;
  var channel = '(?:25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])';
  var channelsPattern = new RegExp('^' + channel + ' ' + channel + ' ' + channel + '$');
  var pageColour = false;
  var cache = settings.cache;
  if (cache && typeof cache === 'object') {
    for (var name in cache) {
      if (has(cache, name) && namePattern.test(name)) {
        var value = String(cache[name]);
        if (colourPattern.test(value) || (/-rgb$/.test(name) && channelsPattern.test(value))) {
          root.style.setProperty(name, value);
          pageColour = pageColour || name === '--erp-seed-bg';
        }
      }
    }
  }

  // The theme. A page background of the person's own is light or dark by its own colour, which the engine worked out and stored with it; else the mode,
  // which is light until the person chooses: the device's setting counts only when they chose to follow it.
  var mode = settings.mode === 'dark' || settings.mode === 'system' ? settings.mode : 'light';
  var dark = mode === 'dark';
  if (pageColour && (settings.family === 'light' || settings.family === 'dark')) {
    dark = settings.family === 'dark';
  } else if (mode === 'system') {
    try {
      dark = window.matchMedia('(prefers-color-scheme: dark)').matches;
    } catch (error) {
      dark = false;
    }
  }

  root.setAttribute('data-theme', dark ? 'dark' : 'light');

  // Every other choice: the attribute it sets, where it is in the stored object, and the values it may have, the first of which is the one it has
  // when it is none of them. Only these values can ever reach the page.
  var choices = [
    ['data-density', 'density', ['comfortable', 'compact']],
    ['data-effects', 'effects', ['full', 'reduced', 'off']],
    ['data-depth', 'depth', ['default', 'subtle', 'strong']],
    ['data-font', 'fontFamily', ['system', 'inter', 'source-sans-3', 'noto-sans', 'open-sans', 'nunito-sans']],
    ['data-weight', 'fontWeight', ['regular', 'medium']],
    ['data-radius', 'layout.radius', ['default', 'sharp', 'round']],
    ['data-icon-size', 'layout.iconSize', ['default', 'small', 'large']],
    ['data-content-width', 'layout.contentWidth', ['default', 'narrow', 'wide', 'full']],
    ['data-card-style', 'layout.cardStyle', ['raised', 'flat']],
    ['data-button-style', 'layout.buttonStyle', ['raised', 'flat']],
    ['data-table-style', 'layout.tableStyle', ['plain', 'striped']],
    ['data-field-style', 'layout.fieldStyle', ['inset', 'outlined']],
    ['data-navbar-style', 'navbar.style', ['glass', 'solid']],
    ['data-navbar-height', 'navbar.height', ['default', 'compact', 'tall']],
    ['data-navbar-position', 'navbar.position', ['fixed', 'scrolling']],
    ['data-sidebar-state', 'sidebar.state', ['expanded', 'collapsed', 'overlay']],
    ['data-sidebar-position', 'sidebar.position', ['start', 'end']],
    ['data-sidebar-style', 'sidebar.style', ['glass', 'solid']],
  ];

  for (var index = 0; index < choices.length; index++) {
    var attribute = choices[index][0];
    var allowed = choices[index][2];
    var path = choices[index][1].split('.');
    var found = settings;
    for (var step = 0; step < path.length; step++) {
      found = found && typeof found === 'object' && has(found, path[step]) ? found[path[step]] : undefined;
    }
    root.setAttribute(attribute, allowed.indexOf(found) === -1 ? allowed[0] : found);
  }

  // The text size. A fixed table, never the stored text: only these values can ever reach the stylesheet. The default is no override.
  var textScales = { small: '0.875', large: '1.125', larger: '1.25' };
  if (has(textScales, settings.textScale)) {
    root.style.setProperty('--erp-text-scale', textScales[settings.textScale]);
  }
})();
