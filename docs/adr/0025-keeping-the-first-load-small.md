# 0025. Keeping the first load small: icon data, a tokens entry point, lazy pages

Status: Accepted (2026-12-09). Built in Stage 4. Refines [0009](0009-frontend-design-system.md).

## Context

At the end of Stage 3B the initial bundle was 318 kB. With the first Stage 4 build it was 908 kB, against a build budget that warns at 500 kB and fails at 1 MB. Two things caused it, and both would have got worse with every stage:

- **Every icon of the icon package is an Angular component** of about 4 kB once compiled (a template, a factory, a definition). Seventy icons were 285 kB, and each new one cost 4 kB more.
- **A module that imports `@erp/ui` is bundled with the whole library.** Angular compiles a component to a class with static members that a bundler cannot prove unused, so importing one name from the library's barrel includes every component behind it (forms, overlays, navigation, display: 370 kB). The root component, the providers and the routes imported it.

## Decision

- **Icons are data.** `components/icon/icon-names.json` is the closed list; `tools/generate-icons.mjs` reads each drawing from the icon package once and writes `icon-data.ts` (seventy icons are 12 kB of source); `erp-icon` draws the shapes itself. The package is a development dependency, read only by the generator, and `npm run test:tools`
  fails if the generated file is stale or a name does not exist. (The Stage 2 documentation said to vendor the data if the set grew past about sixty icons; it did.)
- **`@erp/ui/tokens`** is a second, tiny entry point: the permission checker token and the library's words. Start-up code needs a token and nothing else, so it imports from there and the library stays out of the initial bundle. Everything in it is also exported from `@erp/ui`; the boundary check and the lint rule treat it as the library.
- **Pages are lazy, and so is what only they need:** each page by `loadComponent`, the Settings screens and their unsaved-changes guard as one `loadChildren` group, the toast host with `@defer (on idle)`, and the modal service by a dynamic import when a session ends. `provideLayout` is imported from its own file, because the layout barrel also exports the context bar.

## Consequences

The initial bundle is 378 kB (93 kB compressed); the library, loaded with the first page that uses it, is 341 kB (65 kB compressed), 227 kB less than before. Adding an icon is a name in a list and one command. A new start-up import of `@erp/ui` would put the library back in the initial bundle; the build budget (500 kB, a warning) is what notices, and
[`ui-library.md`](../ui-library.md) says the rule in one paragraph. If the library one day needs to be loaded by the sign-in page alone, the answer is more entry points like `tokens`, not a smaller library.
