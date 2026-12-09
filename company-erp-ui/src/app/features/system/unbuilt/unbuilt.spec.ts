import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { NavigationService, type NavigationNode } from '@erp/core';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { headingText, textOf } from '../../../../testing/dom';
import { UnbuiltPage } from './unbuilt';

const companies: NavigationNode = { code: 'administration.basic.companies', name: 'Companies', kind: 'menu', icon: null, route: '/administration/companies', items: [] };
const modules: NavigationNode[] = [
  { code: 'administration', name: 'Administration', kind: 'module', icon: null, route: null, items: [{ code: 'administration.basic', name: 'Basic', kind: 'section', icon: null, route: null, items: [companies] }] },
];

describe('UnbuiltPage', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: '**', component: UnbuiltPage }]), { provide: NavigationService, useValue: { modules: signal(modules), trail: (url: string) => (url.startsWith('/administration/companies') ? [modules[0], companies] : []) } }],
    }),
  );

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, UnbuiltPage);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  it('is a placeholder named after the menu entry that leads here', async () => {
    const { element } = await open('/administration/companies?view=3');

    expect(headingText(element)).toBe('Companies');
    expect(textOf(element)).toContain('not built yet');
    await expectNoAxeViolations(element);
  });

  it('is "not found" for a page that is not in the menu', async () => {
    const { element } = await open('/nowhere/at/all');

    expect(headingText(element)).toBe('Page not found');
    await expectNoAxeViolations(element);
  });
});
