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
- **Icons** are a closed set: add the name to `src/app/shared/components/icon/icon-names.json` (alphabetical) and run `node tools/generate-icons.mjs --write`; never edit `icon-data.ts` by hand, and do not import the icon package anywhere (only the generator reads it).
- **Adding a component** is not done until it has: an entry in the UI kit (`src/app/features/dev/ui-kit`), a unit test, an axe check (`expectNoAxeViolations` from `src/testing/axe`), tokens instead of literals, and green lint, tests and build. The checklist is in `docs/ui-library.md`.
- **Colour contrast and layout cannot be judged in jsdom.** For visual work open `/dev/ui-kit` (`npm start`) in light, dark and compact at desktop, tablet and phone widths, and run axe in the page (procedure in `docs/ui-library.md`).
- `src/testing` holds helpers for specs only; it is excluded from the application build.
- **Areas and imports.** `shared` knows nothing of the app; `core` may use `shared`; `layout` may use `core` and `shared`; a feature may use all of those but never another feature. A feature that needs another feature's window asks for it through a token in `core/links` (`ITEM_CREATOR`; `MAIL_ACCOUNT_PAGE` for a page) that `app.config.ts` answers with a lazy `import()` (`docs/adr/0053`, `0054`); it never imports the other feature.
  Use the aliases `@erp/ui`, `@erp/core`, `@erp/layout`, `@erp/theme`. `npm run lint:boundaries` checks it.
- **The first load.** Whatever `app.ts`, `app.config.ts` and `app.routes.ts` import is in the initial bundle, and importing `@erp/ui` (or the `@erp/layout` barrel) brings the whole component library with it: Angular components cannot be left out of a bundle one at a time.
  Start-up code takes tokens from `@erp/ui/tokens`, `provideLayout` from its own file, and loads pages, their guards and the toast host lazily (`loadComponent`, `loadChildren`, `@defer`). `npm run build` warns above 500 kB initial (it was 908 kB before this was fixed, 378 kB after).
- **Reading a resource.** `value()` of a `resource` or `httpResource` in its error state throws. Guard it with `hasValue()` (see `system-status.ts`).
- **Testing.** Do not `await fixture.whenStable()` before flushing an HTTP request: Angular counts the in-flight request as pending work. Call `fixture.detectChanges()` to start it.
- **Talking to the API** (`docs/adr/0023`). Use `HttpClient` or `httpResource` with a `/api/v1/...` path, never `fetch`. The interceptors add the bearer token, the correlation id and the working-context headers and renew the session, so a feature never touches a credential. A failed call
  arrives as an `ApiError` (`@erp/core`): switch on `code`, show `message`, hand `fieldErrors` to `applyServerErrors(form, ...)`. Expected failures are values (`{ ok: false, error }`), as `AuthService.signIn` does; do not let a screen's happy path depend on a thrown error.
- **Screens are pages in the shell.** A routed screen is `erp-page` with an `erp-page-header` (its one `<h1>`) and cards; it does not draw the menu, the header or the footer. The menu is `GET /me/navigation`; a route the menu lists but no screen answers yet falls through to the placeholder page, so a new screen is a new route and nothing else.
  A route that leaves unsaved work behind asks first (`canDeactivate`, see `settings/unsaved-appearance.guard.ts`).
- **Forms.** Controls are shared (`erp-text-input`, `erp-password-input`, `erp-checkbox`, `erp-select`, ...) and carry their own label, hint and message line; give them a `label` and a form control, nothing else. Validation messages come from one registry (`provideValidationMessages` to add or change one). On submit call
  `form.markAllAsTouched()`, and focus the first invalid control with `focusFirstInvalid`. Records open in `erp-form-modal`, which does all of this.
- **Lists and records** (Stage 5, `docs/adr/0028`). A list screen is `erp-list-page` with `erp-filter-bar`, `erp-data-table` (`erp-column` and `erpCell`, rows from a resource, `rowKey`), `erp-row-actions` and `erp-paginator`, its state in the address through `injectListQuery`; never a native `<table>`. A record opens in the modal from the list with `defineRecordModal` and
  `injectRecordRouting`, so `?view=ID` and `?edit=ID` open it and Back closes it. In `features/administration`, `injectRecordList` loads a list and runs its row commands; copy a finished screen (companies) rather than starting from nothing.
  **A list opens with the record made last first** (`docs/adr/0062`): `defaultSort: NEWEST_FIRST` (from `@erp/ui`) and `'createdAt'` among its `sortKeys`; the RFQ list (by number) and Deleted records (`LAST_DELETED_FIRST`) are the only written exceptions, and `tools/list-order.test.mjs` fails any other.
- **Appearance** (Stage 8, `docs/adr/0034`). Every setting is a `data-*` attribute or a token set by `ThemeService` (`@erp/theme`), which paints a colour set only if `checkAppearance` finds it readable (WCAG AA); a component reads tokens and never a setting. The Settings screens drop the keys the organization has locked before they save, show `theme.issues()` and block Save on `!canSave()`; Reset always works.
  Fonts are loaded on demand and never added to the first load. A client-side check of an upload is a quick message: the server judges the bytes.
- **The activity log on screen** (Stage 7). A list that grows while it is read is paged by cursor (`injectKeysetQuery` with `erp-keyset-paginator`), never by page number; times are shown in the person's own time with the UTC time as a tooltip (`shared/data/instants.ts`); a record's history and a person's activity are `erp-timeline`, what changed is `erp-diff-viewer`.
- **Permissions on screen** (Stage 6, `docs/adr/0032`). The catalog is drawn with `erp-permission-tree` (grants mode edits a role, effective mode shows what a person may do); a screen never works out what a permission covers itself, it uses the pure functions in `shared/tree/permission-cascade.ts`. What the server says (`permissions.exceeds_yours`, `user.last_administrator`, ...) is shown in words; the UI hides what a person cannot do, and the API refuses it anyway.
- **Dates and life cycles** (Stage 5B). A calendar date is a `yyyy-MM-dd` string, shown with `erp-date-picker` and handled with `shared/forms/date-picker/dates.ts`: never a `Date` and never a time zone. The actions that move a financial year or period along are shared (`features/administration/financial/lifecycle.ts`, `lifecycle-commands.ts`); a reason that is kept is asked for with `askReason`.
- **The working context** (`docs/adr/0026`). Where the person works (company, branch, later year and period) is `WorkingContextStore` in `@erp/core`, one per browser tab; read `company()`, `branch()` and `key()`, never the headers (the interceptor adds them). A list or screen that depends on it reloads when `key()` changes, and a modal closes. The store asks the person to choose when it must (`ContextCoordinator`).
- **The dashboard and its figures** (`docs/adr/0064`). The page after signing in (`features/dashboard`) draws one answer, `GET /api/v1/dashboard/summary`: a part that arrives as null is not drawn, and the page never decides who may see what. It is made of the shared figures: `erp-stat-tile` (a single figure; a link when it has a `route`), `erp-trend-chart` (a few counts over time, stacked on one scale, with a table for a screen reader), `erp-donut-chart` (one whole and its few parts, the list beside it being the chart), `erp-meter` (how much of a whole, as a bar or a ring, the measure in words) and `erp-bar-list` (how many of each, ranked, one hue, the first few and the rest in words). A mark's hue is a `FigureTone`: kinds in the order `primary`, `accent`, `secondary` and never `secondary` beside `primary`, `neutral` for what is left over, `muted` for what is missing, a status tone only for a status. Every figure is text in the text colours and a link to its list narrowed to what it stands for; a chart sits on a flat card; no supplier is ever named. Signing in always lands on `/` (`HOME_URL`): never add a `returnUrl` to the sign-in page.
- **Specs.** `src/testing/core.ts` builds sessions and problem documents and links two tabs; `src/testing/dom.ts` finds things as a person would (a field by its label, a button by its name). End-to-end tests are `e2e/*.e2e.ts` (Playwright, system Chrome, `npm run e2e`, platform running): they read the page by role and label, never by class.
- File names follow the 2025 style guide (`button.ts`, `button.html`, `button.scss`, `button.spec.ts`). Selectors start with `erp-`.
- Commands: `npm start` (proxies `/api` to the gateway on https://localhost:7100), `npm run lint`, `npm test -- --watch=false`, `npm run test:tools`.
