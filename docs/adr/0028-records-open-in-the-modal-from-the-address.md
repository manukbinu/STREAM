# 0028. Records open in the modal from the address: one definition per record, a loaded record before the form, and a list that lives in the address

Status: Accepted (2026-12-09). Built in Stage 5. Refines [0015](0015-modal-first-record-forms.md).

## Context

0015 decided that every create, edit and view of a record is the shared modal over the list, never a page, and that a feature writes only the form. The first four lists (companies, branches, users, roles) need the rest: how a record is opened by its id, how a link such as
`/administration/companies?view=5` opens the same record, how a view becomes an edit, and what the Back button does. They also need a list whose page, sort, search and filters survive a reload and can be sent to someone.

## Decision

- **One definition per record** (`defineRecordModal`): the form component, how to load a record by id (it runs in an injection context, so it injects the feature's API service), and the header for a mode and a record (title, the code as `recordLabel`, a status such as "Inactive"). Nothing else about opening
  it is written by a feature. The form reads `injectRecordModal()` (mode, id, the loaded record, and `requestEdit()` for the Edit button of a view).
- **The record is loaded before the form appears.** A view or an edit asks for the record first and opens the modal with it, because the modal sizes itself once, from the fields of the first render (0015); a form that filled in later would be sized from nothing. If the record cannot be had, a toast says
  why (it no longer exists, or you may not open it, or the server's own words) and no modal opens. A new record opens at once.
- **A view that is edited is the same modal's job, not a second one.** Pressing Edit closes the view asking for an edit and the record opens again for editing, loaded again so that the form holds what the server holds now.
- **The address is the source of truth** (`RecordRouting`, bound by a list screen with `injectRecordRouting`). `?view=ID` and `?edit=ID` open the record over the list, from a cold start, a bookmark or a shared link; `view(id)` and `edit(id)` only change the address and the modal follows. Opening adds one
  history entry, so Back closes the modal (asking first if there is unsaved work, and staying if the person says so); closing any other way takes that entry away, so the history does not fill up with the same list; a view that goes on to edit replaces its entry. Adding a record has no address.
  Other query parameters are left alone. When the company or branch changes, the shell closes every modal and drops both parameters.
- **A list lives in the address too** (`injectListQuery`): page, page size, sort, search and the list's own filters, all as query parameters with the defaults left out; unknown values fall back to the defaults. A filter, the search or the page size resets the page to 1. The API gets the same names.
- **The table, the paginator, the filter bar, the row actions and the list page are shared components** (`erp-data-table`, `erp-paginator`, `erp-filter-bar`, `erp-row-actions`, `erp-list-page`), and a record's read-only view and its tabs are `erp-description-list` and `erp-tabs`: a screen composes them and writes no
  markup of its own for them.

## Consequences

A record screen is a list component, one form component and one `defineRecordModal`; opening, linking, history, errors and refreshing the list after a save are done once. The price is a short wait between pressing View and the modal appearing while the record is fetched. A record whose form needs data of its own
beyond the record (the roles of a person, say) loads it inside a tab, whose size is fixed up front.
