# 0024. The menu, a person's preferences and their appearance

Status: Accepted (2026-12-09). Built in Stage 4; the remaining Settings menus arrive in Stage 8. Refines [0006](0006-authorization-model.md) (navigation) and [0013](0013-design-tokens-and-the-theme-engine.md) (what the theme engine remembers).

## Decision

**The server builds the menu.** `GET /api/v1/me/navigation` returns the modules, sections, menus and pages the person may see, with the permission catalog's icon, route and order, and the version of the person's permissions. A page is visible when it and its ancestors are active and the person may view it (or it is *personal*,
open to everyone who is signed in); a section, menu or module is shown only if something under it is. The one exception is a module that has no menu yet (HR, Operations, Finance, added 2026-12-11): it is shown, each of its sections reading "to be defined", to whoever is granted the module itself. A menu with a single visible page is that page. Business modules come first, in the order of the manifests, then the system module (Settings). The browser adds **Logout, always last**, in every layout: it is not data, so no permission can remove it, and it
is pinned below the scrolling menu so it is always in view. Icons arrive as plain names and are resolved against the closed icon set; an unknown name shows a neutral mark and never breaks the menu. The menu is fetched after sign-in, again when a response carries a newer `X-Authz-Version`, and cleared at sign-out.

**Routes the server lists but no screen answers are placeholders.** The router has a catch-all that looks the URL up in the person's menu: a menu entry becomes a placeholder page named after it, anything else is "not found". The menu is therefore complete and honest from the first stage, and a screen replaces its placeholder by adding a route.

**Preferences are the person's own and live on the server.** `GET`, `PUT` and `DELETE /api/v1/settings/preferences`, open to any signed-in user. A closed registry of keys (`appearance.mode`, `.density`, `.effects`, `.primary`, `typography.scale`) with typed values; `PUT` replaces the whole set and answers 400 with a field error per bad key; an unknown key is refused. Stored in
`administration.user_preferences` (a logical reference to the user, no foreign key across schemas). They follow the person to any device.

**The theme engine stays the only thing that paints.** `AppearanceSync` (layout) connects the two: after sign-in it fetches the preferences and hands them to `ThemeService`; the Settings screens change the theme live as a *preview* and save with `PUT`, or discard; leaving a screen with an unsaved preview asks first; at sign-out the appearance returns to the defaults and the browser forgets it, so
the next person on a shared computer starts clean. The engine's own parser decides what a value means, so the browser and the server cannot disagree about what is valid. The text size is `typography.scale` (`small`, `default`, `large`, `larger`), one number (`--erp-text-scale`) multiplying the root font size, so every rem-based size follows, and the browser's own font size and zoom still apply on top. The
boot script applies it before the first paint from a fixed table, never from stored text.

**The working context is a stub.** `WorkingContextStore` has the final shape (company, branch, financial year, period; a view with its load state; the headers) and says "no company yet", so the header bar, the interceptor and the UI kit do not change when Stages 5 and 5B give it something to hold.

## Consequences

What a person may see is decided in one place and cannot drift between the menu and the API. Personal settings need no permission, and the administrative ones (Login Page, Organization Defaults) are ordinary permission-controlled pages. A server that later adds a preference key does not break an older page, which ignores what it does not know. Until Stage 8, appearance has one level (the person's
own); the organization defaults and locks of the plan layer under it without changing any of this.
