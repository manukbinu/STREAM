// What every list-and-record screen is built from, imported as '@erp/core/records'. It is an entry of its own, apart from '@erp/core',
// because it uses the component library: start-up code imports '@erp/core', and must not bring the library into the first load (docs/adr/0025).

export { compactBankNumber, groupedIban, iban, isIban, isSwiftCode, swiftCode } from './bank-validators';
export { injectEmptyText } from './empty-text';
export { MAX_OTHER_NAMES, MAX_OTHER_NAME_LENGTH, OTHER_NAMES_MESSAGES, namesFromText, otherNames, textFromNames } from './other-names';
export { toHttpParams, type ListParams, type PagedResult } from './paged-result';
export { RecordList, injectRecordList, type RecordListApi, type RecordListOptions, type RecordListQuery, type RowCommand } from './record-list';
export { RecordsApi } from './records-api';
export { rowActionsFor, type RowActionOptions, type RowPermissions } from './row-actions';
export { saveRecord, textOrNull } from './save-result';
export { STATUS_FILTER_OPTIONS, STATUS_FILTER_VALUES, recordStatus, type RecordStatusFilter } from './status';
export { requiredText, trimmed } from './validators';
