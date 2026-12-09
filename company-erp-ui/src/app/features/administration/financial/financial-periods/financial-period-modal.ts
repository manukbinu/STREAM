import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { lifecycleBadge } from '../lifecycle';
import { FinancialPeriodForm } from './financial-period-form';
import type { FinancialPeriodDetail } from './financial-period-models';
import { FinancialPeriodsApi } from './financial-periods-api';

/** How a financial period opens: added, changed or looked at (docs/adr/0015). Where it stands is said in the header, in words, as the lists say it. */
export const financialPeriodModal = defineRecordModal<FinancialPeriodDetail, FinancialPeriodDetail>({
  component: FinancialPeriodForm,
  load: (id) => inject(FinancialPeriodsApi).get(id),
  header: (mode, period) => ({
    title: mode === 'create' ? 'Add financial period' : mode === 'edit' ? 'Edit financial period' : 'Financial period',
    recordLabel: period?.code,
    status:
      period === null
        ? undefined
        : period.isDeleted
          ? { label: 'Deleted', tone: 'neutral' }
          : { label: period.isActive ? lifecycleBadge(period.status).label : `${lifecycleBadge(period.status).label}, inactive`, tone: lifecycleBadge(period.status).tone },
  }),
  saveAndNew: true,
});
