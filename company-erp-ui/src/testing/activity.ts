import type { ActivityDetail, ActivityItem, ActivityPage, ActivitySource, RecordHistoryItem } from '../app/features/administration/activity-log/activity-models';

// Entries of the activity log as the Audit service sends them, for specs. Times are the parts of the local clock, so that what a test says of a
// day is true in every time zone.

/** A moment on the local clock, as the ISO text the server sends. */
export const at = (year: number, month: number, day: number, hours = 0, minutes = 0, seconds = 0): string => new Date(year, month - 1, day, hours, minutes, seconds).toISOString();

/** An entry of a list: somebody updated the company "Northwind Traders", unless the test says otherwise. */
export function activityItem(overrides: Partial<ActivityItem> = {}): ActivityItem {
  return {
    id: 1001,
    activityDateTime: at(2026, 12, 9, 13, 30, 12),
    userId: 1108,
    username: 'ada',
    companyId: 1,
    companyName: 'Northwind Traders',
    branchId: 11,
    branchName: 'Head office',
    financialPeriodId: 301,
    financialPeriodName: 'December 2026',
    activityType: 'Update',
    module: 'Administration',
    section: 'Basic',
    entity: 'Company',
    recordId: '1',
    actionDescription: "Updated Company 'Northwind Traders' (name, email)",
    sourceService: 'administration',
    ...overrides,
  };
}

/** An entry in full: the values of the update that `activityItem` describes, and what a request leaves behind. */
export function activityDetail(overrides: Partial<ActivityDetail> = {}): ActivityDetail {
  return {
    ...activityItem(),
    oldValues: { name: 'Northwind', email: 'office@northwind.test' },
    newValues: { name: 'Northwind Traders', email: 'accounts@northwind.test' },
    additionalMetadata: { label: 'Northwind Traders', labels: { record: 'Northwind Traders', company: 'Northwind Traders', branch: 'Head office', financialPeriod: 'December 2026' } },
    ipAddress: '10.0.0.7',
    browser: 'Chrome 140 on macOS',
    device: 'Desktop',
    requestId: 'req-42',
    correlationId: 'corr-8f2a-91',
    eventId: '0197f2a0-0000-7000-8000-000000000001',
    ...overrides,
  };
}

/** An entry of the history of a record: the entry, and the names of the properties it changed. */
export function historyItem(overrides: Partial<RecordHistoryItem> = {}): RecordHistoryItem {
  return { ...activityItem(), changedProperties: [], ...overrides };
}

/** A page of the list. */
export function activityPage(items: readonly ActivityItem[], cursors: { readonly older?: string | null; readonly newer?: string | null } = {}): ActivityPage {
  return { items, olderCursor: cursors.older ?? null, newerCursor: cursors.newer ?? null };
}

/** A service that is behind. */
export function lateSource(overrides: Partial<ActivitySource> = {}): ActivitySource {
  return { service: 'identity', pending: 12, parked: 0, oldestPendingSeconds: 500, lastEventAt: null, reportedAt: '2026-12-10T09:30:00Z', behind: true, ...overrides };
}
