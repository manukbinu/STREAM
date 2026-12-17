import type { StatusTone } from '@erp/ui';

// What the dashboard is told (`GET /api/v1/dashboard/summary`, docs/adr/0064) and the small sums the page does with it. Nothing here decides who may
// see what: a part the person may not see arrives as null, and the page draws what arrives.

/** Where an RFQ stands, as the API writes it. */
export type RfqStage = 'draft' | 'submitted' | 'returned' | 'approved' | 'sent';

export interface DashboardRfq {
  readonly id: number;
  readonly number: string;
  readonly status: RfqStage;
  readonly customerCode: string;
  readonly customerName: string;
  readonly title: string | null;
  /** When it was made: an instant, as the API writes one. */
  readonly createdAt: string;
}

export interface DashboardRfqs {
  readonly draft: number;
  readonly submitted: number;
  readonly returned: number;
  readonly approved: number;
  readonly sent: number;
  /** The waiting ones that were submitted to a role the person holds. */
  readonly awaitingMyApproval: number;
  /** The RFQs made last, newest first. */
  readonly latest: readonly DashboardRfq[];
}

export interface DashboardCustomers {
  readonly total: number;
  readonly active: number;
}

export interface DashboardCountryCount {
  readonly code: string;
  readonly name: string;
  readonly count: number;
}

export interface DashboardCategoryCount {
  readonly id: number;
  readonly name: string;
  readonly count: number;
}

export interface DashboardSuppliers {
  readonly total: number;
  readonly active: number;
  /** Those that are manufacturers: a manufacturer is a supplier of the Manufacturer category (docs/adr/0063). */
  readonly manufacturers: number;
  readonly manufacturerCategoryId: number | null;
  readonly withoutCountry: number;
  /** Every country that has suppliers, the one with most first. */
  readonly byCountry: readonly DashboardCountryCount[];
  readonly withoutCategory: number;
  /** Every supplier category that has suppliers, the one with most first. */
  readonly byCategory: readonly DashboardCategoryCount[];
}

export interface DashboardGroupCount {
  readonly id: number;
  readonly number: string;
  readonly description: string;
  readonly count: number;
}

export interface DashboardItems {
  readonly total: number;
  readonly active: number;
  readonly mainGroups: number;
  readonly subGroups: number;
  readonly withSuppliers: number;
  readonly withManufacturers: number;
  readonly withoutGroup: number;
  /** Every main group that has items, the one with most first. */
  readonly byMainGroup: readonly DashboardGroupCount[];
}

/** How many of today's records were already there at the end of one day. A list the person may not open is null. */
export interface DashboardGrowthDay {
  /** The day, by the company's own clock: `yyyy-MM-dd`. */
  readonly date: string;
  readonly customers: number | null;
  readonly suppliers: number | null;
  readonly items: number | null;
}

export interface DashboardGrowth {
  /** The last days, oldest first, the last being today. */
  readonly days: readonly DashboardGrowthDay[];
}

/** The figures of the working company. A part is null when the person may not open the list it counts. */
export interface DashboardSummary {
  readonly rfqs: DashboardRfqs | null;
  readonly customers: DashboardCustomers | null;
  readonly suppliers: DashboardSuppliers | null;
  readonly items: DashboardItems | null;
  /** How the customers, suppliers and items came to be as many as they are; null for a person who may see none of the three. */
  readonly growth: DashboardGrowth | null;
}

/** The stages of an RFQ in the order it goes through them, in the words and tones the RFQ list uses for them. */
export const RFQ_STAGES: readonly { readonly stage: RfqStage; readonly label: string; readonly tone: StatusTone }[] = [
  { stage: 'draft', label: 'Draft', tone: 'neutral' },
  { stage: 'submitted', label: 'Waiting for approval', tone: 'info' },
  { stage: 'returned', label: 'Returned', tone: 'warning' },
  { stage: 'approved', label: 'Approved', tone: 'success' },
  { stage: 'sent', label: 'Sent to suppliers', tone: 'info' },
];

/** What a stage is called and how it is toned; one the page does not know yet is shown as the server wrote it, not left blank. */
export function stageOf(status: string): { readonly label: string; readonly tone: StatusTone } {
  const known = RFQ_STAGES.find((candidate) => candidate.stage === status);
  return known ?? { label: `${status.charAt(0).toUpperCase()}${status.slice(1)}`, tone: 'neutral' };
}

/** The RFQs that are still being worked on: everything that has not gone to the suppliers yet. */
export const inProgress = (rfqs: DashboardRfqs): number => rfqs.draft + rfqs.submitted + rfqs.returned + rfqs.approved;

/** Every RFQ the figures count. */
export const allRfqs = (rfqs: DashboardRfqs): number => inProgress(rfqs) + rfqs.sent;

const NUMBER = new Intl.NumberFormat('en');

/** A whole number as it is read: `8,063`. */
export const count = (value: number): string => NUMBER.format(value);

/** A number of things in words: "1 item", "1,331 items". */
export const things = (value: number, one: string, many: string): string => `${count(value)} ${value === 1 ? one : many}`;

const DAY = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' });

/** A calendar day (`yyyy-MM-dd`) as it is written under a graph: "4 Dec". It is a day, not a moment: no time zone moves it. What is not a day is given back as it is. */
export function shortDay(date: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  return match === null ? date : DAY.format(new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]))));
}

/** The rows worth reading and what is left when they are taken: how many more rows, and how much they hold together. */
export interface Leading<T> {
  readonly shown: readonly T[];
  readonly more: number;
  readonly moreTotal: number;
}

/** The first `most` of rows that are already in order, and the sum of the rest. */
export function leading<T>(rows: readonly T[], most: number, valueOf: (row: T) => number): Leading<T> {
  const rest = rows.slice(most);
  return { shown: rows.slice(0, most), more: rest.length, moreTotal: rest.reduce((sum, row) => sum + valueOf(row), 0) };
}

/** The sentences under a list of bars, about what it leaves out: the rows beyond the ones shown, and the things that belong to no row at all. */
export function leftOut(
  rest: Pick<Leading<unknown>, 'more' | 'moreTotal'>,
  unplaced: number,
  words: { readonly row: readonly [one: string, many: string]; readonly thing: readonly [one: string, many: string]; readonly unplaced: (things: string, count: number) => string },
): string | undefined {
  const sentences: string[] = [];
  if (rest.more > 0) {
    sentences.push(`And ${things(rest.more, `more ${words.row[0]}`, `more ${words.row[1]}`)} with ${things(rest.moreTotal, words.thing[0], words.thing[1])}.`);
  }
  if (unplaced > 0) {
    sentences.push(words.unplaced(things(unplaced, words.thing[0], words.thing[1]), unplaced));
  }
  return sentences.length > 0 ? sentences.join(' ') : undefined;
}
