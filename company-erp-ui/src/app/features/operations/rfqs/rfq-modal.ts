import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { RfqForm } from './rfq-form';
import { canChange, type RfqDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

/**
 * How an RFQ opens: added, changed or looked at (docs/adr/0015). It has lines and files, so it takes the whole window, and it is still not a
 * page. Its number, once it has one, is the badge beside the title; one that cannot be changed is only ever looked at, whatever was asked for.
 */
export const rfqModal = defineRecordModal<RfqDetail, RfqDetail>({
  component: RfqForm,
  // A deleted RFQ is read too, so that View works on a row of the Deleted filter.
  load: (id) => inject(RfqsApi).get(id),
  header: (mode, rfq) => ({
    title: mode === 'create' ? 'New RFQ' : mode === 'edit' && rfq !== null && canChange(rfq) ? 'Edit RFQ' : 'RFQ',
    recordLabel: rfq?.number,
    status: rfq?.isDeleted ? { label: 'Deleted', tone: 'neutral' } : undefined,
  }),
  size: 'fullscreen',
});
