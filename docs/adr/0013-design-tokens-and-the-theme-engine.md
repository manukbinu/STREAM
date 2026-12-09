# 0013. Design tokens, the theme engine and the brand colour guarantee

Status: Accepted (2026-12-09). Built in Stage 2. Builds on [0009](0009-frontend-design-system.md).

## Context

The specification asks for extensive personalization (theme, colours, density, later fonts and layout) on a design system, and the interface must stay readable whatever a user chooses. The plan set the shape (three token tiers,
a theme engine, a contrast guard); Stage 2 settled the details below.

## Decision

**Tokens.** Three tiers of CSS custom properties (primitive, semantic, component). Everything derived from a colour is declared in the same rule as that colour, and theme and density are separate selector families, so any element can scope its own
`data-theme` or `data-density` without resetting the other. Light and dark are two mixins; dark is also the `prefers-color-scheme` fallback when no script has chosen, and printing always forces light. Sizes are rem, so the text scale and browser zoom apply everywhere.

**Engine.** `ThemeService` owns a versioned settings object (mode, density, brand colour) and applies it with `data-theme` and `data-density` on `<html>` plus `--erp-seed-primary-*` custom properties, written through the CSSOM so the content security
policy needs no exception. It caches the settings in `localStorage`, follows other tabs, and `public/theme-boot.js` applies the cache before the first paint. The server will own the real preferences (Stage 8); the browser copy is only a cache.

**Brand colour.** A user-chosen colour is never used raw. For each of the light and dark surfaces the engine derives five tones (fill, hover, active, label, text) and moves the colour only as far as needed so that: the fill stands out from the surface (3.5:1, above the 3:1 AA minimum so that hover and
active states clear it too), the label reads on the fill in all three states (4.5:1), and the text tone reads on the surface and on a tint of itself (4.5:1). Both themes' tones are written at once, so switching theme, or the operating system switching it, needs no recalculation.
The built-in brand and status colours go through the same function; `tools/derive-tones.mjs` writes them into `_brand.scss`, and `tools/theme-tokens.test.mjs` fails if the CSS and the engine ever disagree, or if any text or control colour pair falls below AA in either theme.

**Components.** Activation is the `(action)` output, which fires only when the control is usable; a disabled, loading or permission-blocked button swallows the click. Permissions reach the library through an injection token (`PERMISSION_CHECKER`), and its own words through `UI_TEXT`.
Icons are a closed registry. The standard actions are one preset table (`ACTION_PRESETS`) and sixteen named buttons that read it.

**Development pages.** `features/dev` (the UI kit) is replaced by an empty route table in production builds through `fileReplacements`, with a production `tsconfig` that leaves the folder out, so it is not shipped.

**Enforcement.** The shared library is held to the same literal-free stylesheet rule as every feature (only `theme` may hold literals). While doing so a defect in the Stage 1 import rule was found and fixed: a glob for the `core` folder also matched `@angular/core`, so it is now a regular expression on relative paths.

## Deviations from the plan, and why

| Plan | Built | Reason |
|---|---|---|
| `erp-button-group`, `erp-menu-button`, `erp-row-actions` among the action components | Not yet | They need the menu and the table, which arrive in Stages 4 and 5 |
| Action presets carry keyboard shortcut and confirmation | Label, icon, variant, button type, icon-only | The `erpShortcut` directive and `ConfirmService` do not exist yet; a field nothing reads is noise. They are added with the things that read them |
| CDK and Aria installed | Not installed | No Stage 2 component needs them; the lint rule that confines them to `shared` is already in force |
| Only light and dark in the engine core | Also density and a brand colour | Light, dark and compact are the plan's own definition of done for a component, and the brand colour proves the token architecture end to end before Stages 4 and 8 depend on it |

## Consequences

A wrong colour cannot ship quietly: the audit and the unit tests fail first. The icon package ships each icon as an Angular component, about 3 kB raw each, so the icon registry should be watched as it grows (see `docs/ui-library.md`).
Fonts, text scale, radius scale and the Layout menu's options are all more tokens and more engine settings, not new mechanisms.
