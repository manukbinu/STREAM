import { InjectionToken } from '@angular/core';

/**
 * The few words the library shows on its own (accessible names and short messages), as opposed to the words of the screens that
 * use it. They live in one place so that a second language is one provider away, not a hunt through templates.
 */
export interface UiText {
  /** What a screen reader says for a spinner. */
  readonly loading: string;
  /** The accessible name of an alert's close button. */
  readonly dismiss: string;
  /** Why a button is switched off when the user lacks the permission for it. */
  readonly noPermission: string;
  /** The accessible name of a modal's close button. */
  readonly close: string;
  /** The default label of the button that answers a confirmation question with yes. */
  readonly confirm: string;
  /** The default label of the button that answers it with no. */
  readonly cancel: string;
  /** The question asked when someone closes a form that has unsaved changes, and its two answers. */
  readonly discardTitle: string;
  readonly discardMessage: string;
  readonly discard: string;
  readonly keepEditing: string;

  // --- forms: the form controls and the form modal ---
  /** What a screen reader hears after the label of a required field. The visible mark is an asterisk and is hidden from it. */
  readonly required: string;
  readonly showPassword: string;
  readonly hidePassword: string;
  /** What a screen reader hears for the dash that stands in for an empty value in a read-only field. */
  readonly noValue: string;
  /** The word after the count of a text area that has a limit: "12 of 200 characters". */
  readonly characters: string;
  /** The form-level message when a save failed and the feature said nothing more specific (the form modal). */
  readonly saveFailed: string;

  // --- overlays: select, menu, popover, tooltip, toast ---
  /** The text a select shows when nothing is chosen. */
  readonly selectPlaceholder: string;
  readonly noOptions: string;
  readonly noMatches: string;
  /** The accessible name of the close button of a toast. */
  readonly dismissNotification: string;
  /** The accessible name of the region where toasts appear. */
  readonly notifications: string;
  /** The accessible name, and the placeholder, of the search box in the list of a searchable select. */
  readonly selectSearch: string;
  /** The accessible name of the button that empties a clearable select. */
  readonly selectClear: string;
  /** What a select says under itself when it is required and nothing is chosen. */
  readonly selectRequired: string;
  /** What a select says when its control is invalid for a reason it has no words for. */
  readonly selectInvalid: string;

  // --- display and navigation: breadcrumb, nav menu, empty states ---
  readonly breadcrumb: string;
  readonly mainMenu: string;
  /** The heading of the empty state on a placeholder page, and the sentence under it when the page does not bring its own. */
  readonly placeholderTitle: string;
  readonly placeholderDescription: string;
  /** What an error page says for each kind of error, until the page that shows it says something more specific. */
  readonly notFoundTitle: string;
  readonly notFoundDescription: string;
  readonly forbiddenTitle: string;
  readonly forbiddenDescription: string;
  readonly errorTitle: string;
  readonly errorDescription: string;
  readonly offlineTitle: string;
  readonly offlineDescription: string;
  /** The word before the number an error page shows for support: "Reference: 8f2a-91". */
  readonly referenceLabel: string;

  // --- records (Stage 5): opening a record in the modal ---
  /** Said when a record that was asked for by its address (or a link) no longer exists or may not be seen. */
  readonly recordNotFound: string;
  /** Said when a record could not be opened for any other reason and the server gave no words of its own. */
  readonly recordLoadFailed: string;

  // --- data (Stage 5): data table, paginator, filter bar, row actions, list page, description list ---
  // [data-text-begin] the owner of the data group adds its words between these markers.
  // Sentences with a `{name}` in them take their values from the component that says them (`fillText` in shared/data/format.ts), so a
  // language that puts the words in another order is a different sentence here, not different code.

  /** The data table: the button in the message shown when the list could not be loaded, and that message's heading. */
  readonly tableRetry: string;
  readonly tableLoadFailed: string;
  /** The heading of an empty table, until the screen that shows it says something more specific. */
  readonly tableEmptyTitle: string;
  /** Said once, politely, when a person sorts a table: "Sorted by Name, ascending". `{column}` is the name of the column. */
  readonly tableSortedAscending: string;
  readonly tableSortedDescending: string;

  /** The paginator: the name of its landmark, the page-size control, and the range it shows ("1–25 of 132"). */
  readonly paginatorLabel: string;
  readonly paginatorRowsPerPage: string;
  /** `{start}`, `{end}` and `{total}` are numbers, already written for the person's language. */
  readonly paginatorRange: string;
  /** What it says when everything fits one page, or there is nothing: just the count. `{total}` is the number. */
  readonly paginatorNoResults: string;
  readonly paginatorOneResult: string;
  readonly paginatorResults: string;
  readonly paginatorFirstPage: string;
  readonly paginatorPreviousPage: string;
  readonly paginatorNextPage: string;
  readonly paginatorLastPage: string;

  /** The filter bar: the name of its landmark, its search box, and the button that puts the filters back. `{count}` is a number. */
  readonly filterBarLabel: string;
  readonly filterBarSearch: string;
  readonly filterBarClearSearch: string;
  readonly filterBarClear: string;
  readonly filterBarActiveOne: string;
  readonly filterBarActive: string;

  /** The accessible name of the menu that holds the rest of a row's actions. */
  readonly rowActionsMore: string;
  // [data-text-end]

  // --- containers (Stage 5): multi-select, lookup, tabs, drawer ---
  // [containers-text-begin] the owner of this group adds its words between these markers.
  // A text with a `{name}` in it has that part filled in when it is shown (see `formatText`), so another language can put it where it belongs.
  /** The accessible name of the button on a chip that takes it away, in a multi-select: "Remove {label}". */
  readonly multiSelectRemove: string;
  /** What a multi-select says it holds when its chips are not shown (and to a screen reader): "{count} selected". */
  readonly multiSelectCount: string;
  /** The mark for the chips that did not fit: "+{count} more". */
  readonly multiSelectMore: string;
  /** A record that is only looked at and holds very many: the button that draws them all ("Show all {count}"), and the one that folds them again. */
  readonly multiSelectShowAll: string;
  readonly multiSelectShowFewer: string;
  /** The accessible name of the list of chips. */
  readonly multiSelectChips: string;
  /** The two buttons at the top of the list of a multi-select (input `showSelectAll`), and the name of the group they are in. */
  readonly multiSelectSelectAll: string;
  /** "Select all" in a multi-select that asks the server: nobody holds its whole list, so the button chooses the options that are shown, and says so. */
  readonly multiSelectSelectShown: string;
  readonly multiSelectClear: string;
  readonly multiSelectActions: string;
  /** What the list says when no more can be chosen: "Choose at most {count}." */
  readonly multiSelectMax: string;
  /**
   * A multi-select that asks the server (`search`): what its search box says before anything is typed, and what its list says when the person has typed and the server
   * found nothing. The rest it says with the lookup's words (busy, failed, "Try again", how many results).
   */
  readonly multiSelectSearchPlaceholder: string;
  readonly multiSelectSearchNothing: string;
  /** What a lookup shows while it is empty. */
  readonly lookupPlaceholder: string;
  /** What its list says before a search has been made, and when the search is asked to wait for more letters: "{count}" is how many. */
  readonly lookupIdle: string;
  readonly lookupMinChars: string;
  /** What its list says when the search found nothing, when it failed, and the row that tries it again. */
  readonly lookupNoResults: string;
  readonly lookupError: string;
  readonly lookupRetry: string;
  /** What a screen reader is told when the results arrive: "1 result available." and "{count} results available." */
  readonly lookupOneResult: string;
  readonly lookupResults: string;
  /** The names of the two buttons that scroll a row of tabs that is wider than its room. */
  readonly tabsScrollStart: string;
  readonly tabsScrollEnd: string;
  /** What a screen reader hears after the name of a tab that has something wrong in it. */
  readonly tabError: string;
  /** The accessible name of the button that closes a drawer. */
  readonly drawerClose: string;
  // [containers-text-end]

  // --- trees (Stage 6): the tree and the permission matrix ---
  // [tree-text-begin] the owner of this group adds its words between these markers.
  // A text with a `{name}` in it has that part filled in when it is shown (`fillText`), so another language can put it where it belongs.

  /** The tree: what it says when it has nothing in it. */
  readonly treeEmpty: string;

  /** The permission matrix: its default name, the heading of its first column, and the heading of the column that grants everything. */
  readonly permissionTreeLabel: string;
  readonly permissionTreeWhere: string;
  readonly permissionTreeAllActions: string;
  /** Its toolbar: the name of the search box and of its landmark (`{name}` is the matrix's own, so that two matrices on a page are told apart), what it asks for, and the two buttons that open and close every row. */
  readonly permissionTreeFilter: string;
  readonly permissionTreeFilterPlaceholder: string;
  readonly permissionTreeExpandAll: string;
  readonly permissionTreeCollapseAll: string;
  /** What it says when the filter finds nothing (`{filter}` is what was typed), and when the catalog has nothing in it. */
  readonly permissionTreeNoMatches: string;
  readonly permissionTreeEmpty: string;
  /** How many permissions the grants cover, read out as they change: "1 permission granted", "{count} permissions granted". */
  readonly permissionTreeGrantedOne: string;
  readonly permissionTreeGranted: string;
  /** The same count for what a person may do, in the effective view. */
  readonly permissionTreeAllowedOne: string;
  readonly permissionTreeAllowed: string;
  /** What a row says of its actions: "3 of 8", and the same in words for a screen reader. */
  readonly permissionTreeRowCount: string;
  readonly permissionTreeRowCountLabel: string;
  /** The name of a box: "Edit on Company", and for a row that has others under it. */
  readonly permissionTreeCell: string;
  readonly permissionTreeCellGroup: string;
  /** What a box says when something above it already covers it: "from Administration" and "from All actions on this row". */
  readonly permissionTreeCoveredBy: string;
  readonly permissionTreeCoveredByAll: string;
  /** For a screen reader: a cell with nothing in it, and a row that is switched off. */
  readonly permissionTreeNotAvailable: string;
  readonly permissionTreeSwitchedOff: string;
  /** The effective view: what a cell says, and where it comes from. `{via}` is what the server named: the roles, or the node a rule is on and its reason. */
  readonly permissionTreeYes: string;
  readonly permissionTreeTakenAway: string;
  readonly permissionTreeNotGiven: string;
  readonly permissionTreeFromRole: string;
  readonly permissionTreeFromRoles: string;
  readonly permissionTreeGivenDirectly: string;
  readonly permissionTreeGivenDirectlyWhy: string;
  readonly permissionTreeTakenAwayDirectly: string;
  readonly permissionTreeTakenAwayDirectlyWhy: string;
  readonly permissionTreeNobodyGives: string;
  /** The key under the toolbar: what each mark means. */
  readonly permissionTreeKey: string;
  readonly permissionTreeKeyGranted: string;
  readonly permissionTreeKeyCovered: string;
  readonly permissionTreeKeyOff: string;
  readonly permissionTreeKeyRole: string;
  readonly permissionTreeKeyDirect: string;
  readonly permissionTreeKeyDenied: string;
  readonly permissionTreeKeyNone: string;
  // [tree-text-end]

  // --- activity (Stage 7): the date range picker, the diff viewer, the timeline, the keyset paginator ---
  // [activity-text-begin] the owner of this group adds its words between these markers.
  // A text with a `{name}` in it has that part filled in when it is shown (`fillText`), so another language can put it where it belongs.

  /** The date range picker: its default name, the two ends, the name of the row of quick choices and what each of them is. */
  readonly dateRangeLabel: string;
  readonly dateRangeFrom: string;
  readonly dateRangeTo: string;
  readonly dateRangePresets: string;
  readonly dateRangeToday: string;
  readonly dateRangeLast7Days: string;
  readonly dateRangeLast30Days: string;
  readonly dateRangeThisMonth: string;
  readonly dateRangeClear: string;
  /** What a read-only range says when only one end is set: "From 1 Jan 2026", "Until 31 Dec 2026". `{date}` is the day, already written. */
  readonly dateRangeFromOnly: string;
  readonly dateRangeUntilOnly: string;

  /** The diff viewer: its default name, the headings of its columns, and what became of a property. */
  readonly diffLabel: string;
  readonly diffProperty: string;
  readonly diffBefore: string;
  readonly diffAfter: string;
  readonly diffAdded: string;
  readonly diffRemoved: string;
  readonly diffChanged: string;
  readonly diffUnchanged: string;
  /** What a value that is nothing is called: nothing at all, an empty text, an empty list, an empty object. And yes and no. */
  readonly diffEmpty: string;
  readonly diffEmptyText: string;
  readonly diffEmptyList: string;
  readonly diffEmptyObject: string;
  readonly diffYes: string;
  readonly diffNo: string;
  /** One place in a list: "Item 3". `{n}` is its number, from 1. */
  readonly diffItem: string;
  /** What a screen reader hears where a property was not there (before it was added, after it was removed). */
  readonly diffNotThere: string;
  readonly diffNoValues: string;
  readonly diffNothingChanged: string;
  /** How many properties are left out because there are too many: "Not shown: 12 more." */
  readonly diffOmitted: string;
  /** The buttons that show the rest of a long value, and less of it again; `{name}` is the property. */
  readonly diffShowMore: string;
  readonly diffShowLess: string;
  readonly diffShowMoreOf: string;
  readonly diffShowLessOf: string;
  /** What kind of value a property had and has, when that is what changed: "5 · number" and "5 · text". */
  readonly diffTypeText: string;
  readonly diffTypeNumber: string;
  readonly diffTypeYesNo: string;
  readonly diffTypeList: string;
  readonly diffTypeObject: string;

  /** The timeline: the words over a day, and what it says when it is empty and when it could not be loaded. */
  readonly timelineToday: string;
  readonly timelineYesterday: string;
  readonly timelineEmptyTitle: string;
  readonly timelineLoadFailed: string;

  /** The keyset paginator, for a list that has no pages but a way to the older and to the newer: its buttons. */
  readonly keysetNewer: string;
  readonly keysetOlder: string;
  readonly keysetNewest: string;
  // [activity-text-end]

  // --- personalization (Stage 8): the colour picker, the slider and the image upload ---
  // [personalization-text-begin] the owner of this group adds its words between these markers.
  // A text with a `{name}` in it has that part filled in when it is shown (`fillText`), so another language can put it where it belongs.

  /** The colour picker: what it is called when its screen gives it no name, and the names of its parts. `{name}` is the picker's own. */
  readonly colorPickerName: string;
  /** The swatch, which opens the browser's own colour chooser, and the field of the hex code, and the row of preset colours. */
  readonly colorPickerSwatch: string;
  readonly colorPickerHex: string;
  readonly colorPickerPresets: string;
  /** The button that puts the colour back to the built-in one (a colour picker that may be left empty). */
  readonly colorPickerClear: string;
  /** What the hex field says when it is empty and a colour is not needed. */
  readonly colorPickerEmpty: string;
  /** How a colour reads on what it is measured against: "4.8:1 passes AA", "2.1:1 fails AA", and the same with what it was measured against named. `{ratio}` is cut, never rounded up. */
  readonly colorPickerPasses: string;
  readonly colorPickerFails: string;
  readonly colorPickerPassesAgainst: string;
  readonly colorPickerFailsAgainst: string;

  /** The image upload: its buttons, the words in its drop zone, the line that says what it accepts, and its states. */
  readonly imageUploadChoose: string;
  readonly imageUploadReplace: string;
  readonly imageUploadRemove: string;
  readonly imageUploadDrop: string;
  readonly imageUploadDropping: string;
  /** What it accepts: the formats, the most it weighs, and (when it says so) the most it measures. `{size}` and `{width}` and `{height}` are already written. */
  readonly imageUploadAccepts: string;
  readonly imageUploadAcceptsPixels: string;
  /** What a picture is called for a screen reader: the one chosen ("Preview of {name}"), and the one that is already there. */
  readonly imageUploadPreview: string;
  readonly imageUploadCurrent: string;
  /** Said when the control is waiting for the server, and once, politely, when an image is taken and when it is taken away. */
  readonly imageUploadBusy: string;
  readonly imageUploadAdded: string;
  readonly imageUploadRemoved: string;
  /** Why an image is not taken (the server has the last word; this is only to say it at once): not a PNG, JPEG or WebP, too heavy, too large, empty, or unreadable. */
  readonly imageUploadWrongType: string;
  readonly imageUploadTooHeavy: string;
  readonly imageUploadTooLarge: string;
  readonly imageUploadEmpty: string;
  readonly imageUploadUnreadable: string;
  /** Said when more than one file was dropped. */
  readonly imageUploadOnlyOne: string;
  // [personalization-text-end]

  // --- the file upload ---
  readonly fileUploadChoose: string;
  readonly fileUploadReplace: string;
  readonly fileUploadRemove: string;
  /** What to do and what the control takes, while it has no file: "Drop a file here, up to {size}." */
  readonly fileUploadAccepts: string;
  /** Said to a screen reader when a file is taken: "{name} chosen." */
  readonly fileUploadAdded: string;
  readonly fileUploadRemoved: string;
  /** Why a file was not taken. `{name}`, and `{max}` for its weight. */
  readonly fileUploadWrongType: string;
  readonly fileUploadTooHeavy: string;
  readonly fileUploadEmpty: string;
  /** The upload that takes several files (`multiple`): what it says before there are any ("{count}" files at most, "{size}" each), what its buttons say, the name of the button that takes one away, and why one more was not taken. */
  readonly fileUploadAcceptsMany: string;
  readonly fileUploadChooseMany: string;
  readonly fileUploadAddAnother: string;
  readonly fileUploadRemoveNamed: string;
  readonly fileUploadTooMany: string;

  // --- the inbox bell ---
  /** The name of the bell, and of the panel it opens; and the name the bell has while something is unread: "Notifications, 3 unread". */
  readonly inboxBell: string;
  readonly inboxBellUnread: string;
  readonly inboxMarkAllRead: string;
  /** What the panel says when there is nothing in it, the word beside what has not been read, and the button that asks again after a failure. */
  readonly inboxEmpty: string;
  readonly inboxUnread: string;
  readonly inboxRetry: string;
  /** How long ago something was told: "Just now", "5 min ago", "3 h ago", "Yesterday"; older than that is a date. */
  readonly inboxJustNow: string;
  readonly inboxMinutesAgo: string;
  readonly inboxHoursAgo: string;
  readonly inboxYesterday: string;

  // --- the print and export menu ---
  /** What the menu is called, and what it says while it works: "Print or export", "Working…". `{subject}` is what is printed ("items"). */
  readonly exportMenu: string;
  readonly exportMenuNamed: string;
  readonly exportWorking: string;
  /** The three things it offers. */
  readonly exportPrint: string;
  readonly exportPdf: string;
  readonly exportExcel: string;
  /** Said when a file was saved ("Saved as Items.xlsx."), when the browser would not open a tab and the PDF was saved instead, and when nothing could be made. */
  readonly exportSaved: string;
  readonly exportBlocked: string;
  readonly exportFailed: string;

  // --- the carousel ---
  /** What a slide is called, with its place: "2 of 3: HR". */
  readonly carouselSlide: string;
  /** The name of the group of bars that choose a slide. */
  readonly carouselSlides: string;
  /** The button that stops the slides turning, and what it says once they have stopped. */
  readonly carouselPause: string;
  readonly carouselPlay: string;
}

export const DEFAULT_UI_TEXT: UiText = {
  loading: 'Loading',
  dismiss: 'Dismiss',
  noPermission: 'You do not have permission to do this.',
  close: 'Close',
  confirm: 'Confirm',
  cancel: 'Cancel',
  discardTitle: 'Discard changes?',
  discardMessage: 'You have changes that are not saved. If you close now, they are lost.',
  discard: 'Discard',
  keepEditing: 'Keep editing',

  required: 'required',
  showPassword: 'Show password',
  hidePassword: 'Hide password',
  noValue: 'Not set',
  characters: 'characters',
  saveFailed: 'The changes could not be saved. Try again in a moment.',

  selectPlaceholder: 'Select',
  noOptions: 'No options',
  noMatches: 'No matches',
  dismissNotification: 'Dismiss notification',
  notifications: 'Notifications',
  selectSearch: 'Search',
  selectClear: 'Clear selection',
  selectRequired: 'This field is required.',
  selectInvalid: 'This value is not valid.',

  breadcrumb: 'Breadcrumb',
  mainMenu: 'Main menu',
  placeholderTitle: 'Not built yet',
  placeholderDescription: 'This area is not built yet. It arrives in a later stage.',
  notFoundTitle: 'Page not found',
  notFoundDescription: 'The page you asked for does not exist or has moved.',
  forbiddenTitle: 'Not allowed',
  forbiddenDescription: 'You do not have permission to open this page.',
  errorTitle: 'Something went wrong',
  errorDescription: 'This page could not be shown. Try again in a moment.',
  offlineTitle: 'You are offline',
  offlineDescription: 'Check your connection. This page works again as soon as you are back online.',
  referenceLabel: 'Reference',

  recordNotFound: 'That record no longer exists, or you may not open it.',
  recordLoadFailed: 'That record could not be opened. Try again in a moment.',

  // [data-defaults-begin]
  tableRetry: 'Retry',
  tableLoadFailed: 'This list could not be loaded',
  tableEmptyTitle: 'Nothing to show',
  tableSortedAscending: 'Sorted by {column}, ascending',
  tableSortedDescending: 'Sorted by {column}, descending',

  paginatorLabel: 'Pagination',
  paginatorRowsPerPage: 'Rows per page',
  paginatorRange: '{start}–{end} of {total}',
  paginatorNoResults: 'No results',
  paginatorOneResult: '1 result',
  paginatorResults: '{total} results',
  paginatorFirstPage: 'First page',
  paginatorPreviousPage: 'Previous page',
  paginatorNextPage: 'Next page',
  paginatorLastPage: 'Last page',

  filterBarLabel: 'Filters',
  filterBarSearch: 'Search',
  filterBarClearSearch: 'Clear search',
  filterBarClear: 'Clear filters',
  filterBarActiveOne: '1 filter active',
  filterBarActive: '{count} filters active',

  rowActionsMore: 'More actions',
  // [data-defaults-end]

  // [containers-defaults-begin]
  multiSelectRemove: 'Remove {label}',
  multiSelectCount: '{count} selected',
  multiSelectMore: '+{count} more',
  multiSelectShowAll: 'Show all {count}',
  multiSelectShowFewer: 'Show fewer',
  multiSelectChips: 'Selected',
  multiSelectSelectAll: 'Select all',
  multiSelectSelectShown: 'Select all shown',
  multiSelectClear: 'Clear',
  multiSelectActions: 'Selection',
  multiSelectMax: 'Choose at most {count}.',
  multiSelectSearchPlaceholder: 'Type to search',
  multiSelectSearchNothing: 'Nothing found for what you typed.',
  lookupPlaceholder: 'Search',
  lookupIdle: 'Type to search.',
  lookupMinChars: 'Type at least {count} characters to search.',
  lookupNoResults: 'No results.',
  lookupError: 'The search failed.',
  lookupRetry: 'Try again',
  lookupOneResult: '1 result available.',
  lookupResults: '{count} results available.',
  tabsScrollStart: 'Show earlier tabs',
  tabsScrollEnd: 'Show later tabs',
  tabError: 'has errors',
  drawerClose: 'Close drawer',
  // [containers-defaults-end]

  // [tree-defaults-begin]
  treeEmpty: 'Nothing to show',

  permissionTreeLabel: 'Permissions',
  permissionTreeWhere: 'Where',
  permissionTreeAllActions: 'All actions',
  permissionTreeFilter: 'Filter {name}',
  permissionTreeFilterPlaceholder: 'Find a menu or a page',
  permissionTreeExpandAll: 'Expand all',
  permissionTreeCollapseAll: 'Collapse all',
  permissionTreeNoMatches: 'Nothing is called “{filter}”.',
  permissionTreeEmpty: 'There are no permissions to show yet.',
  permissionTreeGrantedOne: '1 permission granted',
  permissionTreeGranted: '{count} permissions granted',
  permissionTreeAllowedOne: '1 permission allowed',
  permissionTreeAllowed: '{count} permissions allowed',
  permissionTreeRowCount: '{granted} of {total}',
  permissionTreeRowCountLabel: '{granted} of {total} actions',
  permissionTreeCell: '{action} on {node}',
  permissionTreeCellGroup: '{action} on {node} and everything under it',
  permissionTreeCoveredBy: 'from {source}',
  permissionTreeCoveredByAll: 'from All actions on this row',
  permissionTreeNotAvailable: 'Not available',
  permissionTreeSwitchedOff: 'Switched off',
  permissionTreeYes: 'Allowed',
  permissionTreeTakenAway: 'Taken away',
  permissionTreeNotGiven: 'Not given',
  permissionTreeFromRole: 'From role {via}',
  permissionTreeFromRoles: 'From roles {via}',
  permissionTreeGivenDirectly: 'Given directly',
  permissionTreeGivenDirectlyWhy: 'Given directly on {via}',
  permissionTreeTakenAwayDirectly: 'Taken away directly',
  permissionTreeTakenAwayDirectlyWhy: 'Taken away directly on {via}',
  permissionTreeNobodyGives: 'No role or rule gives it',
  permissionTreeKey: 'Key',
  permissionTreeKeyGranted: 'Granted on this row',
  permissionTreeKeyCovered: 'Covered by a grant above',
  permissionTreeKeyOff: 'Not granted',
  permissionTreeKeyRole: 'Allowed by a role',
  permissionTreeKeyDirect: 'Given directly',
  permissionTreeKeyDenied: 'Taken away directly',
  permissionTreeKeyNone: 'Not given',
  // [tree-defaults-end]

  // [activity-defaults-begin]
  dateRangeLabel: 'Date range',
  dateRangeFrom: 'From',
  dateRangeTo: 'To',
  dateRangePresets: 'Quick choices',
  dateRangeToday: 'Today',
  dateRangeLast7Days: 'Last 7 days',
  dateRangeLast30Days: 'Last 30 days',
  dateRangeThisMonth: 'This month',
  dateRangeClear: 'Clear',
  dateRangeFromOnly: 'From {date}',
  dateRangeUntilOnly: 'Until {date}',

  diffLabel: 'Changes',
  diffProperty: 'Property',
  diffBefore: 'Before',
  diffAfter: 'After',
  diffAdded: 'Added',
  diffRemoved: 'Removed',
  diffChanged: 'Changed',
  diffUnchanged: 'Unchanged',
  diffEmpty: 'empty',
  diffEmptyText: 'empty text',
  diffEmptyList: 'empty list',
  diffEmptyObject: 'empty object',
  diffYes: 'Yes',
  diffNo: 'No',
  diffItem: 'Item {n}',
  diffNotThere: 'Not there',
  diffNoValues: 'No values were recorded.',
  diffNothingChanged: 'Nothing changed.',
  diffOmitted: 'Not shown: {count} more.',
  diffShowMore: 'Show more',
  diffShowLess: 'Show less',
  diffShowMoreOf: 'Show more of {name}',
  diffShowLessOf: 'Show less of {name}',
  diffTypeText: 'text',
  diffTypeNumber: 'number',
  diffTypeYesNo: 'yes or no',
  diffTypeList: 'list',
  diffTypeObject: 'object',

  timelineToday: 'Today',
  timelineYesterday: 'Yesterday',
  timelineEmptyTitle: 'Nothing here yet',
  timelineLoadFailed: 'This could not be loaded',

  keysetNewer: 'Newer',
  keysetOlder: 'Older',
  keysetNewest: 'Newest',
  // [activity-defaults-end]

  // [personalization-defaults-begin]
  colorPickerName: 'Colour',
  colorPickerSwatch: 'Choose {name} with the colour chooser',
  colorPickerHex: '{name} as a hex code',
  colorPickerPresets: 'Preset colours for {name}',
  colorPickerClear: 'Use the built-in colour',
  colorPickerEmpty: 'Built-in colour',
  colorPickerPasses: '{ratio}:1 passes AA',
  colorPickerFails: '{ratio}:1 fails AA',
  colorPickerPassesAgainst: '{ratio}:1 against {name} passes AA',
  colorPickerFailsAgainst: '{ratio}:1 against {name} fails AA',

  imageUploadChoose: 'Choose an image',
  imageUploadReplace: 'Replace',
  imageUploadRemove: 'Remove',
  imageUploadDrop: 'or drop an image here',
  imageUploadDropping: 'Drop the image to use it',
  imageUploadAccepts: 'PNG, JPEG or WebP, up to {size}.',
  imageUploadAcceptsPixels: 'PNG, JPEG or WebP, up to {size} and {width} × {height} pixels.',
  imageUploadPreview: 'Preview of {name}',
  imageUploadCurrent: 'The image in use',
  imageUploadBusy: 'Sending the image',
  imageUploadAdded: 'Image added: {name}, {size}.',
  imageUploadRemoved: 'Image removed.',
  imageUploadWrongType: '{name} is not a PNG, JPEG or WebP image.',
  imageUploadTooHeavy: '{name} is {size}; the most is {max}.',
  imageUploadTooLarge: '{name} is {width} × {height} pixels; the most is {maxWidth} × {maxHeight}.',
  imageUploadEmpty: '{name} is empty.',
  imageUploadUnreadable: '{name} could not be read as an image.',
  imageUploadOnlyOne: 'Only one image can be used, so the first was taken.',
  // [personalization-defaults-end]

  fileUploadChoose: 'Choose a file',
  fileUploadReplace: 'Replace',
  fileUploadRemove: 'Remove',
  fileUploadAccepts: 'Drop a file here, up to {size}.',
  fileUploadAdded: '{name} chosen.',
  fileUploadRemoved: 'The file was removed.',
  fileUploadWrongType: '{name} is not a kind of file that can be attached.',
  fileUploadTooHeavy: '{name} is larger than {max}.',
  fileUploadEmpty: '{name} is empty.',
  fileUploadAcceptsMany: 'Drop up to {count} files here, up to {size} each.',
  fileUploadChooseMany: 'Choose files',
  fileUploadAddAnother: 'Add another file',
  fileUploadRemoveNamed: 'Remove {name}',
  fileUploadTooMany: 'Only {max} files can be added.',

  inboxBell: 'Notifications',
  inboxBellUnread: 'Notifications, {count} unread',
  inboxMarkAllRead: 'Mark all as read',
  inboxEmpty: 'You are all caught up.',
  inboxUnread: 'Unread',
  inboxRetry: 'Try again',
  inboxJustNow: 'Just now',
  inboxMinutesAgo: '{count} min ago',
  inboxHoursAgo: '{count} h ago',
  inboxYesterday: 'Yesterday',

  exportMenu: 'Print or export',
  exportMenuNamed: 'Print or export {subject}',
  exportWorking: 'Working…',
  exportPrint: 'Print',
  exportPdf: 'Download PDF',
  exportExcel: 'Download Excel',
  exportSaved: 'Saved as {name}.',
  exportBlocked: 'Your browser did not open a new tab, so the PDF was saved instead. Allow pop-ups from this site to print from here.',
  exportFailed: 'That could not be made. Try again in a moment.',

  carouselSlide: '{index} of {count}: {name}',
  carouselSlides: 'Choose a slide',
  carouselPause: 'Pause the slides',
  carouselPlay: 'Play the slides',
};

export const UI_TEXT = new InjectionToken<UiText>('UI_TEXT', { factory: () => DEFAULT_UI_TEXT });
