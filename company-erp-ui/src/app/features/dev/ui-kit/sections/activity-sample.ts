import type { DateRange, DiffLabels, TimelineEvent } from '@erp/ui';

// What the activity cards of the UI kit show: made-up changes to made-up records, and a record's history, with the values and the words the Audit
// service would send. The moments are at midday UTC, so that they are on the same day for nearly everybody, whatever their time zone.

/** What is "today" on the cards, so that "Today" and "Yesterday" are what the cards say in any month. */
export const KIT_TODAY = '2026-12-10';

export const RANGE_OF_THE_YEAR: DateRange = { from: '2026-01-01', to: '2026-12-31' };

/** A person was changed: a name, an email, one more role, switched off, and a note that is far too long to read in one line. */
export const UPDATED = {
  old: { displayName: 'Ada Lovelace', email: 'ada@example.test', roleId: 3, isActive: true, modifiedAt: '2026-12-01T09:00:00Z', note: 'Joined from the Cairo branch.' },
  new: {
    displayName: 'Ada L. King',
    email: null,
    roleId: 5,
    isActive: false,
    modifiedAt: '2026-12-09T12:00:00Z',
    note: `${'She keeps the books for the Dubai head office and for the two branches that report to it, and she is the person to ask about the month-end close. '.repeat(3)}Ask her.`,
  },
};

export const UPDATED_LABELS: DiffLabels = {
  properties: { displayName: 'Full name' },
  values: { roleId: { '3': 'Viewer', '5': 'Accountant' } },
};

export const CREATED = { code: 'NWT', name: 'Northwind Traders', legalName: null, isActive: true, startDate: '2026-01-01', address: { city: 'Dubai', country: 'AE' }, roleIds: [2, 5] };

export const NESTED = {
  old: { address: { city: 'Dubai', zip: '00000' }, lines: [{ item: 'Pens', quantity: 10 }, { item: 'Paper', quantity: 4 }], tags: ['a', 'b'] },
  new: { address: { city: 'Abu Dhabi', zip: '00000' }, lines: [{ item: 'Pens', quantity: 12 }], tags: ['a', 'b', 'c'] },
};

/** The kinds of change that look the same until they are named: a number that became its text, a text that became yes, nothing that became a blank. */
export const TYPES = { old: { amount: 5, active: 'true', nickname: null, items: [] }, new: { amount: '5', active: true, nickname: '', items: ['x'] } };

/** A working context changed: where the person was, and where they are. */
export const CONTEXT = {
  old: { Company: 'Northwind Traders', Branch: 'Head office', 'Financial period': 'November 2026' },
  new: { Company: 'Northwind Traders', Branch: 'Dubai Marina', 'Financial period': 'December 2026' },
};

const at = (day: number, hour: number, minute: number, second = 0): string => new Date(Date.UTC(2026, 11, day, hour, minute, second)).toISOString();

/** The history of a financial period, newest first. */
export const HISTORY: readonly TimelineEvent[] = [
  { id: 6, time: at(10, 12, 41, 3), title: "Reopened the financial period 'December 2026'", description: 'Reason: a supplier invoice was missed.', actor: 'Ada Lovelace', icon: 'unlock', tone: 'warning' },
  { id: 5, time: at(10, 12, 30, 55), title: "Closed the financial period 'December 2026'", actor: 'Ada Lovelace', icon: 'lock', tone: 'warning' },
  { id: 4, time: at(9, 14, 2, 10), title: "Changed the financial period 'December 2026'", description: 'Changed: name, end date.', actor: 'Linus Other', icon: 'pencil', tone: 'info' },
  { id: 3, time: at(9, 12, 5, 0), title: "Opened the financial period 'December 2026'", actor: 'Ada Lovelace', icon: 'circle-check', tone: 'success' },
  { id: 2, time: at(1, 12, 0, 12), title: "Created the financial period 'December 2026'", actor: 'System', icon: 'plus', tone: 'success' },
  { id: 1, time: at(1, 11, 59, 59), title: 'A very long title that goes on and on, about a change to a record whose name is a good deal longer than the room that it has been given on the page', actor: 'Ada Lovelace' },
];
