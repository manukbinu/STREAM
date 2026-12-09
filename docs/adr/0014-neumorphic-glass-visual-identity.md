# 0014. One visual identity: glass layers, neumorphic controls

Status: Accepted (2026-12-09). Look signed off on `docs/design/preview.html`; built as an addendum to Stage 2 (see "As built"). Builds on [0009](0009-frontend-design-system.md) and [0013](0013-design-tokens-and-the-theme-engine.md).

## Context

The client requires a combined neumorphic and glassmorphic interface across the whole ERP: modern, premium, consistent in every module, in light and dark, and never at the cost of readability. Stage 2 built the token
architecture and the theme engine with a neutral flat look and no named style. Both requested styles are known to fail in dense enterprise screens when applied freely (low contrast, no clear main action, unreadable
text over blur, scroll jank), so the identity is fixed here together with the rules that keep it usable.

## Decision

**One identity, tunable, not selectable.** Glass and neumorphism are the only look. Personalization changes colours, light or dark, radius, density and an *effects level*; it never offers another style. The Layout
menu's "card style, button style, form-field style" are curated variants inside this identity.

**Three depth levels and nothing else.**

1. The *canvas*: a quiet, static, low-saturation gradient. Never pure white or pure black, because neumorphic depth needs a mid-tone surface.
2. *Glass layers* on the canvas: sidebar, top bar, modals, drawers, popovers, menus, toasts. Translucent, blurred, hairline border, soft shadow.
3. *Neumorphic controls* on those layers: buttons, inputs, cards, toggles, dashboard widgets.

**What depth means,** the same everywhere: *raised* is "press me" (buttons, cards that act), *inset* is "type here" (inputs, wells), *flat* is "read me" (text, table rows).

**Rules that protect usability.**

- Only secondary controls are surface-coloured and raised. The primary action is a filled brand-colour button with soft depth, and there is one primary action per view or modal.
- Depth is decoration, never the only signal: every control also has a hairline border and the focus ring, and works in forced-colours mode.
- Dense data is flat. Table rows, long text and form bodies sit on a near-solid surface with hairline separators; no shadow or blur per row.
- Text-bearing glass keeps a minimum opacity. A scrim dims and lightly blurs the page behind a modal.
- At most two glass layers are stacked. No `backdrop-filter` on a scrolling container or a repeated item. Blur comes from three tokens.
- The brand colour is reserved for the primary action, active navigation, focus, selection and links. Status is icon plus text, never colour alone.
- The dark theme is designed on its own terms: raised is a slightly lighter surface with a top-edge highlight, not an inverted shadow pair.

**Effects level.** `data-effects="full|reduced|off"` on `<html>`, a third selector family beside `data-theme` and `data-density`, owned by the theme engine. `reduced` lowers blur and depth; `off` gives opaque surfaces and
plain borders. The tokens fall back to `off` by themselves for `prefers-reduced-transparency`, `prefers-contrast: more`, `forced-colors`, printing, and browsers without `backdrop-filter`.

**Where it lives.** Every effect is a token in `src/app/theme` (shadows, glass fill, border, blur, scrim, canvas). Components read tokens as before; lint now also refuses a literal `backdrop-filter`, `filter`,
`border-radius` or transition time outside `theme`. The WCAG AA audit in `tools/theme-tokens.test.mjs` is extended to the new surfaces, so the guarantee of 0013 still holds: text and controls are measured against the
most transparent state of the surface they sit on.

**Quality bar.** A shared component is not done until it has rest, hover, focus, pressed, disabled, loading and read-only states, in light and dark, at every effects level and both densities, from phone to wide desktop.

## Consequences

The Stage 2 components (button, card, alert) are restyled through tokens, and the surface colours move off pure white and near-black, which changes the engine's reference surfaces and re-derives the brand tones.
Blur has a rendering cost; the stacking and scrolling rules above are what keep it bounded, and the effects level is the escape for weak hardware. A client who later wants a different style needs a new decision.

## As built

- **Effects level** is three inherited numbers set on `<html>` by `data-effects` (`tokens/_effects.scss`): `--erp-depth`, the blur sizes and `--erp-opaque`. The neumorphic shadows and the glass fills are composed from them inside each theme's rule,
  so a scoped `data-theme` region follows the level without any override having to know about regions. `off` also sets the backdrop to `none`, which is cheaper than a zero blur. The operating system's requests (reduced transparency,
  more contrast, forced colours), printing and a browser without `backdrop-filter` force `off`. `ThemeService.setEffects()`, the boot script and the stored settings carry it; settings saved before it existed read as `full`.
- **The contrast guarantee needed two reference surfaces.** The canvas is darker than the old white and a raised card on dark is lighter than the flat surface, so measuring everything against one surface would have broken it. A fill is guaranteed
  against `--erp-color-reference` (light: the canvas; dark: the flat surface) and brand-coloured text against `--erp-color-reference-text` (light: the canvas; dark: the raised surface). `deriveBrandTones` takes both; the audit checks the tokens and
  `color.ts` agree. Consequence: a few built-in tones moved (primary text is slightly deeper on light, and the light warning fill is a deeper amber with a white label), and a custom brand colour is held to the stricter surface.
- **The audit covers the glass.** Text and the brand fill are measured on each glass layer at its most translucent, over the canvas and over each canvas tint at the strength the gradient really uses (read from the token). That check found
  that a brand fill on the dark translucent chrome over the glow fell just under 3:1; the dark glow was calmed (26%, from the preview's 34%) and the dark chrome made a little more opaque (62%).
- **Inputs keep a 3:1 border.** A control identified by its label (a button) has a lit edge; one that is not (an input) uses `--erp-color-border-strong`, so depth is never the only signal.
- **Not done, though planned:** colour scales generated in OKLCH. The existing derivation, which is contrast-driven and audited, was kept; OKLab is used only for the decorative canvas tints. The "strong" depth of the preview is a token
  (`--erp-depth`) and not an engine setting. The font is still the system stack: bundling a variable font belongs with the Typography menu (Stages 4 and 8).
- **Checked in a browser** (light and dark, every effects level, both densities, desktop and phone) with axe including colour contrast: no violations on the UI kit or with a modal open. Axe reports the text over the canvas gradient as
  "incomplete"; the token audit is what covers it.
