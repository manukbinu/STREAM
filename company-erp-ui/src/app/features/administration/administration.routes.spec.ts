import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, type ActivatedRouteSnapshot, type CanActivateFn, type RouterStateSnapshot } from '@angular/router';
import { PermissionStore } from '@erp/core';
import { ActivityLogList } from './activity-log/activity-log-list';
import { ADMINISTRATION_ROUTES } from './administration.routes';
import { DeletedRecordList } from './deleted-records/deleted-record-list';
import { FinancialPeriodList } from './financial/financial-periods/financial-period-list';
import { FinancialYearList } from './financial/financial-years/financial-year-list';
import { ADMINISTRATION_PERMISSIONS } from './permissions';

describe('the Administration routes', () => {
  const routeOf = (path: string) => ADMINISTRATION_ROUTES.find((candidate) => candidate.path === path);

  describe.each([
    ['financial-years', 'Financial years', ADMINISTRATION_PERMISSIONS.financialYear.view, () => FinancialYearList],
    ['financial-periods', 'Financial periods', ADMINISTRATION_PERMISSIONS.financialPeriod.view, () => FinancialPeriodList],
    ['activity-log', 'Activity log', ADMINISTRATION_PERMISSIONS.activityLog.view, () => ActivityLogList],
    ['deleted-records', 'Deleted records', ADMINISTRATION_PERMISSIONS.deletedRecords.view, () => DeletedRecordList],
  ] as const)('%s', (path, title, view, screen) => {
    it('is a screen of its own, with a title, loaded when it is opened', async () => {
      const route = routeOf(path);

      expect(route?.title).toBe(title);
      expect(typeof route?.loadComponent).toBe('function');
      expect(await (route?.loadComponent as () => Promise<unknown>)()).toBe(screen());
    });

    it(`asks for ${view}, and for nothing else`, async () => {
      const asked: string[][] = [];
      TestBed.configureTestingModule({
        providers: [
          provideRouter([]),
          {
            provide: PermissionStore,
            useValue: {
              ensureLoaded: () => Promise.resolve(),
              canAny: (codes: readonly string[]) => {
                asked.push([...codes]);
                return codes.includes(view);
              },
            },
          },
        ],
      });
      const guards = routeOf(path)?.canActivate as CanActivateFn[];

      expect(guards).toHaveLength(1);
      const answer = await TestBed.runInInjectionContext(() => guards[0]({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));

      expect(asked).toEqual([[view]]);
      expect(answer).toBe(true);
    });

    it('sends a person who may not see it to the page that says so', async () => {
      TestBed.configureTestingModule({
        providers: [provideRouter([]), { provide: PermissionStore, useValue: { ensureLoaded: () => Promise.resolve(), canAny: () => false } }],
      });
      const guards = routeOf(path)?.canActivate as CanActivateFn[];

      const answer = await TestBed.runInInjectionContext(() => guards[0]({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));

      expect(TestBed.inject(Router).serializeUrl(answer as ReturnType<Router['parseUrl']>)).toBe('/forbidden');
    });
  });

  it('has no route to add or change a record: those open in the modal over the list', () => {
    const paths = ADMINISTRATION_ROUTES.map((route) => route.path ?? '');

    expect(paths.filter((path) => /(^|\/)(new|create|add|edit)$/.test(path))).toEqual([]);
    expect(paths).toEqual(expect.arrayContaining(['companies', 'branches', 'countries', 'users', 'roles', 'financial-years', 'financial-periods', 'activity-log', 'deleted-records']));
  });
});
