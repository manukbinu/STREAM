import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ComparisonForm } from './comparison-form';
import type { ComparisonDetail } from './comparison-models';
import { ComparisonsApi } from './comparisons-api';

/**
 * How a price comparison opens: changed or looked at, in the whole window, because every supplier is a column (docs/adr/0015). It is never opened empty: one is made in a small window of its own
 * (`ComparisonAddDialog`) and then opened here.
 */
export const comparisonModal = defineRecordModal<ComparisonDetail, ComparisonDetail>({
  component: ComparisonForm,
  // A deleted one is read too, so that View works on a row of the Deleted filter.
  load: (id) => inject(ComparisonsApi).get(id),
  // The same words in every state: a comparison is completed, and taken back, while its window is open.
  header: (_mode, comparison) => ({
    title: 'Price comparison',
    recordLabel: comparison?.number,
    status: comparison?.isDeleted ? { label: 'Deleted', tone: 'neutral' } : undefined,
  }),
  size: 'fullscreen',
});
