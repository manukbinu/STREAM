You are an expert in TypeScript, Angular, and scalable web application development. You write functional, maintainable, performant, and accessible code following Angular and TypeScript best practices.

## TypeScript Best Practices

- Use strict type checking
- Prefer type inference when the type is obvious
- Avoid the `any` type; use `unknown` when type is uncertain

## Angular Best Practices

- Always use standalone components over NgModules
- Must NOT set `standalone: true` inside Angular decorators. It's the default in Angular v20+.
- Do NOT set `changeDetection: ChangeDetectionStrategy.OnPush` explicitly. `OnPush` is the default in Angular v22+.
- Use signals for state management
- Implement lazy loading for feature routes
- Do NOT use the `@HostBinding` and `@HostListener` decorators. Put host bindings inside the `host` object of the `@Component` or `@Directive` decorator instead
- Use `NgOptimizedImage` for all static images.
  - `NgOptimizedImage` does not work for inline base64 images.

## Accessibility Requirements

- It MUST pass all AXE checks.
- It MUST follow all WCAG AA minimums, including focus management, color contrast, and ARIA attributes.

## Components

- Keep components small and focused on a single responsibility
- Use `input()` and `output()` functions instead of decorators
- Use `model()` for two-way bound properties with `[(prop)]` syntax instead of pairing `input()` with `output()`
- Use `computed()` for derived state
- Use `linkedSignal()` for state derived from multiple reactive sources that must stay synchronized
- Prefer inline templates for small components
- Prefer Signal Forms (`@angular/forms/signals`) for new forms. They are stable in Angular v22+ and provide signal-based state, type-safe field access, and schema-based validation
- When not using Signal Forms, prefer Reactive forms instead of Template-driven ones
- Do NOT use `ngClass`, use `class` bindings instead
- Do NOT use `ngStyle`, use `style` bindings instead
- Do NOT import `CommonModule`, import only the directives and pipes the template uses, such as `AsyncPipe` or `DatePipe`
- When using external templates/styles, use paths relative to the component TS file.

## State Management

- Use signals for local component state
- Use `computed()` for derived state
- Keep state transformations pure and predictable
- Do NOT use `mutate` on signals, use `update` or `set` instead

## Templates

- Keep templates simple and avoid complex logic
- Use native control flow (`@if`, `@for`, `@switch`) instead of `*ngIf`, `*ngFor`, `*ngSwitch`
- Use the async pipe to handle observables
- Do not assume globals like (`new Date()`) are available.

## Services

- Design services around a single responsibility
- Prefer the `@Service` decorator over `@Injectable({providedIn: 'root'})` for new singleton services (Angular v22+)
- Use the `inject()` function instead of constructor injection

## Company ERP rules (these override the generic advice above where they differ)

- **Shared components only.** Every reusable UI element is an `erp-*` component in `src/app/shared`, imported from `@erp/ui`. A feature never writes a native
  `<button>`, `<input>`, `<select>`, `<textarea>` or `<table>`, never imports `@angular/cdk`, `@angular/aria` or an icon package, and never deep-imports the library
  folders. If something is missing, add it to the library first. `npm run lint` enforces all of this.
- **Modal-first records** (`docs/adr/0015`). Create, Edit and View of a record open the shared modal over the list; never a page. A feature writes one form component (it reads its mode and data with
  `injectModal()`) and opens it with `ModalService.open` (from Stage 5, through one `defineRecordModal({...})` definition per record); it never builds its own dialog, header, footer or close handling.
  A form says `modal.setDirty()` when changed and `modal.setBusy()` while saving, and `modal.close(result)` when done; Cancel, Escape and the close button are `modal.requestClose()`. Leave `size` as `auto` unless the form sizes badly; use `fullscreen`
  for a record with line items. A route path ending in `new`, `create`, `add` or `edit` and a native `<dialog>` fail lint.
- **One visual identity** (`docs/adr/0014`). Glass for layers, neumorphic for controls, all through tokens (`--erp-shadow-raised`, `--erp-shadow-inset`, `--erp-glass-*`). Raised = press, inset = type, flat = read.
  One primary (filled) action per view or modal. No depth or blur on table rows, list items or anything that scrolls. A component must look right at every `data-effects` level (`full`, `reduced`, `off`).
- **Reactive Forms**, not Signal Forms: the specification mandates them. Build shared controls on the common `ControlValueAccessor` base so Signal Forms can be adopted later.
- **Tokens only.** No colour, font-size, shadow, z-index, `border-radius`, `filter`, `backdrop-filter` or transition-time literal outside `src/app/theme`, not even in `src/app/shared`; use `var(--erp-*)`. A component that needs a knob gets a tier 3 token in `src/app/theme/tokens`.
  Change a brand or status colour by editing its seed in `tokens/_brand.scss` and running `node tools/derive-tones.mjs --write`; `npm run test:tools` audits WCAG AA in both themes.
- **The theme engine** (`ThemeService`, `@erp/theme`) is for settings screens and the shell only. Components never inject it; they read tokens. `shared` may not import `@erp/theme` or any application code: it receives what it needs through injection tokens
  (`PERMISSION_CHECKER`, `UI_TEXT`).
- **Buttons.** React with `(action)`, which fires only when the button is usable. Use the named action buttons (`erp-save-button`, ...) for the standard actions; their look lives in `ACTION_PRESETS`. Repeated buttons (a row's "Edit") take a `label`.
- **Icons** are a closed set: add one line to `ICONS` in `src/app/shared/components/icon/icons.ts`. Do not import the icon package anywhere else.
- **Adding a component** is not done until it has: an entry in the UI kit (`src/app/features/dev/ui-kit`), a unit test, an axe check (`expectNoAxeViolations` from `src/testing/axe`), tokens instead of literals, and green lint, tests and build. The checklist is in `docs/ui-library.md`.
- **Colour contrast and layout cannot be judged in jsdom.** For visual work open `/dev/ui-kit` (`npm start`) in light, dark and compact at desktop, tablet and phone widths, and run axe in the page (procedure in `docs/ui-library.md`).
- `src/testing` holds helpers for specs only; it is excluded from the application build.
- **Areas and imports.** `shared` knows nothing of the app; `core` may use `shared`; `layout` may use `core` and `shared`; a feature may use all of those but never another feature.
  Use the aliases `@erp/ui`, `@erp/core`, `@erp/layout`, `@erp/theme`. `npm run lint:boundaries` checks it.
- **Reading a resource.** `value()` of a `resource` or `httpResource` in its error state throws. Guard it with `hasValue()` (see `system-status.ts`).
- **Testing.** Do not `await fixture.whenStable()` before flushing an HTTP request: Angular counts the in-flight request as pending work. Call `fixture.detectChanges()` to start it.
- File names follow the 2025 style guide (`button.ts`, `button.html`, `button.scss`, `button.spec.ts`). Selectors start with `erp-`.
- Commands: `npm start` (proxies `/api` to the gateway on https://localhost:7100), `npm run lint`, `npm test -- --watch=false`, `npm run test:tools`.
