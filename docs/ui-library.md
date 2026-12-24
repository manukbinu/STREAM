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
| `src/app/core/` | `@erp/core` | The session, authorization, the menu, the working context, preferences and the HTTP plumbing (Stage 4; [`adr/0023`](adr/0023-the-angular-session.md), [`0024`](adr/0024-the-menu-preferences-and-appearance.md)) | `core`, `shared` |
| `src/app/layout/` | `@erp/layout` | The shell, the working-context bar, the appearance sync, the page titles (Stage 4) | `layout`, `core`, `shared`, `theme` |
| `src/app/features/` | | One folder per screen area | Its own folder, `core`, `shared`, `layout`, `theme`; never another feature (one that needs another's window or page asks through a token in `core/links` that the root answers, `docs/adr/0053`, `0054`) |

**The first load.** A module that imports `@erp/ui` is bundled with the whole library, because Angular components cannot be left out of a bundle one at a time. So what runs before the first page (the application's providers, the routes, the root component) must not import it: it takes its tokens from `@erp/ui/tokens`
(the permission checker and the library's words), gets `provideLayout` from its own file, and loads the pages, the guards that need the library and the toast host lazily. The sign-in page then costs about 90 kB of JavaScript compressed in all (the build warns above 500 kB raw before the first page).

The rules are enforced, not requested: `npm run lint` (ESLint, Stylelint and the import-boundary check) fails on a native `<button>`, `<input>`, `<select>`, `<textarea>` or `<table>` outside `shared`, on an inline `style`,
on importing the CDK, Aria or the icon package outside `shared`, on deep imports into `shared`, on the library importing application code or the theme engine, and on a colour, font-size, shadow, z-index, radius, blur or transition-time literal in any stylesheet outside
`theme`, on a native `<dialog>` outside `shared`, and on a feature route that ends in `new`, `create`, `add` or `edit`. `npm run test:tools` proves the rules themselves.

## The two rules every screen follows

**One visual identity** ([`adr/0014`](adr/0014-neumorphic-glass-visual-identity.md)). Three depth levels: the canvas; glass layers on it (sidebar, top bar, modals, popovers, toasts); neumorphic controls on those
(buttons, inputs, cards, widgets). Raised means "press me", inset means "type here", flat means "read me". One filled primary action per view; tables and form bodies are flat; nothing that scrolls or repeats is blurred.
The look to build to is [`design/preview.html`](design/preview.html): open it in a browser and switch theme, effects level, density and accent.

**Records open in the shared modal** ([`adr/0015`](adr/0015-modal-first-record-forms.md)). Add New, Edit and View never navigate to a page. A feature provides a form component and a `defineRecordModal` definition; the
library does the rest (size from content, focus, unsaved-changes question, footer, animation, deep links for View and Edit).

Both are built: the tokens, the restyled components and the modal core are the Stage 2 addendum; the form controls and the form modal are Stage 4; the list page and `defineRecordModal` arrive in Stage 5.

## The application around the library (Stage 4)

`shared` knows nothing of the application; these areas are where the application lives. A screen is written against them, not against HTTP.

| What | Where | Notes |
|---|---|---|
| The session | `core/auth` (`AuthService`) | `signIn`, `signOut`, `changePassword` return `{ ok, ... }`; `status`, `user`, `isReady` are signals. The access token never leaves memory. A refresh happens only when the app is used, one at a time across tabs; the tabs tell each other about sign-in and sign-out. `SessionRouter` moves the person when the session ends (to the sign-in page, and from there to the dashboard) or a new password is required. [`adr/0023`](adr/0023-the-angular-session.md), [`0064`](adr/0064-the-dashboard-shows-what-a-person-may-see-and-signing-in-starts-there.md) |
| HTTP | `core/http` | Two interceptors (correlation id, working-context headers, `ApiError`; bearer token and renewal). Every failure is an `ApiError` with a stable `code`, `fieldErrors` and a `correlationId` |
| Guards | `core/auth/auth-guards.ts` | `authenticatedGuard`, `guestGuard`, `passwordChangeGuard`, `permissionGuard(...codes)`. Signing in always lands on the dashboard (`HOME_URL`, [`adr/0064`](adr/0064-the-dashboard-shows-what-a-person-may-see-and-signing-in-starts-there.md)): nothing is kept of the page a person was on or asked for. `returnUrl` is only for coming back from the change-password page, and is only ever a path inside the application (`safeReturnUrl`) |
| Files | `core/http` (`FileDownloads`) | A file only a signed-in person may read is asked for with `HttpClient` (the token and the working context go with it) and handed to the browser from memory: `save(url, name)`, `download(url, fallbackName, params)` (under the name the server gives, `Content-Disposition`), and `openInNewTab(url, fallbackName, params)` (a PDF to print: a tab of its own, or saved instead when the browser would not open one, and it says which). A file that is refused fails as any call does, with the `ApiError` the server's problem makes (the interceptor reads the problem it sent in place of the file). Provided as the library's `FILE_EXPORTER`, which `erp-export-menu` uses |
| What the person was told | `core/inbox` (`InboxStore`), `layout/inbox` (`erp-inbox-menu`) | The number on the bell is asked for every minute while the person is signed in and the tab is in view; the list is asked for when the panel opens. Choosing a notification reads it, moves the person to the company or branch it was made for (a refusal is said in a toast), and goes to where it leads |
| The person's own mail | `core/mail` (`MailAccountApi`, `mailFailureText`), `features/settings/mail-account` | `/api/v1/me/mail-account`: the address mail in the person's own name goes out from, whether mail can be sent as them and why not. Settings, Mail edits it. Enquiries to suppliers do not use it: they go out from the organization's mailbox ([`adr/0066`](adr/0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md)), and the Suppliers tab of an RFQ asks `GET /operations/rfqs/enquiry-sender` whether Send can go |
| Permissions | `core/authz` (`PermissionStore`) | Provided as the library's `PERMISSION_CHECKER`, so `erp-button permission="..."` and `*erpHasPermission` follow the server; refetched when a response carries a newer `X-Authz-Version` |
| The menu | `core/navigation` (`NavigationService`) | `GET /me/navigation`: what the person may open, in order, with icons and routes. Logout is added by the shell and is always last. A route the menu lists but nothing answers yet is a placeholder |
| The working context | `core/context` (`WorkingContextStore`, `WorkingContextApi`), `layout/context-bar` | Company and branch (the year and period arrive in Stage 5B) chosen in the header, with every state (loading, error, no company yet, something to choose, nothing assigned, closed or locked period). **Per tab**: the choice lives in the tab's `sessionStorage`, goes out as three headers on every request, and is validated by the server each time it changes and when access changes; `key()` changes with it so a list loads again. When something is missing the selection dialog asks (once per gap); on a phone one button stands for the selects. [`adr/0026`](adr/0026-where-a-person-may-work.md) |
| Preferences | `core/preferences`, `layout/appearance` | A person's theme, brand colour, effects and text size, kept on the server and applied by the theme engine; the Settings screens preview live and save, and leaving with an unsaved preview asks first |
| The shell | `layout/shell` | Glass sidebar and top bar, a drawer below tablet width, a skip link, focus moved to the page after each navigation. Loaded by the router, not by the sign-in page |

The pages built on them: sign in, change password (forced, or by choice from the account menu), the dashboard (`features/dashboard`: the working company's figures from one answer, [`adr/0064`](adr/0064-the-dashboard-shows-what-a-person-may-see-and-signing-in-starts-there.md)), Settings > Theme and Typography, and placeholders for everything the menu lists but nothing answers yet (`features/auth`, `home`, `settings`, `system`). Helpers for specs are in `src/testing` (`core.ts`, `dom.ts`, `axe.ts`);
the end-to-end tests are in `e2e/` ([`runbook-local.md`](runbook-local.md#end-to-end-tests)).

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

- `data-theme="light|dark"`, `data-density="comfortable|compact"` and `data-effects="full|reduced|off"`. Light is the default; `system`, when a person chooses it ("Match my device"), follows the operating system live.
- For a chosen brand colour, ten custom properties `--erp-seed-primary-<light|dark>-<fill|hover|active|on|text>`. The seed is moved only as far as needed, so any colour a user picks gives a fill that stands out
  from its surface (3.5:1), a label that reads on it in every state (4.5:1) and a text/link tone that reads on the text surface and on a tint of itself (4.5:1), in both themes. A pale yellow becomes a deeper yellow, not an unreadable button.
  The guarantee is measured on two **reference surfaces** per theme (`SURFACE` and `TEXT_SURFACE` in `theme/color.ts`, `--erp-color-reference` and `--erp-color-reference-text` in the tokens; the audit checks they agree): the least
  favourable surface a fill can sit on, and the least favourable one that holds brand-coloured text. They differ in the dark theme, where a fill sits on the flat surface but a link also sits on a raised card, which is lighter.
- It remembers the settings in `localStorage` (`erp.appearance`). `public/theme-boot.js`, a tiny blocking script, applies them **before the first paint**, so there is no flash of the wrong theme; it is a file, so the content security
  policy needs no exception. Another tab's change is followed live. `reset()` forgets everything; the application calls it at sign-out so the next person on a shared PC starts clean (Stage 4).

Components never inject `ThemeService`; they read tokens. Only settings screens and the shell do. The browser storage is a cache: from Stage 8 the server holds the real preferences.

## The components

Built so far (Stage 2 and its addendum, and Stage 4). Each stage adds the ones it needs. Every one has an entry in the UI kit, a unit test and an axe check.

| Component | Notes |
|---|---|
| `erp-icon` | A closed set, by name (`icon-names.json`, drawn from `icon-data.ts`); decorative unless given a `label` |
| `erp-spinner` | Announces "Loading"; `label=""` makes it decoration; pulses instead of turning for reduced motion |
| `erp-skeleton` | A placeholder in the shape of what is loading: `shape` `line` `block` `circle`, `width`, `height`. Decoration: the region that holds them says it is busy, once |
| `erp-button` | Raised ("press me"); `primary` is the one filled action of a view. Variants `primary` `secondary` `ghost` `danger` `success`; sizes `sm` `md` `lg`; `disabled`, `loading`, `pressed` (toggle), `icon`, `permission`; `truncate` lets it be narrower than its text, the label cut with an ellipsis (a long name on a phone) |
| `erp-icon-button` | Icon only; its `label` is required (it is the accessible name) |
| `erp-save-button`, `-save-and-new-`, `-cancel-`, `-add-`, `-edit-`, `-delete-`, `-restore-`, `-back-`, `-close-`, `-reset-`, `-search-`, `-refresh-`, `-export-`, `-import-`, `-print-`, `-approve-`, `-reject-button` | The standard actions, all from `ACTION_PRESETS`; `erp-action-button preset="..."` picks one by name |
| `erp-form-actions` | The Save and Cancel footer of a form |
| `erp-card` | `variant` `raised` (default, neumorphic) or `flat` (no depth: dense data, or a card in a card); heading, subheading, `erpCardActions` and `erpCardFooter` slots, `padding="none"` for full-bleed content (a table: a heading then stands over its first column). Where the heading would be left too little room (a phone), the actions go under it |
| `ModalService`, `injectModal()`, `ConfirmService` | Every record form, edit and view: see "Modals" below |
| `erp-alert` | `info` `success` `warning` `danger`; warnings and errors are announced as they appear; every tone has its own icon |
| `erp-text-input`, `erp-password-input`, `erp-textarea` | Inset wells ("type here"): label, hint and one reserved line for the message are part of the control; `readonly` and a control inside a view-mode modal show a flat value. `erp-text-input` takes `type` (`text` `email` `search` `tel` `url`), `placeholder`, `autocomplete`, `inputmode`, `maxlength`, `icon`; the password input has a show/hide button and `autocomplete` (`current-password` or `new-password`); the textarea weighs 2 for the modal and can show a character counter |
| `erp-checkbox` | A real native checkbox, styled; the label is the `label` input or the content; `[(indeterminate)]` |
| `erp-switch` | On or off, for a choice that reads as a state ("Active"), with the words for each side (`onText`, `offText`). A native checkbox with the role `switch` |
| `erp-segmented-control`, `erp-radio-group` | One choice among a few. The segmented control is a pill track (`iconOnly`, `stretch`); the radio group is a list or, with `variant="swatch"`, round colour choices (the colour is data on each option, and the label is always the name). Arrow keys, roving focus. `showLabel="false"` keeps the label as the accessible name only |
| `erp-radio` | One radio button on its own, for choices that are not one under the other: a table whose row is the question and whose columns are the answers. A real native radio: those with the same `name` are one group, with one Tab stop and the arrow keys. What is written in it is its label; `context` says to a screen reader what the row and the column say to the eye ("13.00 from Sample Trading FZE for item 1"). It holds nothing: `checked` says whether it is chosen, `(chosen)` that a person chose it |
| `erp-form-field`, `erp-form-grid`, `erpFormSpan`, `erp-form-section` | The chrome around a control (also for composite controls), a grid that is one column below 32 rem of its own width and two above (three from 48 rem inside a modal), a field that spans it, and a titled group of fields |
| `erp-form-modal` | What every record form is wrapped in ([`adr/0015`](adr/0015-modal-first-record-forms.md)): tells the modal when the form is dirty and busy, validates and focuses the first invalid field, saves through `save(value)` and maps the answer (`{ ok, value }` or `{ ok: false, fieldErrors }`) to a toast, the field messages and an alert, closes with the saved value or resets for Save and New, and draws the footer (Cancel, Save and New, Save; or Close and Edit in view mode). The filled button says "Save" unless `saveLabel` gives it the verb of what it does ("Read files" in the RFQ import), and the rest is the same: the check of the fields, the answer of the server, the toast. `closeOnly` is for a record that can no longer be changed although its window was opened for editing (it was completed there): Close stands in the place of Cancel and Save, and the keyboard is on it |
| `VALIDATION_MESSAGES`, `applyServerErrors`, `focusFirstInvalid` | One registry of validation messages (`provideValidationMessages` adds or replaces one); the server's field errors placed on the controls they belong to (case-insensitive, dotted and indexed names), with what could not be placed returned; the first invalid control focused |
| `erp-select` | A single choice, a select-only combobox (one `ControlValueAccessor`; `ngModel` and reactive forms; or `[(value)]` alone). `variant="field"` is an inset well with label, hint and message; `variant="chip"` is the compact raised pill with an icon that the working-context bar uses (its `ariaLabel` is required). Options carry a label, an optional description and icon, and can be disabled; `searchable`, `clearable`, `loading` and `emptyText`; arrows, Home, End, type-ahead, Escape (which closes only the list) |
| `erp-menu-button` | The action menu (the account menu): projected content is the trigger, `items` are the entries (`tone="danger"`, `separatorBefore`), `heading` and `description` say who is signed in. WAI-ARIA menu button; it closes and returns focus to its button before `itemSelected` fires |
| `erpPopover`, `erpTooltip` | A glass panel anchored to its trigger (the base of the select and the menu; roles `dialog`, `listbox`, `menu`), and the tooltip: hover and keyboard focus, hoverable and dismissable with Escape, attached to the host as its description |
| `erp-toast-host`, `NotificationService` | `success`, `error`, `warning`, `info` or `show` raise a toast, whose glass is tinted by it (green for success, red for an error, orange for the rest); the host, placed once in the root template, draws them (bottom end, pauses its clock while the pointer or focus is on a toast, at least one second after it leaves) and announces them through regions on `<body>`, which stay audible while a modal is open. A second host stays empty, so a toast is never shown twice |
| `erp-inbox-bell`, `relativeTime` | The bell of the top bar: a button with the number of things the person has not read (the number drawn stops at 99+; the button's name keeps the true one: "Notifications, 3 unread") that opens a glass panel, the popover, listing what they were told: a title, a line or two, how long ago (`relativeTime`: "5 min ago", "Yesterday", then the date) and an unread dot with the word "Unread" for a screen reader, never the dot alone. It owns nothing: `items`, `unreadCount`, `loading` (placeholder rows only while there is nothing to show, so what is there is never blanked) and `error` come in; `opened` (ask for the list), `itemSelected` (the panel closes, focus goes back to the bell and the item is handed back as it was given, so a screen can carry more than `InboxItem` says), `markAllRead` (the panel stays open, so the person sees them become read) and `retry` go out. "You are all caught up." when there is nothing. The application's own is `erp-inbox-menu` in the shell, fed by `InboxStore` of the core |
| `erp-export-menu`, `FILE_EXPORTER` | One menu, in the actions of a list or of a record's window, that prints and exports: Print (the PDF opens in a tab of its own; saved instead, and said so, when the browser would not open one), Download PDF and Download Excel. Given the `url` of the list or the record (it adds `/print` and `/export`), `params` (a function, read **when the person chooses**, so it is the search, filters and sort of that moment: `query.params` of `injectListQuery` is one; paging is left out, every row is taken), and the two rights (`printPermission` for Print, `exportPermission` for the downloads; what is not allowed is not offered, and the whole menu is not there when neither is). While one is being made the menu says "Working…", its entries wait and a screen reader hears it. A file that cannot be made says why in a toast in the server's own words (`export.too_many_rows` says how long the list is and to narrow it), and nothing is cut. It makes its files through the `FILE_EXPORTER` the application provides (core's `FileDownloads`): the library never touches HTTP |
| `provideLiveControls()` | For a part of a record's window that is a place to work and not a record to read (the Suppliers tab of an approved RFQ): the controls in it stay editable in a modal that only shows a record (`mode: 'view'`), where every control is otherwise flat, read-only text. Put it in the `providers` of the component that is the place to work; a control that is set `readonly` stays so |
| `erp-avatar`, `erpInitials` | A raised disc with a picture or the initials of a name (drawn by the stylesheet, so they are not text in the button that holds them). Decoration unless given a `label` |
| `erp-status-badge` | A dot and a word in a tone (`neutral` `success` `warning` `danger` `info`); never colour alone |
| `erp-carousel`, `erpCarouselSlide` | A few slides that take turns (`interval`, six seconds): they wait under the pointer and the keyboard, a button stops them for good, and nothing turns for a person who asked for less motion. A bar per slide, arrow keys (mirrored right to left), Home, End and swipe. A new slide is read out only while nothing turns by itself. Used by the sign-in page |
| `erp-empty-state`, `erp-page`, `erp-page-header`, `erp-placeholder-page`, `erp-error-page` | A routed screen is `erp-page` with an `erp-page-header` (its one `<h1>`) and cards. The placeholder is what a menu entry opens before its screen exists; the error page has a title, a sentence and an icon for `not-found`, `forbidden`, `offline` and `error`, a way out in its `erpErrorPageActions` slot, and a reference for support |
| `*erpHasPermission` | Shows a template only with a permission (a code or a list, `any` or `all`), and follows the permissions as they change |
| `erp-breadcrumb`, `erp-nav-menu` | The trail to the current page; the main menu: modules, sections and menus that open and close (an accordion: a module opens to its sections, a section to its menus, a menu to its pages; a module starts open, and the one that holds the current page is open, and a closed one that holds it shows a dot), links, and actions pinned below the scrolling list (Logout). A section the client has not defined yet opens onto "To be defined". In a collapsed sidebar (a rail of icons) the modules are only labels, what is in them is always shown, and each section and menu is its icon and opens its pages in a flyout. Entries it cannot draw are left out, an unknown icon is a neutral dot, the current page is marked by the router's address (exact path), and the keyboard has one Tab stop with arrow keys inside |

| `erp-data-table`, `erp-column`, `erpCell` | The one table of the application (a native `<table>` lives only here), flat: hairlines and a tint under the pointer. `label`, `rows`, `rowKey`, `loading`, `error` (with Retry), `sort` (a `model`: the table asks, the screen sorts), `emptyTitle`/`emptyDescription`, `rowTone` (`muted`, `removed`, `highlight`). Columns say `id`, `header`, `sortable`, `primary` (its cells are row headers), `align`, `hideBelow` (a container query on the table's own width), `width`, `headerHidden`. Loading with rows keeps them, muted, under a progress line: never opacity, which fails contrast. The scrolling box is a keyboard-reachable region only while it overflows. **Many columns, and sums** ([`adr/0069`](adr/0069-a-price-comparison-selects-a-supplier-for-each-item-and-keeps-the-prices-it-was-completed-with.md)): `sticky` keeps a column in place while the others scroll under it (the first one, which says what each row is; give it a `width`), `note` is a quieter second line under a header, `footerRows` with a column's `erpFooterCell` are rows under the table that sum it up, in a real `<tfoot>` that stays in sight, and `cellsFrom="top"` starts every cell of a row at the same height when its cells are of several lines. What the keyboard reaches is scrolled clear of whatever stays in place (WCAG 2.4.11), in every table |
| `erp-paginator` | "1–25 of 132", first / previous / next / last and rows per page; owns nothing (`page`, `pageSize`, `total`, `pageSizes` in, `pageChange`, `pageSizeChange` out). One page only shows the count |
| `erp-filter-bar` | A search box (`[(search)]`, debounced, Enter at once) and the filters of a list (`erp-select variant="chip"`, a segmented control); "N filters active" and Clear filters when `activeCount` > 0 |
| `erp-row-actions` | What can be done with a row: the first two are icon buttons with tooltips, the rest are in a "More actions" menu. `RowAction { id, label, icon, permission?, tone?, disabled?: boolean \| reason, hidden? }`; the accessible names carry the row (`context`); a disabled action says why |
| `erp-list-page` | `erp-page` with the places of a list: `heading`, `description`, and the slots `erpListActions` (the one filled action), `erpListFilters`, the table, `erpListFooter` (the paginator) |
| `erp-description-list`, `erp-description-item` | A record read, as a real `<dl>`: `label`, `value` or content; a missing value shows a dash and "Not set". `columns` is `auto` (one or two, by its own width), `1`, `2`, or `fit`: as many as there is room for, for the facts at the head of a wide window |
| `injectListQuery(config)` | The state of a list in the address: `page`, `pageSize`, `sort=name:asc`, `q` and one key per filter, defaults left out, Back works, a bad address means the default. `params` is what to ask the API for. A list of records opens newest first: `defaultSort: NEWEST_FIRST` (`createdAt`, descending; ADR 0062) |
| `erp-multi-select` | Any number of the things in a list; a form control whose value is an array. `variant="field"` is an inset well of removable chips ("+N more" for the ones that do not fit), `variant="chip"` the select's pill for a bar of filters. Read-only (a record that is only looked at) it is the chips alone on as many lines as they need; with more than thirteen it shows the first twelve and a "Show all N" button, so that a record with hundreds stays readable. The open list is the select's, with a check per option, a search box above `searchThreshold` options, "Select all" and "Clear" and `maxSelected`. **Every multi-select has "Select all" and "Clear"** (and Ctrl+A): `showSelectAll` is on unless a list that must never be chosen whole says `[showSelectAll]="false"`. "Select all" chooses the options the list shows, so with something typed in the search box it is the ones found (it is off while the options are on their way, and when it would pass `maxSelected`); "Clear" takes off everything chosen except what cannot be changed. Pressed with the keyboard, a button that switches itself off hands the focus back to the search box or the control. A value no option has (a deleted role) stays visible as a dashed chip, so it can be removed. **Asking the server** (`[search]`, the lookup's shape with the options of a select; `debounceMs`): for a list too long to hold, such as the manufacturers of a company, the list is what the server answers for what is typed, exactly as it came (opening it asks for `''`, typing asks once the person stops, a newer question drops an older one, nothing is filtered or put in another order here), the search box is always there, and nobody holds the whole list, so the button says "Select all shown": it chooses what the server answered for what is typed (at most what it gives at once; new choices go at the end, in the order shown; it is off while the server is being asked), and "Clear" takes off everything chosen, what the list does not show too; a failure says so and ends the list in a row "Try again" that the keyboard reaches. The values already held are named by `chosenOptions` (their labels, which the screen has from its record) and the ones ticked since are remembered, so what is chosen stays chosen and keeps its chip across searches; the value keeps the order the person chose in, and a value nothing names is still the dashed chip. Without `[search]` the control is as described above |
| `erp-lookup` | One choice from a list too long to hold, asked of the server: `[search]` returns an observable or a promise (debounced; a newer question drops an older one), `[resolve]` names a value already held. States idle, searching, no results, failed (with "Try again") |
| `erp-tabs`, `erp-tab`, `erpTabContent` | Flat tabs with a badge and an error mark. A panel is made when first shown and kept, all panels share one grid cell so switching moves nothing (`height="shown"` makes the group as tall as the tab that is shown instead, for a full-screen window whose tabs are of very different lengths); when `focusFirstInvalid` finds the mistake on a tab that is not shown, that tab is shown first; a record modal that holds tabs asks for `xl`. `[(selected)]` holds the id, `TABS` is the array for `imports` |
| `DrawerService`, `injectDrawer()`, `erpDrawerFooter` | A glass sheet from the start, the end or the bottom for a secondary task (the filters of a list on a phone, the working-context sheet). Focus trap, focus back, the page behind inert; one at a time and never over a modal |
| `erp-date-picker` | A calendar date as `yyyy-MM-dd` (or `null`), in the inset well: a native `<input type="date">` inside, so the keyboard, the calendar and the order of day, month and year are the browser's, with `color-scheme` following the theme. `min`, `max`, `required`, `readonly` (read-only shows a long date). Errors `date` and `dateRange` come from the validation-message registry. `shared/forms/date-picker/dates.ts` holds the helpers that never touch a time zone (add days or months, compare, format, range label) |
| `askReason` (`ConfirmService`, `ModalService`) | A question that wants a reason in words: the confirm button waits for one, Escape and Cancel answer `null`; used where the reason is kept (reopening a closed year or period) |
| `open`, `closeOut`, `lock`, `reopen` presets and buttons | The life-cycle actions (`erp-open-button`, `erp-close-out-button`, `erp-lock-button`, `erp-reopen-button`); `closeOut` because `close` already dismisses a modal. `erp-status-badge` takes an `icon`, and `erp-form-modal` a `[erpFormModalActions]` slot for a record's own actions beside Cancel and Save |
| `erp-tree` | The WAI-ARIA tree, flat (it scrolls): `nodes` (`{ id, label, icon?, children?, disabled? }`), `[(expanded)]`, optional single `[(selected)]`, loading and empty states, `erpTreeNode` to draw a node's own content. One Tab stop; arrows, Home, End, `*`, Enter, Space and type-ahead |
| `erp-permission-tree` | The permission catalog as an ARIA treegrid: a row for every node at every level, a column for every action (`All actions` first). In `grants` mode (**cascade down**) a box exists only where the action does, a grant covers the node and everything under it (pages added later too), a box something above covers is ticked, quieter and cannot be unticked below ("from Administration"), and `[(grants)]` is always the minimal list. In `effective` mode it is read-only: a mark and a word per cell (Allowed, Taken away, Not given) and where it comes from. Filter, Expand and Collapse all, per-row counts; it scrolls inside its own box with the header and first column kept in view. The cascade rules are pure functions (`permission-cascade.ts`) with their own tests |
| `erp-date-range-picker` | A range of calendar dates, `{ from, to }` as `yyyy-MM-dd`, in the inset well: two native date fields with preset chips (Today, Last 7 days, Last 30 days, This month, Clear) and the check that `from` is not after `to` (`dateOrder`) |
| `erp-diff-viewer` | Old and new values of a record side by side, stacked on a narrow container: per property added, removed or changed (a word and a drawing, never colour alone), nested objects and arrays flattened to dotted paths, `labels` for display names, unchanged hidden by default, long values cut with "show more". The diff is a pure function with its own tests |
| `erp-timeline` | A vertical list of events (time, title, description, who, icon, tone) with a heading per day, loading, error and empty states and slots for "show more"; used for a record's history and a person's activity |
| `injectKeysetQuery`, `erp-keyset-paginator` | The state of a list that is paged by cursor, in the address (filters and the cursor, defaults left out, a bad value falls back), and its Older / Newer buttons with the range of times shown; never page numbers or a count |
| `erp-disclosure` | A heading that opens and closes a part of the page (technical details); keyboard and screen-reader complete. `plain` is for one among other lines, as in a table's cell: no line over it, and its words start where the lines above it do |
| `erp-stat-tile` | One figure a page leads with: what it counts (`label`), the number (`value`: a number is written for the person's language, text is shown as given, `null` is a dash, or a placeholder while `loading`), a line about it (`hint`) and an `icon`. The number is the chart: a single value is never drawn as a bar. With a `route` (and `queryParams`) the whole tile is a real link to the list it counts, raised, sinking when pressed; without one it is only read. `variant="plain"` has no surface of its own, for a row of figures inside a card (a card is never put in a card), and with a `tone` its name is drawn as the status badge of that tone: the stages of a document side by side. `iconTone` gives the well of its drawing a hue (the brand's by default; one for each list in a row of tiles), and `iconFilled` fills it for the one tile that leads |
| `erp-bar-list` | How many of each, ranked: a real list (`label` names it) of rows with a name (`label`, and a `detail` before it such as a group's number), the figure in words (`unit` is said after it for a screen reader: "372 items") and a thin bar as long as the figure is large against the largest (or against `max`). One hue for every bar: the names tell the rows apart, so there is no legend and the heading of the card says what is counted. A row with a `route` is a link; a `description` is the sentence shown on hover and keyboard focus (its share of the whole), beside the figure and never instead of it. The screen gives the rows in order and as many as are worth reading, and says what it leaves out in `caption`. It sits on a flat card: the brand fill is audited on the flat surface |
| `erp-meter` | How much of a whole: a `label`, the measure in words (`figure`: "1,184 of 1,331 (89%)", written by the screen) and a bar along a track of the same hue (`value` of `max`). The bar is a `meter` for a screen reader, named by the label, whose value text is the words; nothing for nothing, never past the end, and nothing of a whole that is nothing. `shape="ring"` bends it into a circle with a short figure in its middle (`emphasis`: "89%"); `tone` (`primary`, `accent`, `secondary`) tells two side by side apart |
| `erp-donut-chart` | One whole and its few parts: a ring cut into the `segments` (`{ label, value, tone, description?, route?, queryParams? }`, drawn in the order given, from the top, clockwise, with the surface showing between them), the whole in its middle (`figure`, `caption`), and beside it (under it with `stacked`) every part by name with its figure and its share. That list is the chart for a screen reader (`label` names it, `unit` is said after each figure) and the drawing is decoration; a part with a `route` is a link. With a `total` larger than the parts add up to, the rest of the ring is left empty. Six parts at most; a bar list says more where there are many |
| `erp-trend-chart` | A few counts over time, stacked: `points` (what each is called: a day) and up to three `series` (`{ label, tone, values }`, a figure for every point, the bottom one first), each a band with a line along its top, on one scale from nothing to a round figure above the largest total (`roundScale`). The series are named above the drawing with what each stands at now; the pointer is told every figure of the point it rests over (and what they add up to, `totalLabel`); a screen reader reads the same figures as a table named by `label` |
| `FigureTone`, `sharePercent` | The hue of a mark, by what it is for: `primary`, `accent`, `secondary` tell kinds apart, in that order and never `secondary` beside `primary` (with the built-in colours a person who does not see red and green apart cannot tell those two from each other); `neutral` is what is left over, `muted` what is missing; the four status tones are for a status only. `sharePercent(part, whole)` writes a share a person can trust: never `0%` for something that is there, never `100%` for less than all (`<1%`, `>99%`) |

| `erp-color-picker` | A colour `#rrggbb` (or none): a swatch that opens the browser's chooser, a hex field (half a code never leaves it) and twelve brand-safe presets; with `against` (another colour, usually the page) it says in words and with a drawing whether the pair reads ("4.8:1 passes AA" or fails), in a polite live region |
| `erp-slider` | A number on a step, within its ends: the native range, with arrows, Home, End, Page Up and Down (mirrored right to left), `aria-valuetext` from `valueText` or `labels`, and words under the track |
| `erp-image-upload` | A picture to send: a button and a drop zone that tell PNG, JPEG and WebP from the first bytes and check structure, weight and pixels at once, a preview with its name and size, announced changes. It sends nothing (the screen does); the server judges the bytes again, because the browser's check is only a quick message. `variant="tile"` is a small box for the picture of one record |
| `erp-file-upload` | A file to attach: a button and a drop zone, the name and size of what was chosen. Refuses at once what is empty, too large or not one of the endings in `accept`; it sends nothing, and the server reads the bytes. With `multiple` its value is a list of at most `maxFiles` files (or `null` when there are none, so `Validators.required` means at least one): they can be chosen or dropped together or one after another, each file is looked at by itself (the right ones are taken, the first that is not is told), the same file twice is taken once, what is more than the limit is told and left out, and each file has a button of its own ("Remove Quantities.xlsx") that takes it away |

Every component the plan names is built. `erp-button-group` has not been needed yet and a future module adds what it needs to the library first.

**Overlays are in the browser's top layer.** The CDK 22 draws every overlay, the modal included, as a native popover, so the `--erp-z-*` scale does not order them and a `z-index` cannot lift a toast above a modal. The toast list is a `popover="manual"` that is raised on each new toast, and again when a modal or a list opens after it (not for a tooltip), so a "Saved" toast is never
under the scrim of the modal that has just closed. Where there is no popover support `--erp-z-toast` is the fallback. Providing `OVERLAY_DEFAULT_CONFIG { usePopover: false }` app-wide would restore z-index ordering; the library works either way.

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

- **Size** is `auto` unless asked for. A field says what it weighs (the form controls do it themselves; markup can use `erpModalWeight="2"`), and the modal becomes `sm` (up to weight 4, one column), `md` (up to 8, two columns), `lg` (up to 16) or `xl`;
  a tab group or a table of lines says `erpModalMinSize="xl"`. `fullscreen` is only ever asked for (`size: 'fullscreen'`). The size is decided once, after the first render, and never changes, so a modal does not jump as a message appears.
  Columns follow the width of the modal's body (a container query named `erp-modal-body`), not the window.
- **One way to close.** The close button, Escape and Cancel call `requestClose()`: refused while `busy`; asks "Discard changes?" (Keep editing is the default) if `dirty`; otherwise closes. A click on the dimmed page closes a read-only view, never a form.
  `close(result)` closes without asking: it is for the code that has just saved.
- **Stacking.** Two record modals at most (a form, and one opened from it), and one question (`ConfirmService.ask`) over either. The one below is inert and dimmed; the one above does not blur again, so nothing shows through it either. Focus goes back to what had it. A question that is about several things names them as a list (`points`), not in one long sentence.
- **Focus.** The first field of a form, or what has `erpModalAutofocus`; in a read-only view the first thing in the footer. A question starts on its safe answer.
- **Phones.** Every modal is a full-screen sheet; a question is a sheet from the bottom.
- **The form modal** (`erp-form-modal`, Stage 4) is what a record form puts around its fields; see its row in the table above. It must be inside a modal, because it reads the modal's handle; a field that appears after the first render does not count towards the modal's size.
- **Records and the address** (Stage 5): a record opens from a list with `defineRecordModal`, and the address carries `?view=` and `?edit=`, so Back closes the modal (asking first) and a link opens the record: see "Records and lists" below.

### Records and lists (Stage 5)

A screen that manages records is a list component, one form component and one record definition ([`adr/0028`](adr/0028-records-open-in-the-modal-from-the-address.md)).

```ts
// the definition: how a record opens
export const companyModal = defineRecordModal<CompanyDetail, CompanyDetail>({
  component: CompanyForm,
  load: (id) => inject(CompaniesApi).get(id),                   // runs in an injection context
  header: (mode, company) => ({ title: mode === 'create' ? 'Add company' : 'Company', recordLabel: company?.code }),
  saveAndNew: true,
});

// in the list component
protected readonly records = injectRecordRouting(companyModal, { onSaved: () => this.list.reload() });
//   records.create()  records.view(id)  records.edit(id)      (view and edit only change the address; the modal follows it)

// in the form component
protected readonly context = injectRecordModal<CompanyDetail, CompanyDetail>();   // mode, id, record, requestEdit()
```

- **The record is loaded first**, so the form has it at its first render and the modal sizes itself from the fields; a record that cannot be had is a toast and no modal. A new record opens at once.
- **The address is the source of truth.** `?view=ID` and `?edit=ID` open the record over the list (cold start, bookmark, shared link). Opening adds one history entry and closing takes it away again; Back asks about unsaved work; a view that goes on to edit replaces its entry; other
  query parameters are left alone. A change of company or branch closes every modal and drops both parameters.
- **A list lives in the address too** (`injectListQuery`): page, size, sort, search and the list's filters, defaults left out. The page, the table, the paginator, the filter bar, the row actions and a record's read-only view are the shared components of the "data" group (their rows are in the table above).

```html
<erp-list-page heading="Companies" description="The companies you work for.">
  <erp-add-button erpListActions permission="administration.basic.companies.company.create" (action)="records.create()">Add company</erp-add-button>
  <erp-filter-bar erpListFilters searchLabel="Search companies" [search]="query.search()" (searchChange)="query.setSearch($event)"
                  [activeCount]="query.activeFilterCount()" (clear)="query.clearFilters()">
    <erp-select variant="chip" icon="filter" ariaLabel="Status" [options]="statuses" [value]="query.filters.status()" (valueChange)="query.setFilter('status', $event)" />
  </erp-filter-bar>
  <erp-data-table label="Companies" [rows]="items()" [rowKey]="byId" [loading]="loading()" [error]="error()" [sort]="query.sort()" (sortChange)="query.setSort($event)" (retry)="reload()">
    <erp-column id="code" header="Code" sortable primary><ng-template erpCell let-row>{{ row.code }}</ng-template></erp-column>
    <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
      <ng-template erpCell let-row><erp-row-actions [actions]="actionsOf(row)" [context]="row.name" (action)="run($event, row)" /></ng-template>
    </erp-column>
  </erp-data-table>
  <erp-paginator erpListFooter [page]="query.page()" [pageSize]="query.pageSize()" [total]="total()" (pageChange)="query.setPage($event)" (pageSizeChange)="query.setPageSize($event)" />
</erp-list-page>
```

In Administration the same wiring is done once, by `injectRecordList` (`features/administration/data/record-list.ts`): it holds the list query, loads the page, reloads after a change, runs a row's switch-on, switch-off, delete and restore with their questions and messages, and says which row was just saved.
- A person without the permission does not see the button or the row action, and the server refuses the call anyway; a record that is deleted offers only View and Restore.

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
- **What scrolls holds what is in it.** A part with `overflow: auto` is also `position: relative` (the page area, a window's body, a drawer's, a table's, the permission tree's). The words a control keeps for a screen reader are placed absolutely: unless
  the part that scrolls holds them, one far down a long form or in a column out of sight makes the page, or the window it is in, scroll too.
- **Accessibility is part of done.** Keyboard and focus behaviour use real elements and one focus ring; colour is never the only signal; every component has an axe test.

## Adding a component: definition of done

1. It is an `erp-*` component in `src/app/shared`, exported from `public-api.ts`. If it needs something the library lacks (an icon, a token), add that first. Use the CDK or Aria inside the component, never in its public API.
2. Its stylesheet reads tokens only. If it needs a knob (a radius, a padding), add a tier 3 token for it in `theme/tokens`; do not write a value into the component.
3. It uses the common vocabulary, `(action)` for activation, `UI_TEXT` for its own words, and `PERMISSION_CHECKER` if a user can be denied it.
4. It has an entry in the UI kit (`features/dev/ui-kit`) showing every variant and state, in the look of [`adr/0014`](adr/0014-neumorphic-glass-visual-identity.md): raised for what is pressed, inset for what is typed into, flat for what is read, and
   right at every effects level and both densities. Keep its stylesheet under the 4.5 kB component budget: the build warns above it (the button, with five variants, three sizes and every state, is the largest, at 4.1 kB).
5. It has a unit test and an axe check (`expectNoAxeViolations` from `src/testing/axe.ts`). jsdom cannot measure colour contrast; that is covered by the token audit and, for a new component, by a run of axe in the browser (below).
6. `npm run lint`, `npm run test:tools`, `npm test -- --watch=false` and `npm run build` are green.

### Adding an icon

Add the icon's name, as lucide.dev spells it, to `components/icon/icon-names.json` (keep it alphabetical) and run `node tools/generate-icons.mjs --write`. That reads the drawing from the icon package and writes `icon-data.ts`; `IconName` is derived from it, so the compiler then accepts the name
everywhere. `npm run test:tools` fails if `icon-data.ts` is out of date with the list.

The drawings are plain data (a few hundred bytes each), drawn by `erp-icon` itself. They are not imported from the package at run time: the package ships each icon as an Angular component of about 4 kB once compiled, so the seventy icons of Stage 4 would have been 285 kB of JavaScript on every page.
The package is a development dependency, read only by the generator.

## Checking a change in a real browser

Unit tests run in jsdom, which has no layout engine, so they cannot judge colour contrast or responsive layout. For anything visual:

1. `npm start`, open `/dev/ui-kit`, and look at it in light and dark, comfortable and compact, at each effects level, at desktop, tablet and phone widths. Open the modals: the sizes, Escape after typing, a modal over a modal.
2. Run axe with colour contrast in the page, for each theme, density and a few brand colours: copy `node_modules/axe-core/axe.min.js` into `public/` for the session, load it into the page, call `axe.run(document)`, and delete the file.
   Axe measures the middle of a colour transition, and a browser pane that is not painting frames lets a 120 ms transition lag far behind the clock, so add `*{transition:none !important}` to the page first (a style element) before switching
   theme or effects. The dev server reads `public/` when it starts: restart it after adding the file. Axe cannot resolve a text colour over the canvas gradient and reports it as "incomplete"; the token audit covers those.

## Development-only pages

`features/dev/` holds pages for people building the application, such as the UI kit. Production builds do not contain them: `angular.json` swaps `dev.routes.ts` for `dev.routes.production.ts` (no routes) and builds with
`tsconfig.app.production.json`, which leaves the folder out of the compilation, so the pages are neither shipped nor checked against production budgets. Development builds, the tests and lint still cover them.
