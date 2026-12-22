import type { FinancialPeriodDetail, FinancialPeriodSummary } from '../app/features/administration/financial/financial-periods/financial-period-models';
import type { FinancialYearDetail, FinancialYearSummary } from '../app/features/administration/financial/financial-years/financial-year-models';
import type { PagedResult } from '@erp/core/records';
import { textOf } from './dom';

/** A financial period as the API sends it, December 2026 of FY2026 unless the test says otherwise. */
export function periodSummary(overrides: Partial<FinancialPeriodSummary> = {}): FinancialPeriodSummary {
  return {
    id: 52,
    financialYearId: 41,
    yearCode: 'FY2026',
    sequenceNumber: 12,
    code: '2026-12',
    name: 'December 2026',
    startDate: '2026-12-01',
    endDate: '2026-12-31',
    status: 'Draft',
    isActive: true,
    isDeleted: false,
    statusChangedAt: null,
    statusChangedByName: null,
    version: 7,
    ...overrides,
  };
}

export function periodDetail(overrides: Partial<FinancialPeriodDetail> = {}): FinancialPeriodDetail {
  return { ...periodSummary(), createdAt: '2026-12-01T09:00:00Z', modifiedAt: null, ...overrides };
}

/** A financial year as the API sends it: 2026, with no periods unless the test says otherwise. */
export function yearSummary(overrides: Partial<FinancialYearSummary> = {}): FinancialYearSummary {
  return {
    id: 41,
    code: 'FY2026',
    name: '2026',
    startDate: '2026-01-01',
    endDate: '2026-12-31',
    status: 'Draft',
    isActive: true,
    isDeleted: false,
    periodCount: 0,
    statusChangedAt: null,
    statusChangedByName: null,
    version: 3,
    ...overrides,
  };
}

export function yearDetail(overrides: Partial<FinancialYearDetail> = {}): FinancialYearDetail {
  const periods = overrides.periods ?? [];
  return { ...yearSummary({ periodCount: periods.length }), periods, createdAt: '2026-01-01T09:00:00Z', modifiedAt: null, ...overrides };
}

/** The months of 2026 from `from` to `to` as periods of year 41 (ids 51 to 62), each as the API would send them. */
export function monthsOf2026(from: number, to: number, status: FinancialPeriodSummary['status'] = 'Draft'): FinancialPeriodSummary[] {
  const names = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
  const lengths = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  return Array.from({ length: to - from + 1 }, (_, index) => {
    const month = from + index;
    const padded = String(month).padStart(2, '0');
    return periodSummary({
      id: 50 + month,
      sequenceNumber: month,
      code: `2026-${padded}`,
      name: `${names[month - 1]} 2026`,
      startDate: `2026-${padded}-01`,
      endDate: `2026-${padded}-${lengths[month - 1]}`,
      status,
    });
  });
}

/** One page of a list, as the API sends it. */
export function pageOf<T>(items: T[], totalCount = items.length): PagedResult<T> {
  return { items, page: 1, pageSize: 25, totalCount, totalPages: Math.max(1, Math.ceil(totalCount / 25)), hasPrevious: false, hasNext: false };
}

/** Chooses `option` in the `erp-select` whose label starts with `label` (a pill has it as its name only), inside `root`: opens its list in the overlay and presses the option. */
export async function chooseOption(root: ParentNode, label: string, option: string): Promise<void> {
  const trigger = [...root.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) =>
    [candidate.getAttribute('aria-label') ?? '', textOf(candidate.closest('erp-select') as HTMLElement)].some((name) => name.startsWith(label)),
  );
  if (trigger === undefined) {
    throw new Error(`No select labelled "${label}".`);
  }

  trigger.click();
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
  await new Promise<void>((resolve) => {
    const started = Date.now();
    const poll = () => (options().length > 0 || Date.now() - started > 1000 ? resolve() : setTimeout(poll, 10));
    poll();
  });
  const found = options().find((candidate) => textOf(candidate).includes(option));
  if (found === undefined) {
    throw new Error(`No option "${option}" in "${label}". Options: ${options().map((candidate) => textOf(candidate)).join(' | ')}`);
  }
  found.click();
}
