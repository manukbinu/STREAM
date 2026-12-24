import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MAIL_ACCOUNT_PAGE } from '@erp/core';
import { leaveMailConfigurationGuard } from './mail-configuration/leave-mail-configuration.guard';
import { OPERATIONS_ROUTES } from './operations.routes';
import { OPERATIONS_PERMISSIONS } from './permissions';

@Component({ template: '' })
class Handed {}

describe('Operations routes', () => {
  it('has the suppliers\' quotations as a list behind a right of their own, and no page that makes or changes one', () => {
    const quotations = OPERATIONS_ROUTES.filter((each) => each.path?.startsWith('supplier-quotations'));

    expect(quotations.map((each) => each.path)).toEqual(['supplier-quotations']);
    expect(quotations[0].title).toBe('Supplier quotations');
    expect(quotations[0].canActivate).toHaveLength(1);
  });

  it('has the price comparisons as a list behind a right of their own, and no page that makes or changes one', () => {
    const comparisons = OPERATIONS_ROUTES.filter((each) => each.path?.startsWith('price-comparisons'));

    expect(comparisons.map((each) => each.path)).toEqual(['price-comparisons']);
    expect(comparisons[0].title).toBe('Price comparisons');
    expect(comparisons[0].canActivate).toHaveLength(1);
  });

  it.each([
    ['cost-sheets', 'Cost sheets'],
    ['proposals', 'Proposals'],
    ['charge-types', 'Charge types'],
  ])('has %s as a list behind a right of its own, and no page that makes or changes one', (path, title) => {
    const pages = OPERATIONS_ROUTES.filter((each) => each.path?.startsWith(path));

    expect(pages.map((each) => each.path)).toEqual([path]);
    expect(pages[0].title).toBe(title);
    expect(pages[0].canActivate).toHaveLength(1);
  });

  const route = () => OPERATIONS_ROUTES.find((each) => each.path === 'mail-configuration');

  it('has the page of a person\'s own mail under Settings, Mail Configuration, behind its own permission, and asks before it is left with changes', () => {
    expect(route()?.title).toBe('Mail configuration');
    expect(route()?.canActivate).toHaveLength(1);
    expect(route()?.canDeactivate).toEqual([leaveMailConfigurationGuard]);
    expect(OPERATIONS_PERMISSIONS.mailConfiguration.view).toBe('operations.settings.mail-configuration.mail-configuration.view');
  });

  it('gets the page from the application\'s root, which is how a feature shows the page of another without importing it', async () => {
    TestBed.configureTestingModule({ providers: [{ provide: MAIL_ACCOUNT_PAGE, useValue: () => Promise.resolve(Handed) }] });

    const loaded = await TestBed.runInInjectionContext(() => (route()?.loadComponent as () => Promise<unknown>)());

    expect(loaded).toBe(Handed);
  });
});
