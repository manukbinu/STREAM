import type { ActivityItem } from './activity-models';

// The names a screen gives the places an entry is about. An entry has the ids of its company, branch and financial period, and the names its writer
// knew; where the writer did not know, a screen that has the name (the working context lists the periods of the company the person works in) uses it,
// and where nobody has it the id is at least something to go by.

/** What a company, branch or period is called: its name, or `#7`, or nothing when the entry has none. */
export function placeText(id: number | null, name: string | null | undefined): string | null {
  if (id === null) {
    return null;
  }
  return name !== null && name !== undefined && name.trim() !== '' ? name : `#${id}`;
}

/** The name of a financial period: the one the entry carries, else one a screen knows (by id), else `#id`. Nothing for an entry that is not about a period. */
export function periodText(item: Pick<ActivityItem, 'financialPeriodId' | 'financialPeriodName'>, known: ReadonlyMap<number, string>, written?: string | null): string | null {
  if (item.financialPeriodId === null) {
    return null;
  }
  return placeText(item.financialPeriodId, item.financialPeriodName ?? written ?? known.get(item.financialPeriodId));
}

/** The record an entry is about, in words: "Company “Northwind Traders” #7". Nothing for an entry that is not about a record. */
export function recordText(entityName: string, name: string | null, recordId: string | null): string {
  const label = [entityName, name === null ? '' : `“${name}”`, recordId === null || recordId === '' ? '' : `#${recordId}`].filter((part) => part !== '');
  return label.join(' ');
}
