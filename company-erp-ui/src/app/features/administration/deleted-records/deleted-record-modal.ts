import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { PERMISSION_CHECKER, defineRecordModal } from '@erp/ui';
import { map, throwError } from 'rxjs';
import { DeletedRecordView } from './deleted-record-view';
import { DeletedRecordsApi } from './deleted-records-api';
import { deletedTypesFor, type DeletedRow, type DeletedType } from './deleted-types';

export interface DeletedRecord {
  readonly type: DeletedType;
  readonly row: DeletedRow;
}

/**
 * How a deleted record opens: read, over the list, with Restore (docs/adr/0015, 0028). Ids repeat between kinds of record, so the kind is
 * the list's `?type=` in the address, beside `?view=`; without it, it is the first kind the person may see, as in the list.
 */
export const deletedRecordModal = defineRecordModal<DeletedRecord, boolean>({
  component: DeletedRecordView,
  load: (id) => {
    const router = inject(Router);
    const permissions = inject(PERMISSION_CHECKER);
    const types = deletedTypesFor((code) => permissions.can(code));
    const wanted = router.parseUrl(router.url).queryParams['type'];
    const type = types.find((each) => each.key === wanted) ?? types[0];
    if (type === undefined) {
      return throwError(() => ({ status: 404 }));
    }
    return inject(DeletedRecordsApi)
      .get(type, id)
      .pipe(map((row) => ({ type, row })));
  },
  header: (_mode, record) => ({
    title: record === null ? 'Deleted record' : `Deleted ${record.type.noun}`,
    recordLabel: record?.type.codeOf(record.row),
    status: record === null ? undefined : record.row.isDeleted ? { label: 'Deleted', tone: 'neutral' } : { label: 'Restored', tone: 'success' },
  }),
  size: 'lg',
});
