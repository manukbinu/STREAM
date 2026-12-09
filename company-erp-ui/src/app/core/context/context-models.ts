/**
 * The working context: the company, branch, financial year and financial period a person is working in (docs/adr/0016). It is chosen
 * in the header, travels with every request as three headers, and is remembered per user. Company, branch and period are what the
 * server validates; the year is found from the period.
 *
 * These types describe what the context bar shows. The store that fills them is a stub until the companies, branches and periods exist
 * (Stages 5 and 5B); the bar and its states are built and reviewable now.
 */

export interface ContextOption {
  readonly id: number;
  readonly label: string;
  /** A second line in the list: the code, a date range. */
  readonly description?: string;
  readonly disabled?: boolean;
}

/** Draft periods are not selectable; Closed and Locked ones are, for reading. */
export type PeriodStatus = 'draft' | 'open' | 'closed' | 'locked';

export interface PeriodOption extends ContextOption {
  readonly status: PeriodStatus;
  /** The year the period belongs to. The header lists the periods of the year that is chosen; one that does not say is listed with every year. */
  readonly yearId?: number;
}

/**
 *  - `loading`  the lists are being fetched;
 *  - `error`    they could not be fetched (`message` says why, `retry` tries again);
 *  - `empty`    there is no company the person may work in yet: nothing to choose;
 *  - `ready`    the lists are there; the selection may still be incomplete (no branch, no open period).
 */
export type ContextLoadState = 'loading' | 'error' | 'empty' | 'ready';

/** What the person has chosen. A null is "nothing chosen at this level". */
export interface ContextSelection {
  readonly companyId: number | null;
  readonly branchId: number | null;
  readonly yearId: number | null;
  readonly periodId: number | null;
}

export interface ContextView {
  readonly load: ContextLoadState;
  readonly message?: string;
  readonly companies: readonly ContextOption[];
  readonly branches: readonly ContextOption[];
  readonly years: readonly ContextOption[];
  readonly periods: readonly PeriodOption[];
  readonly selection: ContextSelection;
  /** What the server could not resolve and the person has to choose; the header marks these levels. Absent means nothing is missing. */
  readonly missing?: readonly ContextLevel[];
  /** The period proposed for each year, by the year's id: what choosing that year works in. A year with nothing to work in has none. */
  readonly proposals?: Readonly<Record<number, number>>;
}

export type ContextLevel = 'company' | 'branch' | 'year' | 'period';

export const NO_SELECTION: ContextSelection = { companyId: null, branchId: null, yearId: null, periodId: null };

export const EMPTY_CONTEXT: ContextView = {
  load: 'empty',
  companies: [],
  branches: [],
  years: [],
  periods: [],
  selection: NO_SELECTION,
};
