// The application shell and what belongs to it, imported as '@erp/layout'. It may use the core, the shared library and the theme engine.
//
// The shell component itself (shell/shell.ts) is not exported from here: the router loads it lazily by its own path, so the sign-in page,
// which needs none of it, does not carry it.

export { AppTitleStrategy } from './app-title-strategy';
export { AppearanceSync, type AppearanceSaveResult } from './appearance/appearance-sync';
export { appearanceFromPreferences, preferencesFromAppearance } from './appearance/appearance-preferences';
export { ContextBar } from './context-bar/context-bar';
export { provideLayout } from './provide-layout';
