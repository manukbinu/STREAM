import { Component, OnDestroy, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { PERMISSION_CHECKER } from '../../permissions/permission';
import { HasPermission, type PermissionMode } from './has-permission';

const granted = signal<ReadonlySet<string>>(new Set());

/** What the application provides: a checker that reads signals, so the directive can follow them. */
const CHECKER = { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => granted().has(code) } };

let created = 0;
let destroyed = 0;

@Component({ selector: 'erp-probe', template: 'probe' })
class Probe implements OnDestroy {
  constructor() {
    created++;
  }

  ngOnDestroy(): void {
    destroyed++;
  }
}

@Component({
  imports: [HasPermission, Probe],
  template: `
    <section>
      <erp-probe *erpHasPermission="codes(); mode: mode(); else noAccess" />
    </section>
    <ng-template #noAccess><p class="no-access">Not allowed</p></ng-template>
  `,
})
class WithElse {
  readonly codes = signal<string | readonly string[] | null | undefined>('a.create');
  readonly mode = signal<PermissionMode>('any');
}

@Component({
  imports: [HasPermission],
  template: `
    <section>
      <p *erpHasPermission="codes()" class="content">Add company</p>
    </section>
  `,
})
class WithoutElse {
  readonly codes = signal<string | readonly string[]>('a.create');
}

describe('HasPermission', () => {
  beforeEach(() => {
    granted.set(new Set());
    created = 0;
    destroyed = 0;
  });

  function render<T extends WithElse | WithoutElse>(type: new () => T) {
    const fixture = TestBed.createComponent(type);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const grant = (...codes: string[]) => {
      granted.set(new Set(codes));
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, grant, section: () => element.querySelector('section') as HTMLElement };
  }

  describe('with the application\'s checker', () => {
    beforeEach(() => {
      TestBed.configureTestingModule({ providers: [CHECKER] });
    });

    it('shows its content to a person who has the permission', () => {
      const { grant, section } = render(WithoutElse);

      grant('a.create');

      expect(section().querySelector('.content')?.textContent).toBe('Add company');
    });

    it('shows nothing at all to a person who has not', () => {
      const { grant, section } = render(WithoutElse);

      grant('a.view');

      expect(section().querySelector('.content')).toBeNull();
      expect(section().children).toHaveLength(0);
    });

    it('follows the permissions while the page stays open', () => {
      const { grant, section } = render(WithoutElse);
      expect(section().querySelector('.content')).toBeNull();

      grant('a.create');
      expect(section().querySelector('.content')).not.toBeNull();

      grant();
      expect(section().querySelector('.content')).toBeNull();

      grant('a.create', 'b.view');
      expect(section().querySelector('.content')).not.toBeNull();
    });

    it('follows the code it is asked about', () => {
      const { fixture, host, grant, section } = render(WithoutElse);
      grant('b.create');
      expect(section().querySelector('.content')).toBeNull();

      host.codes.set('b.create');
      fixture.detectChanges();

      expect(section().querySelector('.content')).not.toBeNull();
    });

    describe('several codes', () => {
      it('need one of them by default', () => {
        const { host, fixture, grant, section } = render(WithoutElse);
        host.codes.set(['a.create', 'b.create']);
        fixture.detectChanges();
        expect(section().querySelector('.content')).toBeNull();

        grant('b.create');
        expect(section().querySelector('.content')).not.toBeNull();

        grant('a.create');
        expect(section().querySelector('.content')).not.toBeNull();

        grant('c.create');
        expect(section().querySelector('.content')).toBeNull();
      });
    });

    describe('with an else template', () => {
      it('shows it to a person who has not the permission, and the content to one who has', () => {
        const { grant, element } = render(WithElse);
        expect(element.querySelector('erp-probe')).toBeNull();
        expect(element.querySelector('.no-access')?.textContent).toBe('Not allowed');

        grant('a.create');
        expect(element.querySelector('erp-probe')).not.toBeNull();
        expect(element.querySelector('.no-access')).toBeNull();
      });

      it('swaps them when the permissions change, and takes the one that went away off the page', () => {
        const { grant, element } = render(WithElse);

        grant('a.create');
        expect(created).toBe(1);

        grant();
        expect(element.querySelector('erp-probe')).toBeNull();
        expect(destroyed).toBe(1);
        expect(element.querySelector('.no-access')).not.toBeNull();
      });

      it('draws the else template where the directive is, not somewhere else', () => {
        const { section, grant } = render(WithElse);

        grant();

        expect(section().querySelector('.no-access')).not.toBeNull();
      });
    });

    describe('the mode', () => {
      it('is "any" unless told otherwise, and "all" asks for every code', () => {
        const { fixture, host, grant, element } = render(WithElse);
        host.codes.set(['a.view', 'b.view']);
        host.mode.set('all');
        fixture.detectChanges();

        grant('a.view');
        expect(element.querySelector('erp-probe')).toBeNull();

        grant('a.view', 'b.view');
        expect(element.querySelector('erp-probe')).not.toBeNull();

        grant('b.view', 'a.view', 'c.view');
        expect(element.querySelector('erp-probe')).not.toBeNull();

        grant('b.view');
        expect(element.querySelector('erp-probe')).toBeNull();
      });

      it('changes the answer when it changes', () => {
        const { fixture, host, grant, element } = render(WithElse);
        host.codes.set(['a.view', 'b.view']);
        fixture.detectChanges();
        grant('a.view');
        expect(element.querySelector('erp-probe')).not.toBeNull();

        host.mode.set('all');
        fixture.detectChanges();

        expect(element.querySelector('erp-probe')).toBeNull();
      });
    });

    describe('when asked for nothing', () => {
      it.each([[[]], [null], [undefined]])('shows nothing, however much the person may do (%j)', (codes) => {
        const { fixture, host, grant, element } = render(WithElse);
        grant('a.create', 'b.create');
        host.codes.set(codes as string | readonly string[] | null | undefined);
        fixture.detectChanges();

        expect(element.querySelector('erp-probe')).toBeNull();
        expect(element.querySelector('.no-access')).not.toBeNull();
      });

      it('shows nothing in "all" mode either, where an empty list would otherwise be satisfied by everyone', () => {
        const { fixture, host, grant, element } = render(WithElse);
        grant('a.create');
        host.codes.set([]);
        host.mode.set('all');
        fixture.detectChanges();

        expect(element.querySelector('erp-probe')).toBeNull();
      });
    });

    describe('what is on screen', () => {
      it('is left alone when a change of permissions does not change the answer', () => {
        const { grant } = render(WithElse);

        grant('a.create');
        expect(created).toBe(1);

        grant('a.create', 'b.view');
        grant('a.create', 'c.view', 'd.view');

        expect(created).toBe(1);
        expect(destroyed).toBe(0);
      });

      it('is left alone when the code changes to another that is also allowed', () => {
        const { fixture, host, grant } = render(WithElse);
        grant('a.create', 'b.create');
        expect(created).toBe(1);

        host.codes.set('b.create');
        fixture.detectChanges();

        expect(created).toBe(1);
        expect(destroyed).toBe(0);
      });

      it('is taken away with the page', () => {
        const { fixture, grant } = render(WithElse);
        grant('a.create');

        fixture.destroy();

        expect(destroyed).toBe(1);
      });
    });
  });

  describe('accessibility', () => {
    beforeEach(() => {
      TestBed.configureTestingModule({ providers: [CHECKER] });
    });

    it('has no violations with the content shown, or with what is shown instead', async () => {
      const { grant, element } = render(WithElse);

      await expectNoAxeViolations(element);

      grant('a.create');
      await expectNoAxeViolations(element);
    });
  });

  describe('without a checker from the application', () => {
    it('lets everyone see, as the library does on its own (the UI kit, the tests, the login page)', () => {
      const { section } = render(WithoutElse);

      expect(section().querySelector('.content')).not.toBeNull();
    });
  });
});
