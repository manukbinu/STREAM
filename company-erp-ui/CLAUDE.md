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
- **Reactive Forms**, not Signal Forms: the specification mandates them. Build shared controls on the common `ControlValueAccessor` base so Signal Forms can be adopted later.
- **Tokens only.** No colour, font-size, shadow or z-index literals outside `src/app/theme` and `src/app/shared`; use `var(--erp-*)`.
- **Areas and imports.** `shared` knows nothing of the app; `core` may use `shared`; `layout` may use `core` and `shared`; a feature may use all of those but never another feature.
  Use the aliases `@erp/ui`, `@erp/core`, `@erp/layout`, `@erp/theme`. `npm run lint:boundaries` checks it.
- **Reading a resource.** `value()` of a `resource` or `httpResource` in its error state throws. Guard it with `hasValue()` (see `system-status.ts`).
- **Testing.** Do not `await fixture.whenStable()` before flushing an HTTP request: Angular counts the in-flight request as pending work. Call `fixture.detectChanges()` to start it.
- File names follow the 2025 style guide (`button.ts`, `button.html`, `button.scss`, `button.spec.ts`). Selectors start with `erp-`.
- Commands: `npm start` (proxies `/api` to the gateway on https://localhost:7100), `npm run lint`, `npm test -- --watch=false`, `npm run test:tools`.
