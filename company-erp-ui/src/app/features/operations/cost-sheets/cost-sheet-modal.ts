import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { CostSheetForm } from './cost-sheet-form';
import type { CostSheetDetail } from './cost-sheet-models';
import { CostSheetsApi } from './cost-sheets-api';

/**
 * How a cost sheet opens: changed or looked at, in the whole window, because it is a table of figures (docs/adr/0015). It is never opened empty: one is made in a small window of its own
 * (`CostSheetAddDialog`), or from a price comparison, and then opened here.
 */
export const costSheetModal = defineRecordModal<CostSheetDetail, CostSheetDetail>({
  component: CostSheetForm,
  // A deleted one is read too, so that View works on a row of the Deleted filter.
  load: (id) => inject(CostSheetsApi).get(id),
  // The same words in every state: a cost sheet is submitted, approved and taken back while its window is open.
  header: (_mode, sheet) => ({
    title: 'Cost sheet',
    recordLabel: sheet?.number,
    status: sheet?.isDeleted ? { label: 'Deleted', tone: 'neutral' } : undefined,
  }),
  size: 'fullscreen',
});
