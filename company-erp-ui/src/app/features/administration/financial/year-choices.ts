import { Signal, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { WorkingContextStore } from '@erp/core';
import { catchError, map, of } from 'rxjs';
import { FinancialYearsApi } from './financial-years/financial-years-api';
import type { FinancialYearSummary } from './financial-years/financial-year-models';
import type { LifecycleStatus } from './lifecycle';

/** A year a person can pick: to see its periods, or to add one to it. The dates and the status are known when the years could be listed. */
export interface YearChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly status: LifecycleStatus | null;
  readonly startDate: string | null;
  readonly endDate: string | null;
}

export const toYearChoice = (year: FinancialYearSummary): YearChoice => ({
  id: year.id,
  code: year.code,
  name: year.name,
  status: year.status,
  startDate: year.startDate,
  endDate: year.endDate,
});

/**
 * The financial years of the company the person works in, latest first, for a screen of periods that needs to name them (a filter, a field). It
 * loads again when the company changes. A person who may see periods and not years has no list to read: they still have the year they work in,
 * which is always there, so a period can be added to it and its periods listed.
 */
export function injectYearChoices(): Signal<readonly YearChoice[]> {
  const api = inject(FinancialYearsApi);
  const context = inject(WorkingContextStore);

  const years = rxResource({
    params: () => context.selection().companyId ?? undefined,
    stream: () =>
      api.list({ page: 1, pageSize: 100, sortBy: 'startDate', sortDirection: 'desc', status: 'all' }).pipe(
        map((page) => page.items.map(toYearChoice)),
        catchError(() => of([] as readonly YearChoice[])),
      ),
  });

  return computed(() => {
    const listed = years.hasValue() ? years.value() : [];
    const current = context.year();
    return current === null || listed.some((year) => year.id === current.id)
      ? listed
      : [...listed, { id: current.id, code: current.code, name: current.name, status: null, startDate: null, endDate: null }];
  });
}
