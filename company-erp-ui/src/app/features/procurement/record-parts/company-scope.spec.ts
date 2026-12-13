import { signal } from '@angular/core';
import { companyScope } from './company-scope';

describe('companyScope', () => {
  const selection = signal<{ companyId: number | null; branchId: number | null; yearId: number | null; periodId: number | null }>({ companyId: null, branchId: null, yearId: null, periodId: null });
  const scope = companyScope({ selection });

  it('has nothing to list while no company is chosen, so nothing is asked for', () => {
    selection.set({ companyId: null, branchId: 5, yearId: null, periodId: null });

    expect(scope()).toBeNull();
  });

  it('is the company, which is what makes another company another list', () => {
    selection.set({ companyId: 3, branchId: 5, yearId: 7, periodId: 9 });
    const first = scope();
    selection.set({ companyId: 4, branchId: 5, yearId: 7, periodId: 9 });

    expect(first).toBe('3');
    expect(scope()).toBe('4');
  });

  it('does not change with the branch, the year or the period: these records belong to the company and to none of them', () => {
    selection.set({ companyId: 3, branchId: 5, yearId: 7, periodId: 9 });
    const before = scope();
    selection.set({ companyId: 3, branchId: 6, yearId: 8, periodId: null });

    expect(scope()).toBe(before);
  });
});
