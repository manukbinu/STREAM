import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../../ui-text';
import { Breadcrumb, type BreadcrumbItem } from './breadcrumb';

@Component({
  imports: [Breadcrumb],
  template: '<erp-breadcrumb [items]="items()" [label]="label()" />',
})
class Host {
  readonly items = signal<readonly BreadcrumbItem[]>([
    { label: 'Administration' },
    { label: 'Basic' },
    { label: 'Users', route: '/administration/users' },
    { label: 'User access', route: '/administration/users/access' },
  ]);
  readonly label = signal<string | undefined>(undefined);
}

describe('Breadcrumb', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      nav: () => element.querySelector('nav') as HTMLElement,
      crumbs: () => [...element.querySelectorAll<HTMLElement>('li.crumb')],
      names: () => [...element.querySelectorAll('li.crumb')].map((crumb) => crumb.querySelector('.link, .name')?.textContent?.trim()),
    };
  }

  describe('with a router', () => {
    beforeEach(() => {
      TestBed.configureTestingModule({ providers: [provideRouter([])] });
    });

    it('is a navigation landmark named "Breadcrumb", unless it is given another name', () => {
      const { fixture, host, nav } = render();
      expect(nav().getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.breadcrumb);

      host.label.set('Where you are');
      fixture.detectChanges();

      expect(nav().getAttribute('aria-label')).toBe('Where you are');
    });

    it('takes its default name from UI_TEXT', () => {
      TestBed.overrideProvider(UI_TEXT, { useValue: { ...DEFAULT_UI_TEXT, breadcrumb: 'Brotkrumen' } });

      expect(render().nav().getAttribute('aria-label')).toBe('Brotkrumen');
    });

    it('is an ordered list of the steps, in order', () => {
      const { element, names } = render();

      expect(element.querySelector('nav > ol')).not.toBeNull();
      expect(names()).toEqual(['Administration', 'Basic', 'Users', 'User access']);
    });

    it('links the steps that have a route, and only those', () => {
      const { element } = render();

      const links = [...element.querySelectorAll('a')];
      expect(links.map((link) => [link.textContent?.trim(), link.getAttribute('href')])).toEqual([['Users', '/administration/users']]);
    });

    it('writes a step without a route as plain text: a module or a section has no page of its own', () => {
      const { crumbs } = render();

      for (const crumb of crumbs().slice(0, 2)) {
        expect(crumb.querySelector('a')).toBeNull();
        expect(crumb.querySelector('.name')).not.toBeNull();
        expect(crumb.querySelector('[aria-current]')).toBeNull();
      }
    });

    it('marks the last step as the current page, and does not link it, even when it has a route', () => {
      const { element, crumbs } = render();
      const last = crumbs().at(-1) as HTMLElement;

      expect(last.querySelector('a')).toBeNull();
      expect(last.querySelector('.name')?.getAttribute('aria-current')).toBe('page');
      expect(element.querySelectorAll('[aria-current]')).toHaveLength(1);
    });

    it('separates the steps with an arrow that is decoration, and puts none after the last', () => {
      const { crumbs } = render();

      const separators = crumbs().map((crumb) => crumb.querySelector('.separator'));
      expect(separators.slice(0, -1).every((separator) => separator !== null && separator.getAttribute('aria-hidden') === 'true')).toBe(true);
      expect(separators.at(-1)).toBeNull();
    });

    it('is one step, with no separator, when that is all there is', () => {
      const { fixture, host, element, names } = render();

      host.items.set([{ label: 'Dashboard', route: '/' }]);
      fixture.detectChanges();

      expect(names()).toEqual(['Dashboard']);
      expect(element.querySelector('.separator')).toBeNull();
      expect(element.querySelector('a')).toBeNull();
      expect(element.querySelector('.name')?.getAttribute('aria-current')).toBe('page');
    });

    it('is an empty list, and does not fail, when there are no steps', () => {
      const { fixture, host, element, crumbs } = render();

      host.items.set([]);
      fixture.detectChanges();

      expect(crumbs()).toHaveLength(0);
      expect(element.querySelector('nav')).not.toBeNull();
    });

    it('follows its steps while the page is open', () => {
      const { fixture, host, names } = render();

      host.items.set([{ label: 'Settings' }, { label: 'Theme', route: '/settings/theme' }]);
      fixture.detectChanges();

      expect(names()).toEqual(['Settings', 'Theme']);
    });

    describe('when the room runs out', () => {
      it('keeps the last two steps and marks the others to go', () => {
        const { crumbs } = render();

        expect(crumbs().map((crumb) => crumb.classList.contains('early'))).toEqual([true, true, false, false]);
      });

      it('has nothing to drop when there are two steps or fewer', () => {
        const { fixture, host, crumbs } = render();

        host.items.set([{ label: 'Settings' }, { label: 'Theme', route: '/settings/theme' }]);
        fixture.detectChanges();

        expect(crumbs().map((crumb) => crumb.classList.contains('early'))).toEqual([false, false]);
      });
    });

    describe('a long label', () => {
      it('gives the whole text as a tooltip, since the page shows it cut off', () => {
        const { fixture, host, crumbs } = render();
        const long = 'Quarterly consolidated statements of the northern region';

        host.items.set([{ label: 'Reports', route: '/reports' }, { label: long }]);
        fixture.detectChanges();

        expect(crumbs()[1].querySelector('.name')?.getAttribute('title')).toBe(long);
        expect(crumbs()[0].querySelector('.link')?.hasAttribute('title')).toBe(false);
      });

      it('gives it to a link too', () => {
        const { fixture, host, crumbs } = render();
        const long = 'Quarterly consolidated statements of the northern region';

        host.items.set([{ label: long, route: '/reports' }, { label: 'Q3' }]);
        fixture.detectChanges();

        expect(crumbs()[0].querySelector('.link')?.getAttribute('title')).toBe(long);
      });
    });

    describe('accessibility', () => {
      it('has no violations', async () => {
        await expectNoAxeViolations(render().element);
      });

      it('has no violations with one step', async () => {
        const { fixture, host, element } = render();
        host.items.set([{ label: 'Dashboard' }]);
        fixture.detectChanges();

        await expectNoAxeViolations(element);
      });
    });
  });

  describe('where no router has been configured (the UI kit, the test of a screen that only holds it)', () => {
    it('still draws, and its links have an address', () => {
      const { element, names } = render();

      expect(names()).toEqual(['Administration', 'Basic', 'Users', 'User access']);
      expect(element.querySelector('a')?.getAttribute('href')).toBe('/administration/users');
    });
  });
});
