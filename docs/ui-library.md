# The UI library

How the Angular design system is organised, how to use it, and how to add to it. The reasons behind the choices are in
[`adr/0009`](adr/0009-frontend-design-system.md) and [`adr/0013`](adr/0013-design-tokens-and-the-theme-engine.md).

The living reference is the **UI kit**: run the front end (`npm start` in `company-erp-ui`) and open <http://localhost:4200/dev/ui-kit>. It shows every component in every variant and state, with controls
for the theme, density, effects level and brand colour, and live demonstrations of the modals. It exists in development builds only.

## Where things live

| Folder | Alias | What | May import |
|---|---|---|---|
| `src/app/shared/` | `@erp/ui` | The component library: every reusable `erp-*` component | Itself only (plus Angular and the icon package) |
| `src/app/theme/` | `@erp/theme` | Design tokens, global styles and the theme engine | Itself only |
| `src/app/core/` | `@erp/core` | Authentication, authorization, interceptors, API clients (Stage 3) | `core`, `shared` |
| `src/app/layout/` | `@erp/layout` | The application shell (Stage 4) | `layout`, `core`, `shared`, `theme` |
| `src/app/features/` | | One folder per screen area | Its own folder, `core`, `shared`, `layout`, `theme`; never another feature |

The rules are enforced, not requested: `npm run lint` (ESLint, Stylelint and the import-boundary check) fails on a native `<button>`, `<input>`, `<select>`, `<textarea>` or `<table>` outside `shared`, on an inline `style`,
on importing the CDK, Aria or the icon package outside `shared`, on deep imports into `shared`, on the library importing application code or the theme engine, and on a colour, font-size, shadow, z-index, radius, blur or transition-time literal in any stylesheet outside
`theme`, on a native `<dialog>` outside `shared`, and on a feature route that ends in `new`, `create`, `add` or `edit`. `npm run test:tools` proves the rules themselves.

## The two rules every screen follows

**One visual identity** ([`adr/0014`](adr/0014-neumorphic-glass-visual-identity.md)). Three depth levels: the canvas; glass layers on it (sidebar, top bar, modals, popovers, toasts); neumorphic controls on those
(buttons, inputs, cards, widgets). Raised means "press me", inset means "type here", flat means "read me". One filled primary action per view; tables and form bodies are flat; nothing that scrolls or repeats is blurred.
The look to build to is [`design/preview.html`](design/preview.html): open it in a browser and switch theme, effects level, density and accent.

**Records open in the shared modal** ([`adr/0015`](adr/0015-modal-first-record-forms.md)). Add New, Edit and View never navigate to a page. A feature provides a form component and a `defineRecordModal` definition; the
library does the rest (size from content, focus, unsaved-changes question, footer, animation, deep links for View and Edit).

Both are built: the tokens, the restyled components and the modal core are the Stage 2 addendum; the form modal and the form controls arrive in Stage 4, the list page and `defineRecordModal` in Stage 5.

## Design tokens

Every colour, size, shadow, layer and duration is a CSS custom property, in three tiers. A component reads tiers 2 and 3 and never contains a literal.

| Tier | Files in `src/app/theme/tokens/` | Examples |
|---|---|---|
| 1 Primitive: raw values, no meaning | `_primitives`, `_scale`, `_brand` | `--erp-neutral-900`, `--erp-space-4`, `--erp-font-size-lg` |
| 2 Semantic: what a value is for | `_semantic` (colours, per theme), `_density` (sizes, per density) | `--erp-color-surface`, `--erp-color-primary`, `--erp-control-height-md` |
| 3 Component: the knobs of one component | next to the tier 2 tokens they depend on (`_scale`, `_semantic`, `_density`) | `--erp-button-radius`, `--erp-card-padding`, `--erp-spinner-size-md` |

Two rules keep scoped theming working, and they explain the shape of the files:

- A custom property is resolved where it is declared. So everything derived from a theme colour (hover tints, subtle backgrounds) is declared in the **same rule** as the colours it derives from, and any element with its own
  `data-theme` re-derives them. The "Side by side" section of the UI kit relies on it.
- Theme and density are two separate selector families (`[data-theme]`, `[data-density]`), so a dark region never resets the density of the page around it.

The look is tokens too (`tokens/_semantic.scss` per theme, `tokens/_effects.scss` for the level):

| Tokens | What |
|---|---|
| `--erp-shadow-raised`, `-raised-sm`, `-inset`, `-primary`, `-flat` | Neumorphic depth: press me, type here, the filled action, read me. Composed from the theme's `--erp-neu-light` and `--erp-neu-shade` |
| `--erp-glass-bg`, `-bg-solid`, `-border`, `-shadow`, `-backdrop`, `--erp-color-scrim` | A glass layer: translucent fill (for chrome, and for panels that carry text), lit border, soft shadow, blur |
| `--erp-canvas-art`, `--erp-color-bg` | The canvas the glass floats over; painted once on a fixed layer behind the page |
| `--erp-depth`, `--erp-depth-unit`, `--erp-blur-sm\|md\|lg`, `--erp-opaque` | The effects level as numbers. The shadows and glass fills are composed from them, so the level reaches scoped themes without an override knowing about them |

`full` is the identity as designed, `reduced` is shallower and more opaque, `off` is opaque surfaces and plain borders (no blur at all, not `blur(0)`). The operating system's `prefers-reduced-transparency`, `prefers-contrast: more` and
`forced-colors`, printing, and a browser without `backdrop-filter` all switch it to `off`, whatever was chosen. The glass layers are held to WCAG AA by the token audit at their most translucent over the canvas and its tints.

Light and dark are the `light` and `dark` mixins in `_semantic.scss`; the dark theme is also the `prefers-color-scheme` fallback when no script has chosen, and printing always forces light.

**To change a colour,** edit its seed in `tokens/_brand.scss` and run:

```bash
node tools/derive-tones.mjs --write
```

The brand and status colours are not picked by hand: each is derived from its seed, for the light and the dark surface, by the same maths the theme engine uses at run time. `tools/theme-tokens.test.mjs` compiles the tokens and fails if any text,
icon, border or focus colour pair drops below WCAG AA in either theme, if the CSS and the engine disagree, or if a stylesheet uses a `--erp-*` variable that does not exist.

## The theme engine

`ThemeService` (`@erp/theme`) owns the **appearance settings**: theme mode (`light`, `dark`, `system`), density (`comfortable`, `compact`), effects level (`full`, `reduced`, `off`) and an optional brand colour. It applies them to `<html>`:

- `data-theme="light|dark"`, `data-density="comfortable|compact"` and `data-effects="full|reduced|off"`. `system` follows the operating system live.
- For a chosen brand colour, ten custom properties `--erp-seed-primary-<light|dark>-<fill|hover|active|on|text>`. The seed is moved only as far as needed, so any colour a user picks gives a fill that stands out
  from its surface (3.5:1), a label that reads on it in every state (4.5:1) and a text/link tone that reads on the text surface and on a tint of itself (4.5:1), in both themes. A pale yellow becomes a deeper yellow, not an unreadable button.
  The guarantee is measured on two **reference surfaces** per theme (`SURFACE` and `TEXT_SURFACE` in `theme/color.ts`, `--erp-color-reference` and `--erp-color-reference-text` in the tokens; the audit checks they agree): the least
  favourable surface a fill can sit on, and the least favourable one that holds brand-coloured text. They differ in the dark theme, where a fill sits on the flat surface but a link also sits on a raised card, which is lighter.
- It remembers the settings in `localStorage` (`erp.appearance`). `public/theme-boot.js`, a tiny blocking script, applies them **before the first paint**, so there is no flash of the wrong theme; it is a file, so the content security
  policy needs no exception. Another tab's change is followed live. `reset()` forgets everything; the application calls it at sign-out so the next person on a shared PC starts clean (Stage 4).

Components never inject `ThemeService`; they read tokens. Only settings screens and the shell do. The browser storage is a cache: from Stage 8 the server holds the real preferences.

## The components

Built so far (Stage 2 and its addendum). Each stage adds the ones it needs.

| Component | Notes |
|---|---|
| `erp-icon` | A closed set, by name (`ICONS` in `components/icon/icons.ts`); decorative unless given a `label` |
| `erp-spinner` | Announces "Loading"; `label=""` makes it decoration; pulses instead of turning for reduced motion |
| `erp-skeleton` | A placeholder in the shape of what is loading: `shape` `line` `block` `circle`, `width`, `height`. Decoration: the region that holds them says it is busy, once |
| `erp-button` | Raised ("press me"); `primary` is the one filled action of a view. Variants `primary` `secondary` `ghost` `danger` `success`; sizes `sm` `md` `lg`; `disabled`, `loading`, `pressed` (toggle), `icon`, `permission` |
| `erp-icon-button` | Icon only; its `label` is required (it is the accessible name) |
| `erp-save-button`, `-save-and-new-`, `-cancel-`, `-add-`, `-edit-`, `-delete-`, `-restore-`, `-back-`, `-close-`, `-reset-`, `-search-`, `-refresh-`, `-export-`, `-import-`, `-print-`, `-approve-`, `-reject-button` | The standard actions, all from `ACTION_PRESETS`; `erp-action-button preset="..."` picks one by name |
| `erp-form-actions` | The Save and Cancel footer of a form |
| `erp-card` | `variant` `raised` (default, neumorphic) or `flat` (no depth: dense data, or a card in a card); heading, subheading, `erpCardActions` and `erpCardFooter` slots, `padding="none"` for full-bleed content |
| `ModalService`, `injectModal()`, `ConfirmService` | Every record form, edit and view: see "Modals" below |
| `erp-alert` | `info` `success` `warning` `danger`; warnings and errors are announced as they appear; every tone has its own icon |

Still to come, by stage: inputs, the form modal, toast, menu, tooltip and the page scaffolding (Stage 4); data table, paginator, filters, tabs, drawer (Stage 5); the permission tree (6); the date range picker, diff viewer and timeline (7);
colour picker, slider, segmented control and image upload (8). `erp-button-group`, `erp-menu-button` and `erp-row-actions` wait for the menu and the table.

### Modals

A record is created, edited and viewed in one shared modal ([`adr/0015`](adr/0015-modal-first-record-forms.md)). A feature writes the form component and asks for the modal; the library does the presentation, the sizing, the focus, the
unsaved-changes question and the animation.

```ts
// open it
const ref = this.modals.open(CompanyForm, { mode: 'create', title: 'Add company', data: { ... } });
const saved = await lastValueFrom(ref.closed);          // what the form passed to close(), or nothing if it was dismissed

// inside CompanyForm
protected readonly modal = injectModal<CompanyFormData, Company>();   // mode, data, setDirty(), setBusy(), close(result), requestClose()
```

```html
<!-- the footer stays in view while the body scrolls -->
<ng-template erpModalFooter>
  <erp-form-actions>
    <erp-cancel-button (action)="modal.requestClose()" />
    <erp-save-button [loading]="modal.busy()" (action)="save()" />
  </erp-form-actions>
</ng-template>
```

- **Size** is `auto` unless asked for. A field says what it weighs (the form fields of Stage 4 do it themselves; markup can use `erpModalWeight="2"`), and the modal becomes `sm` (up to weight 4, one column), `md` (up to 8, two columns), `lg` (up to 16) or `xl`;
  a tab group or a table of lines says `erpModalMinSize="xl"`. `fullscreen` is only ever asked for (`size: 'fullscreen'`). The size is decided once, after the first render, and never changes, so a modal does not jump as a message appears.
  Columns follow the width of the modal's body (a container query named `erp-modal-body`), not the window.
- **One way to close.** The close button, Escape and Cancel call `requestClose()`: refused while `busy`; asks "Discard changes?" (Keep editing is the default) if `dirty`; otherwise closes. A click on the dimmed page closes a read-only view, never a form.
  `close(result)` closes without asking: it is for the code that has just saved.
- **Stacking.** Two record modals at most (a form, and one opened from it), and one question (`ConfirmService.ask`) over either. The one below is inert and dimmed; the one above does not blur again. Focus goes back to what had it.
- **Focus.** The first field of a form, or what has `erpModalAutofocus`; in a read-only view the first thing in the footer. A question starts on its safe answer.
- **Phones.** Every modal is a full-screen sheet; a question is a sheet from the bottom.
- **Not built yet:** the browser's Back button is not intercepted (the CDK closes the modal on navigation, without the question); that is done with the `?view=` and `?edit=` deep links in Stage 5. The form modal (`erp-form-modal`) that wires a
  Reactive Form to `dirty`, the footer and the toast is Stage 4.

### How they behave (the same everywhere)

- **One vocabulary.** `variant`, `size`, `disabled`, `loading`; outputs named as events. There is no `color`, `class` or `style` input, and no CDK, Aria or icon-package type in a public API, so a component's internals can change
  without touching its users.
- **React with `(action)`.** It fires only when the control is usable. A disabled, loading or permission-blocked button swallows the click, so it cannot submit a form or reach a listener above it. A *loading* button keeps focus,
  its width and its accessible name; it is not natively disabled.
- **The action registry.** `ACTION_PRESETS` holds label, icon, variant and button type for every standard action, once. Changing "Save" there changes it on every screen. A button in a table that repeats ("Edit" on every row)
  takes a `label` so each has a distinct accessible name.
- **Permission-aware.** A control takes `permission="administration.basic.companies.company.create"`. The application provides the real checker through `PERMISSION_CHECKER`; the library never touches HTTP or application state.
  Without a permission the control is hidden or, with `PERMISSION_DENIED_BEHAVIOR` or `whenDenied="disable"`, shown inert with the reason for screen readers. The checker is read while a component computes its state, so it must read
  signals: that is what lets buttons appear and disappear as permissions change. This is convenience only; the backend always decides.
- **Words.** The few words the library says itself ("Loading", "Dismiss", "You do not have permission to do this.") come from `UI_TEXT`, so another language is one provider away.
- **Accessibility is part of done.** Keyboard and focus behaviour use real elements and one focus ring; colour is never the only signal; every component has an axe test.

## Adding a component: definition of done

1. It is an `erp-*` component in `src/app/shared`, exported from `public-api.ts`. If it needs something the library lacks (an icon, a token), add that first. Use the CDK or Aria inside the component, never in its public API.
2. Its stylesheet reads tokens only. If it needs a knob (a radius, a padding), add a tier 3 token for it in `theme/tokens`; do not write a value into the component.
3. It uses the common vocabulary, `(action)` for activation, `UI_TEXT` for its own words, and `PERMISSION_CHECKER` if a user can be denied it.
4. It has an entry in the UI kit (`features/dev/ui-kit`) showing every variant and state, in the look of [`adr/0014`](adr/0014-neumorphic-glass-visual-identity.md): raised for what is pressed, inset for what is typed into, flat for what is read, and
   right at every effects level and both densities. Keep its stylesheet under the 4 kB component budget: the build warns above it.
5. It has a unit test and an axe check (`expectNoAxeViolations` from `src/testing/axe.ts`). jsdom cannot measure colour contrast; that is covered by the token audit and, for a new component, by a run of axe in the browser (below).
6. `npm run lint`, `npm run test:tools`, `npm test -- --watch=false` and `npm run build` are green.

### Adding an icon

Add one line to `ICONS` in `components/icon/icons.ts`: the name, and the Lucide icon's data (`LucideX.icon`). `IconName` is derived from it, so the compiler then accepts the name everywhere. Only icons listed there reach the bundle.
Each icon costs a few kilobytes of raw JavaScript (about 3 kB; far less compressed) because the icon package ships each icon as an Angular component. If the set grows past about sixty icons, move to vendoring the icon data.

## Checking a change in a real browser

Unit tests run in jsdom, which has no layout engine, so they cannot judge colour contrast or responsive layout. For anything visual:

1. `npm start`, open `/dev/ui-kit`, and look at it in light and dark, comfortable and compact, at each effects level, at desktop, tablet and phone widths. Open the modals: the sizes, Escape after typing, a modal over a modal.
2. Run axe with colour contrast in the page, for each theme, density and a few brand colours: copy `node_modules/axe-core/axe.min.js` into `public/` for the session, load it into the page, call `axe.run(document)`, and delete the file.
   Axe measures the middle of a colour transition, and a browser pane that is not painting frames lets a 120 ms transition lag far behind the clock, so add `*{transition:none !important}` to the page first (a style element) before switching
   theme or effects. The dev server reads `public/` when it starts: restart it after adding the file. Axe cannot resolve a text colour over the canvas gradient and reports it as "incomplete"; the token audit covers those.

## Development-only pages

`features/dev/` holds pages for people building the application, such as the UI kit. Production builds do not contain them: `angular.json` swaps `dev.routes.ts` for `dev.routes.production.ts` (no routes) and builds with
`tsconfig.app.production.json`, which leaves the folder out of the compilation, so the pages are neither shipped nor checked against production budgets. Development builds, the tests and lint still cover them.
