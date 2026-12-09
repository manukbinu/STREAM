# 0015. Records are created, edited and viewed in the shared modal

Status: Accepted (2026-12-09). Core built as an addendum to Stage 2 (see "As built"); form modal in Stage 4; first used by Administration in Stage 5. Supersedes the page-based create and edit screens of the plan (§7.3, Stage 5).

## Context

The client requires that creating a record never navigates away: Add New opens a popup over the list, the popup sizes itself to the form, and the list refreshes when it closes. Edit and View use the same mechanism.
This must hold for Administration, Procurement and every future module without each one redesigning it. The plan had `erp-form-page` and `erp-detail-page` and scheduled a generic dialog for Stage 4.

## Decision

**One modal system in the shared library** (`src/app/shared/modal`, built on the CDK dialog, which never appears in the public API).

- `ModalService.open(component, config)` loads the feature's component into the shell and returns a `ModalRef`.
- The config carries `mode` (`create`, `edit`, `view`), `size`, title, description, record label, status and data.
- The shell (`erp-modal`) owns presentation: glass panel, header with title and close, scrolling body, sticky footer, focus trap, focus return, scroll lock, animation.
- A feature supplies only its form component and a definition. It never builds a dialog, and a native `<dialog>` outside the library fails lint.

**No record form routes.** A feature route ending in `new`, `create`, `add` or `edit` fails lint. A record that is too complex for a window (a purchase order with lines) opens in the `fullscreen` modal; it is still not a page.

**Sizing.** `size` is `auto` unless a form says otherwise. Fields register a weight with the modal as they render (a plain input 1; a textarea, upload or other tall control 2). The size is resolved before the first
paint and then never changes: up to 4 is `sm` (one column), 5 to 8 `md` (two columns), 9 to 16 `lg`, more or any tab group or line grid `xl`. `fullscreen` is only ever explicit. Width and height are capped by the
viewport; on a phone every modal is a full-screen sheet. The number of columns follows the modal's real width through a container query.

**Closing is one path.** Escape, the close button and Cancel all call `requestClose()` (the browser's Back button joins them in Stage 5, with the deep links): ignored while saving; if the form is dirty the user is asked "Discard changes?" with *Keep editing* as the default;
otherwise it closes. A click on the backdrop never closes a form.

**Saving.** One submit at a time. On success: a toast, the modal closes, the list reloads and the affected row is highlighted. *Save and New* (create mode, when the definition allows it) keeps the modal open, resets
the form and may keep named fields. On failure: field messages, focus on the first invalid field, server errors mapped to their fields.

**Deep links.** View and Edit are addressable: the list route's query parameters (`?view=<id>`, `?edit=<id>`) open the modal over the list, so a notification, the activity log or a refresh can reach a record.
Create is never in the URL.

**Modals stack two deep at most:** a confirm, or a nested create from a lookup, over a form.

## Consequences

`erp-form-page` and `erp-detail-page` are dropped from the plan; `erp-list-page` owns Add New, row actions and the refresh. Every module gets the same interaction for free and cannot drift, because the only way to
show a record form is the shared modal. A modal has less room than a page, which is what the `xl` and `fullscreen` sizes, sections and tabs are for. Field weights are a heuristic: a form that sizes badly sets `size`.

## As built

- **Public contract.** `ModalService.open(component, config)` returns a `ModalRef`, an abstract class that is also the injection token (`injectModal()`), so nothing of the CDK shows through. `ConfirmService.ask()` is the yes or no question, over any modal.
  The shell (`erp-modal`) is internal and draws its own dimmed page, so no global stylesheet is needed; the content is created inside its body with the opener's injector. The footer is registered by the content with `<ng-template erpModalFooter>`.
- **Sizing** is a registry per modal (`ModalSizing`): fields register a weight, and the size is frozen after the first render. Thresholds are exported (`MODAL_SIZE_LIMITS`: 4, 8, 16). Plain markup can declare weight and a minimum size
  (`erpModalWeight`, `erpModalMinSize`).
- **Stacking** is two record modals plus one question (a question over a nested form still has to be askable); more throws.
- **`closed`** emits once, with what `close()` was given, and a listener that arrives after the modal has gone still hears it (an `AsyncSubject`), so `await lastValueFrom(ref.closed)` is safe whenever it is written.
- **Focus** goes back to the modal below when one closes, by the service after the page has rendered: the modal below is inert until then, and a browser will not focus inside an inert subtree, which the CDK's own restore ran into.
  The unit tests could not show it (jsdom has no `inert`); a test now models it.
- **Leaving** waits for the shell's own exit animations only, and no longer than 600 ms. Waiting for every animation in the modal kept a modal open for ever when it held a skeleton or a spinner. Found in the browser; both cases are tested.
- **Not built, though decided:** the Back button is not intercepted. The CDK closes a modal on navigation, without the question, so Back from an unsaved *create* loses it. It is done in Stage 5 with `?view=` and `?edit=`, because Create (never in
  the URL) and View/Edit (in it) have to be designed together. `defineRecordModal` and `erp-list-page` are Stage 5; `erp-form-modal` and the form controls were built in Stage 4 (below).
- **Checked in a browser** with the UI kit: every size, Escape after typing, Keep editing and Discard, Save busy and refused to close, Save and New, View then Edit, a modal over a modal, both questions, dark, every effects level, compact,
  and a phone.
- **Stage 4: the form modal and the controls.** `erp-form-modal` goes inside the feature's form component and does the rest: dirty and busy are told to the modal, Save validates (`markAllAsTouched`, first invalid field focused) and calls `save(value)`, whose answer (`{ ok: true, value? }` or `{ ok: false, message?, fieldErrors? }`;
  the library never sees an application error type) becomes a toast, the field messages beside their fields and an alert for what no field could take. Success closes with the saved value, or, for Save and New, resets the form (keeping the fields the feature names) and refocuses. The footer is Cancel, Save and New, Save (one filled action); in a view-mode modal it is Close, and Edit
  when the feature allows it. Plain Enter submits from a single-line field and is a new line in a textarea; Ctrl or Cmd+Enter saves from anywhere. Every control registers its weight with the modal, so `auto` size works; in a view-mode modal every control renders as a flat value without being disabled. The controls share one base (`ErpControl`), which makes
  touched, invalid and the form's submission signals so a zoneless view refreshes, and a validation message registry that a feature can extend. See [`ui-library.md`](../ui-library.md).
