# company-erp-ui

The Angular 22 front end of the Company ERP. Standalone components, zoneless, signals, Reactive Forms, Vitest. The wider picture is in the
[repository README](../README.md) and [`docs/architecture.md`](../docs/architecture.md).

## Run

```bash
npm install
npm start          # http://localhost:4200, proxies /api to the gateway (https://localhost:7100)
```

The backend must be running to sign in and for data to appear: `scripts/dev/run-all.sh` from the repository root starts everything, and you sign in at the same address. The UI kit does not need it: open <http://localhost:4200/dev/ui-kit>
(development builds only) to see every shared component in light, dark and compact, and to try the theme engine.

## Check

```bash
npm run lint                # eslint + stylelint + import boundaries
npm run test:tools          # proves the lint rules themselves, audits the design tokens (WCAG AA, light and dark) and the icon data
npm test -- --watch=false   # unit tests
npm run build
npm run e2e                 # Playwright, in the Google Chrome on this machine, against the running platform (see docs/runbook-local.md)
```

## Layout

```
src/app/
  shared/     the component library: every reusable erp-* component, imported as @erp/ui
  core/       authentication, authorization, interceptors, guards, API clients   (@erp/core)
  layout/     application shell: navbar, sidebar, header, switchers              (@erp/layout)
  features/   one folder per screen area; never imports another feature
  theme/      design tokens and the theme engine                                 (@erp/theme)
```

How the design system works, and how to add a component, is in [`docs/ui-library.md`](../docs/ui-library.md).

**Reusable UI is built once, in `shared`.** A feature never writes its own button, input, select, textarea or table, never imports the CDK, Aria or an
icon package, never uses literal colours, font sizes, shadows, radii, blurs or z-indexes, and never builds a create or edit page: records open in the shared modal
(`docs/adr/0015`). The look is one identity, glass layers with neumorphic controls (`docs/adr/0014`). Lint fails the build if it does; see [`CLAUDE.md`](CLAUDE.md) for the full rules.
