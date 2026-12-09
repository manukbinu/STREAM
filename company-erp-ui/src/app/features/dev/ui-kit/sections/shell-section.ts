import { Component, signal } from '@angular/core';
import type { ContextLevel, ContextOption, ContextView, PeriodOption } from '@erp/core';
import { ContextBar } from '@erp/layout';
import { Card } from '@erp/ui';

interface Demo {
  readonly key: string;
  readonly name: string;
  readonly note: string;
  readonly compact?: boolean;
}

const COMPANIES: readonly ContextOption[] = [
  { id: 1, label: 'Northwind Traders', description: 'NWT' },
  { id: 2, label: 'Contoso Ltd', description: 'CTS' },
  { id: 3, label: 'Fabrikam Industrial Holdings International', description: 'FAB' },
];
const BRANCHES: readonly ContextOption[] = [
  { id: 11, label: 'Head office', description: 'HO' },
  { id: 12, label: 'Lagos', description: 'LOS' },
  { id: 13, label: 'Nairobi', description: 'NBO', disabled: true },
];
const YEARS: readonly ContextOption[] = [
  { id: 21, label: 'FY 2026', description: '1 Jan to 31 Dec 2026' },
  { id: 22, label: 'FY 2025', description: '1 Jan to 31 Dec 2025' },
  { id: 23, label: 'FY 2027', description: 'FY2027 · no period to work in yet', disabled: true },
];
// The bar lists the periods of the year that is chosen; each period says its year.
const PERIODS: readonly PeriodOption[] = [
  { id: 31, label: 'January 2026', description: 'Locked · 2026-01', status: 'locked', yearId: 21 },
  { id: 32, label: 'February 2026', description: 'Closed · 2026-02', status: 'closed', yearId: 21 },
  { id: 33, label: 'March 2026', description: 'Open · 2026-03', status: 'open', yearId: 21 },
  { id: 34, label: 'April 2026', description: 'Open · 2026-04', status: 'open', yearId: 21 },
  { id: 35, label: 'May 2026', description: 'Draft · 2026-05', status: 'draft', disabled: true, yearId: 21 },
  { id: 36, label: 'December 2025', description: 'Closed · 2025-12', status: 'closed', yearId: 22 },
];

const READY: ContextView = {
  load: 'ready',
  companies: COMPANIES,
  branches: BRANCHES,
  years: YEARS,
  periods: PERIODS,
  selection: { companyId: 1, branchId: 11, yearId: 21, periodId: 33 },
};

const VIEWS: Readonly<Record<string, ContextView>> = {
  ready: READY,
  compact: READY,
  loading: { ...READY, load: 'loading', selection: { companyId: null, branchId: null, yearId: null, periodId: null } },
  error: { ...READY, load: 'error', message: 'The companies could not be loaded. The server did not answer.', selection: { companyId: null, branchId: null, yearId: null, periodId: null } },
  empty: { load: 'empty', companies: [], branches: [], years: [], periods: [], selection: { companyId: null, branchId: null, yearId: null, periodId: null } },
  single: { ...READY, companies: [COMPANIES[0]], branches: [BRANCHES[0]] },
  closed: { ...READY, selection: { ...READY.selection, periodId: 32 } },
  locked: { ...READY, selection: { ...READY.selection, periodId: 31 } },
  'choose-company': {
    ...READY,
    branches: [],
    years: [],
    periods: [],
    selection: { companyId: null, branchId: null, yearId: null, periodId: null },
    missing: ['company'],
  },
  'choose-branch': { ...READY, years: [], periods: [], selection: { companyId: 1, branchId: null, yearId: null, periodId: null }, missing: ['branch'] },
  'no-branch': { ...READY, branches: [], selection: { ...READY.selection, branchId: null } },
  'no-year': { ...READY, years: [], periods: [], selection: { ...READY.selection, yearId: null, periodId: null } },
  'no-open-period': {
    ...READY,
    periods: PERIODS.filter((period) => period.status === 'closed' || period.status === 'locked'),
    selection: { ...READY.selection, periodId: null },
  },
  'choose-period': { ...READY, selection: { ...READY.selection, yearId: null, periodId: null }, missing: ['period'] },
  'past-year': { ...READY, selection: { ...READY.selection, yearId: 22, periodId: 36 } },
};

/**
 * The working-context bar of the application's header, in every state it can be in (docs/adr/0016). The lists and the selection are
 * made up here; choosing in a bar changes that bar, so the whole flow can be tried with the mouse or the keyboard alone.
 */
@Component({
  selector: 'erp-kit-shell',
  imports: [Card, ContextBar],
  templateUrl: './shell-section.html',
  styleUrl: './shell-section.scss',
})
export class KitShellSection {
  protected readonly demos: readonly Demo[] = [
    { key: 'ready', name: 'Ready', note: 'Four lists to choose from. The period shows whether it is open.' },
    { key: 'compact', name: 'Ready, compact density', note: 'The same bar where the interface is set to compact.', compact: true },
    { key: 'single', name: 'One company, one branch', note: 'Nothing to choose at those levels, so they are read-only.' },
    { key: 'closed', name: 'Closed period', note: 'Work in a closed period cannot post new transactions. A drawing and a word say so, never colour alone.' },
    { key: 'locked', name: 'Locked period', note: 'Locked is stronger than closed: it takes a special permission to reopen, and it looks the more serious.' },
    { key: 'past-year', name: 'A year that is over', note: 'Choosing a year lists its own periods; the period shown is read, not written to.' },
    { key: 'choose-period', name: 'Period to choose', note: 'Everything is settled but the period: the selection dialog asks for it, and on a phone the one button says so.' },
    { key: 'choose-company', name: 'Company to choose', note: 'Several companies and none remembered: the selection dialog asks, and on a phone the one button says so.' },
    { key: 'choose-branch', name: 'Branch to choose', note: 'The company has several branches and none is remembered: the select asks for one.' },
    { key: 'no-branch', name: 'No branch assigned', note: 'The company is chosen but the person has no branch in it.' },
    { key: 'no-year', name: 'No financial year', note: 'The company has no financial year yet, so there are no periods either.' },
    { key: 'no-open-period', name: 'No open period', note: 'There are periods, but every one of them is closed or locked.' },
    { key: 'loading', name: 'Loading', note: 'While the lists are fetched. The region says it is busy.' },
    { key: 'error', name: 'Could not load', note: 'What went wrong, and a way to try again.' },
    { key: 'empty', name: 'No company yet', note: 'The application has no company the person may work in.' },
  ];

  protected readonly views = signal<Readonly<Record<string, ContextView>>>(VIEWS);
  protected readonly last = signal('Nothing chosen yet.');

  protected choose(key: string, selection: { readonly level: ContextLevel; readonly id: number }): void {
    this.views.update((views) => {
      const view = views[key];
      const next = { ...view.selection, [`${selection.level}Id`]: selection.id };
      // As the store does: a year proposes a period of it (here, its last one that is not a draft), and a period says its year.
      if (selection.level === 'year') {
        next.periodId = view.periods.filter((period) => period.yearId === selection.id && period.status !== 'draft').at(-1)?.id ?? null;
      } else if (selection.level === 'period') {
        next.yearId = view.periods.find((period) => period.id === selection.id)?.yearId ?? next.yearId;
      }
      // What was asked for is settled by choosing it (a year settles the period too, since it proposes one).
      const settled: readonly ContextLevel[] = selection.level === 'year' ? ['year', 'period'] : [selection.level];
      return { ...views, [key]: { ...view, selection: next, missing: view.missing?.filter((level) => !settled.includes(level)) } };
    });
    this.last.set(`${selection.level} ${selection.id} in "${key}"`);
  }

  protected retry(key: string): void {
    this.views.update((views) => ({ ...views, [key]: READY }));
    this.last.set(`Tried again in "${key}"`);
  }
}
