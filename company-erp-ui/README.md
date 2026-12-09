# company-erp-ui

The Angular 22 front end of the Company ERP. Standalone components, zoneless, signals, Reactive Forms, Vitest. The wider picture is in the
[repository README](../README.md) and [`docs/architecture.md`](../docs/architecture.md).

## Run

```bash
npm install
npm start          # http://localhost:4200, proxies /api to the gateway (https://localhost:7100)
```

The backend must be running for data to appear: `scripts/dev/run-all.sh` from the repository root starts everything.

## Check

```bash
npm run lint                # eslint + stylelint + import boundaries
npm run test:tools          # proves the lint rules themselves
npm test -- --watch=false   # unit tests
npm run build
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

**Reusable UI is built once, in `shared`.** A feature never writes its own button, input, select, textarea or table, never imports the CDK, Aria or an
icon package, and never uses literal colours, font sizes, shadows or z-indexes. Lint fails the build if it does; see [`CLAUDE.md`](CLAUDE.md) for the full rules.
