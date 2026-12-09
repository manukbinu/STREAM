# 0009. Own design system; shared components only

Status: Accepted (2026-12-09). Rules built in Stage 1; tokens, theme engine and first components in Stage 2 (details in [0013](0013-design-tokens-and-the-theme-engine.md)).

## Context

The interface must be a professional, highly customizable enterprise ERP, not a generic admin template, and every commonly used element (Save, Cancel and the rest) must be a shared component.

## Decision

- **Our own `erp-*` components**, built on Angular's first-party headless primitives (CDK and Angular Aria, both stable in Angular 22). No third-party visual library: personalizing cards,
  buttons, tables and forms means owning the markup and the tokens.
- **Tokens in three tiers** as CSS custom properties: primitive, semantic (`--erp-color-primary`), component (`--erp-button-height`). A theme engine rewrites a small set of seeds from a validated
  settings object (system defaults, then organization defaults, then the user's choices, minus anything the administrator locked).
- **One public API.** Everything reusable is exported from `src/app/shared/public-api.ts` and imported as `@erp/ui`. Public APIs expose no CDK or Aria type, so a component's internals can change.
- **One action registry** (`ACTION_PRESETS`) holds label, icon, variant, shortcut, confirmation and permission for Save, Cancel, Delete and the rest; the named components (`erp-save-button`) read it.
- **Enforced, not requested.** Lint fails the build for a native `<button>`, `<input>`, `<select>`, `<textarea>` or `<table>` outside the library, for importing the CDK, Aria or an icon package outside it,
  for deep imports into it, for the library importing application code, for colour, font-size, shadow or z-index literals outside the theme and library, and for one feature importing another.
- **Reactive Forms** because the specification mandates them, although Signal Forms are Angular 22's default. Shared controls share one `ControlValueAccessor` base so adopting Signal Forms later is additive.
- Components are built just in time per stage, not all at once.

## Consequences

More upfront work than wrapping a library, in exchange for control of every token and a look that is not recognisably someone else's. The calendar and date picker are the riskiest widgets; a token-styled
native input is the fallback.
