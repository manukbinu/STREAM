import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ActivityEntryView } from './activity-entry-view';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityDetail } from './activity-models';
import { presentActivity } from './activity-types';

/**
 * How an entry of the log opens: read, over its list (docs/adr/0015, 0028). There is nothing to add or to change in a log, so it opens in no other
 * mode, and the list binds it to `?view=`. The entry is read before the modal opens; an entry outside what the person may see is not there, and is
 * said to be gone, never refused.
 */
export const activityEntryModal = defineRecordModal<ActivityDetail, void>({
  component: ActivityEntryView,
  load: (id) => inject(ActivityLogApi).get(id),
  header: (_mode, entry) => ({
    title: 'Activity entry',
    description: 'Entries are kept as they were written: nothing here can be changed.',
    recordLabel: entry === null ? undefined : `#${entry.id}`,
    status: entry === null ? undefined : { label: presentActivity(entry.activityType).label, tone: presentActivity(entry.activityType).tone },
  }),
  size: 'lg',
});
