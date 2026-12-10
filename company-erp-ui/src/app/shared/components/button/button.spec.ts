import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { PERMISSION_CHECKER, PERMISSION_DENIED_BEHAVIOR, type DeniedBehavior } from '../../permissions/permission';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import type { IconName } from '../icon/icons';
import { Button, type ButtonSize, type ButtonType, type ButtonVariant } from './button';

@Component({
  imports: [Button],
  template: `
    <form (submit)="$event.preventDefault(); submits.update((n) => n + 1)">
      <erp-button
        [variant]="variant()"
        [size]="size()"
        [type]="type()"
        [disabled]="disabled()"
        [loading]="loading()"
        [icon]="icon()"
        [iconPosition]="iconPosition()"
        [iconOnly]="iconOnly()"
        [label]="label()"
        [pressed]="pressed()"
        [permission]="permission()"
        [whenDenied]="whenDenied()"
        [truncate]="truncate()"
        (action)="presses.update((n) => n + 1)"
        >Save changes</erp-button
      >
    </form>
  `,
})
class Host {
  readonly variant = signal<ButtonVariant>('secondary');
  readonly size = signal<ButtonSize>('md');
  readonly type = signal<ButtonType>('button');
  readonly disabled = signal(false);
  readonly loading = signal(false);
  readonly icon = signal<IconName | undefined>(undefined);
  readonly iconPosition = signal<'start' | 'end'>('start');
  readonly iconOnly = signal(false);
  readonly label = signal<string | undefined>(undefined);
  readonly pressed = signal<boolean | undefined>(undefined);
  readonly permission = signal<string | undefined>(undefined);
  readonly whenDenied = signal<DeniedBehavior | undefined>(undefined);
  readonly truncate = signal(false);

  readonly presses = signal(0);
  readonly submits = signal(0);
}

describe('Button', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const get = () => element.querySelector('button') as HTMLButtonElement;
    const update = () => fixture.detectChanges();
    // What a click on the button would do to anything listening above it, such as a toolbar or a menu that closes on click.
    const bubbled = vi.fn();
    element.addEventListener('click', bubbled);
    return { fixture, host: fixture.componentInstance, element, button: get, update, bubbled };
  }

  describe('basics', () => {
    it('shows its content in a native button that does not submit by default', () => {
      const { button } = render();

      expect(button().textContent?.trim()).toBe('Save changes');
      expect(button().type).toBe('button');
    });

    it('reflects variant and size', () => {
      const { host, button, update } = render();
      expect([button().dataset['variant'], button().dataset['size']]).toEqual(['secondary', 'md']);

      host.variant.set('danger');
      host.size.set('lg');
      update();

      expect([button().dataset['variant'], button().dataset['size']]).toEqual(['danger', 'lg']);
    });

    it('emits (action) when pressed', () => {
      const { host, button } = render();

      button().click();
      button().click();

      expect(host.presses()).toBe(2);
    });

    it('shows an icon before the label, or after it', () => {
      const { host, button, update } = render();
      host.icon.set('save');
      update();

      expect(button().querySelector('erp-icon')).not.toBeNull();
      expect(button().hasAttribute('data-icon-end')).toBe(false);

      host.iconPosition.set('end');
      update();
      expect(button().hasAttribute('data-icon-end')).toBe(true);
    });

    it('may be told to give way in a narrow place: the host says so, and the whole text stays in the page', () => {
      const { host, element, button, update } = render();
      const hostElement = element.querySelector('erp-button') as HTMLElement;
      expect(hostElement.hasAttribute('data-truncate')).toBe(false);

      host.truncate.set(true);
      update();

      // The cut is drawn by the style sheet (layout is not computed here, and is proved in the browser by the responsive test), not by shortening the text.
      expect(hostElement.hasAttribute('data-truncate')).toBe(true);
      expect(button().textContent?.trim()).toBe('Save changes');
    });

    it('can be a toggle that reports whether it is on', () => {
      const { host, button, update } = render();
      expect(button().hasAttribute('aria-pressed')).toBe(false);

      host.pressed.set(false);
      update();
      expect(button().getAttribute('aria-pressed')).toBe('false');

      host.pressed.set(true);
      update();
      expect(button().getAttribute('aria-pressed')).toBe('true');
    });
  });

  describe('icon only', () => {
    it('shows just the icon and is named by its label', () => {
      const { host, button, update } = render();
      host.icon.set('pencil');
      host.iconOnly.set(true);
      host.label.set('Edit company');
      update();

      expect(button().querySelector('erp-icon')).not.toBeNull();
      expect(button().querySelector('.label')).toBeNull();
      expect(button().getAttribute('aria-label')).toBe('Edit company');
      expect(button().hasAttribute('data-icon-only')).toBe(true);
    });
  });

  describe('disabled', () => {
    it('is natively disabled and does nothing when pressed', () => {
      const { host, button, update } = render();
      host.disabled.set(true);
      update();

      button().click();

      expect(button().disabled).toBe(true);
      expect(host.presses()).toBe(0);
    });
  });

  describe('loading', () => {
    it('keeps focus and its label, shows a spinner and says it is busy', () => {
      const { host, button, update } = render();
      host.loading.set(true);
      update();

      expect(button().disabled).toBe(false);
      expect(button().getAttribute('aria-busy')).toBe('true');
      expect(button().getAttribute('aria-disabled')).toBe('true');
      expect(button().querySelector('erp-spinner')).not.toBeNull();
      expect(button().textContent).toContain('Save changes');
    });

    it('does nothing when pressed again: no action, no bubbling click', () => {
      const { host, button, update, bubbled } = render();
      host.loading.set(true);
      update();

      button().click();

      expect(host.presses()).toBe(0);
      expect(bubbled).not.toHaveBeenCalled();
    });

    it('does not submit the form it is in', () => {
      const { host, button, update } = render();
      host.type.set('submit');
      update();

      button().click();
      expect(host.submits()).toBe(1);

      host.loading.set(true);
      update();
      button().click();
      expect(host.submits()).toBe(1);
    });

    it('does not lose the spinner\'s decoration status: the busy state is on the button, not announced twice', () => {
      const { host, button, update } = render();
      host.loading.set(true);
      update();

      const spinner = button().querySelector('erp-spinner') as HTMLElement;
      expect(spinner.getAttribute('aria-hidden')).toBe('true');
    });
  });

  describe('permission', () => {
    const allowed = signal(false);

    function renderWithChecker(behavior?: DeniedBehavior) {
      allowed.set(false);
      TestBed.configureTestingModule({
        providers: [
          { provide: PERMISSION_CHECKER, useValue: { can: (permission: string) => permission === 'open' || allowed() } },
          ...(behavior ? [{ provide: PERMISSION_DENIED_BEHAVIOR, useValue: behavior }] : []),
        ],
      });
      const view = render();
      view.host.permission.set('company.delete');
      view.update();
      return view;
    }

    it('is shown as usual when there is no permission to check', () => {
      const { button } = render();

      expect(button()).not.toBeNull();
    });

    it('is shown when the user has the permission', () => {
      const { host, button, update } = renderWithChecker();
      host.permission.set('open');
      update();

      expect(button()).not.toBeNull();
    });

    it('is hidden when the user lacks it (the default policy)', () => {
      const { element, button } = renderWithChecker();

      expect(button()).toBeNull();
      expect(element.querySelector('erp-button')?.hasAttribute('hidden')).toBe(true);
    });

    it('appears and disappears live as the permission changes', () => {
      const { fixture, button } = renderWithChecker();
      expect(button()).toBeNull();

      allowed.set(true);
      fixture.detectChanges();
      expect(button()).not.toBeNull();

      allowed.set(false);
      fixture.detectChanges();
      expect(button()).toBeNull();
    });

    it('can be shown but inert instead, with the reason available to screen readers and on hover', () => {
      const { host, button, update } = renderWithChecker();
      host.whenDenied.set('disable');
      update();

      expect(button()).not.toBeNull();
      expect(button().getAttribute('aria-disabled')).toBe('true');
      expect(button().title).toBe(DEFAULT_UI_TEXT.noPermission);

      const hint = button().getAttribute('aria-describedby') as string;
      expect(button().querySelector(`#${hint}`)?.textContent).toBe(DEFAULT_UI_TEXT.noPermission);
    });

    it('does nothing when an inert button is pressed', () => {
      const { host, button, update, bubbled } = renderWithChecker();
      host.whenDenied.set('disable');
      host.type.set('submit');
      update();

      button().click();

      expect(host.presses()).toBe(0);
      expect(host.submits()).toBe(0);
      expect(bubbled).not.toHaveBeenCalled();
    });

    it('follows the application-wide policy when the button does not say', () => {
      const { button } = renderWithChecker('disable');

      expect(button()).not.toBeNull();
      expect(button().getAttribute('aria-disabled')).toBe('true');
    });

    it('lets a single button override the application-wide policy', () => {
      const { host, button, update } = renderWithChecker('disable');
      host.whenDenied.set('hide');
      update();

      expect(button()).toBeNull();
    });
  });

  describe('accessibility', () => {
    it.each<[string, (host: Host) => void]>([
      ['the default button', () => undefined],
      ['with an icon', (host) => host.icon.set('save')],
      ['icon only, with a label', (host) => (host.icon.set('pencil'), host.iconOnly.set(true), host.label.set('Edit'))],
      ['disabled', (host) => host.disabled.set(true)],
      ['loading', (host) => host.loading.set(true)],
      ['a toggle that is on', (host) => host.pressed.set(true)],
      ['every variant is covered below', () => undefined],
    ])('%s has no axe violations', async (_, arrange) => {
      const { fixture, host, update } = render();
      arrange(host);
      update();

      await expectNoAxeViolations(fixture.nativeElement);
    });

    it.each<ButtonVariant>(['primary', 'secondary', 'ghost', 'danger', 'success'])('the %s variant has no axe violations', async (variant) => {
      const { fixture, host, update } = render();
      host.variant.set(variant);
      update();

      await expectNoAxeViolations(fixture.nativeElement);
    });
  });
});
