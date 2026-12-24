// The public surface of the shared library's "data" group: the data table, paginator, filter bar, row actions, list page and
// description list, with the list query state that keeps a list's page, sort, search and filters in the address. shared/public-api.ts
// re-exports this file as '@erp/ui'. The group's owner adds one export line per component.

export { DataTable, type RowTone } from './table/data-table';
export {
  DataCell,
  DataColumn,
  DataFooterCell,
  type CellContext,
  type ColumnAlign,
  type ColumnBreakpoint,
  type ColumnWidth,
  type FooterCellContext,
} from './table/column';
export { Paginator } from './paginator/paginator';
export { FilterBar } from './filter-bar/filter-bar';
export { RowActions, type RowAction } from './row-actions/row-actions';
export { ListPage } from './list-page/list-page';
export { DescriptionList, type DescriptionColumns } from './description-list/description-list';
export { DescriptionItem } from './description-list/description-item';

export {
  DEFAULT_PAGE_SIZES,
  ListQuery,
  injectListQuery,
  type ListParams,
  type ListQueryConfig,
  type ListQueryFilter,
} from './list-query';
export { LAST_DELETED_FIRST, NEWEST_FIRST, formatSort, nextSort, parseSort, sameSort, type SortDirection, type SortState } from './sort';

// Stage 7: the state of a list that has no pages (a cursor, not a page number), and moments in time (the other half of `forms/date-picker/dates.ts`).
export { KEYSET_PAGE_SIZES, KeysetQuery, injectKeysetQuery, type KeysetCursor, type KeysetParams, type KeysetQueryConfig, type KeysetQueryFilter, type KeysetQueryList } from './keyset-query';
export { dayEnd, dayStart, formatInstant, formatInstantUtc, isInstantText, localDay, localTime, toInstant, type InstantFormat } from './instants';
