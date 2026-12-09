import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { BranchesApi } from './branches-api';
import { BranchForm } from './branch-form';
import type { BranchDetail } from './branch-models';

/** How a branch opens: added, changed or looked at (docs/adr/0015). */
export const branchModal = defineRecordModal<BranchDetail, BranchDetail>({
  component: BranchForm,
  load: (id) => inject(BranchesApi).get(id),
  header: (mode, branch) => ({
    title: mode === 'create' ? 'Add branch' : mode === 'edit' ? 'Edit branch' : 'Branch',
    recordLabel: branch?.code,
    status: branch === null ? undefined : branch.isDeleted ? { label: 'Deleted', tone: 'neutral' } : branch.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
