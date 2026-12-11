import type { StatusTone } from '@erp/ui';

/** The values of a list's status filter (the API's `status`): everything not deleted, then each state on its own. */
export type RecordStatusFilter = 'all' | 'active' | 'inactive' | 'deleted';

export const STATUS_FILTER_OPTIONS: readonly { readonly value: RecordStatusFilter; readonly label: string }[] = [
  { value: 'all', label: 'All (not deleted)' },
  { value: 'active', label: 'Active' },
  { value: 'inactive', label: 'Inactive' },
  { value: 'deleted', label: 'Deleted' },
];

export const STATUS_FILTER_VALUES: readonly RecordStatusFilter[] = STATUS_FILTER_OPTIONS.map((option) => option.value);

/** What a row says about the record's state, in words and a tone: a status is never shown by colour alone. */
export function recordStatus(record: { readonly isActive: boolean; readonly isDeleted: boolean }): { readonly label: string; readonly tone: StatusTone } {
  if (record.isDeleted) {
    return { label: 'Deleted', tone: 'neutral' };
  }
  return record.isActive ? { label: 'Active', tone: 'success' } : { label: 'Inactive', tone: 'warning' };
}
