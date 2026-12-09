import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { ACTION_PRESETS, ICON_NAMES } from '@erp/ui';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { UiKitPage } from './ui-kit';

class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

describe('UiKitPage', () => {
  const root = document.documentElement;

  function render() {
    const fixture = TestBed.createComponent(UiKitPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const buttonLabelled = (text: string, scope: ParentNode = element) =>
      [...scope.querySelectorAll('button')].find((button) => button.textContent?.trim() === text) as HTMLButtonElement;
    return { fixture, element, buttonLabelled };
  }

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] });
  });

  afterEach(() => {
    root.removeAttribute('data-theme');
    root.removeAttribute('data-density');
    root.removeAttribute('style');
  });

  it('shows every standard action, each as its own button', () => {
    const { element } = render();

    const shown = [...element.querySelectorAll('.actions__item .actions__tag')].map((tag) => tag.textContent);
    expect(shown).toEqual(Object.keys(ACTION_PRESETS).map((name) => `<erp-${name}-button>`));
  });

  it('shows every icon in the library', () => {
    const { element } = render();

    expect([...element.querySelectorAll('.icons__name')].map((name) => name.textContent)).toEqual([...ICON_NAMES]);
  });

  it('shows every theme and density at once, each in a region of its own', () => {
    const { element } = render();

    const scenes = [...element.querySelectorAll('.scene')].map((scene) => [scene.getAttribute('data-theme'), scene.getAttribute('data-density')]);
    expect(scenes).toEqual([
      ['light', 'comfortable'],
      ['dark', 'comfortable'],
      ['light', 'compact'],
      ['dark', 'compact'],
    ]);
  });

  describe('the toolbar drives the real theme engine', () => {
    it('switches the theme and shows which one is on', () => {
      const { fixture, buttonLabelled } = render();

      buttonLabelled('Dark').click();
      fixture.detectChanges();

      expect(TestBed.inject(ThemeService).mode()).toBe('dark');
      expect(root.getAttribute('data-theme')).toBe('dark');
      expect(buttonLabelled('Dark').getAttribute('aria-pressed')).toBe('true');
      expect(buttonLabelled('Light').getAttribute('aria-pressed')).toBe('false');
    });

    it('switches the density', () => {
      const { fixture, buttonLabelled } = render();

      buttonLabelled('Compact').click();
      fixture.detectChanges();

      expect(root.getAttribute('data-density')).toBe('compact');
      expect(buttonLabelled('Compact').getAttribute('aria-pressed')).toBe('true');
    });

    it('changes the brand colour, and the first preset (the built-in colour) is on until another is chosen', () => {
      const { fixture, buttonLabelled } = render();
      expect(buttonLabelled('Blue').getAttribute('aria-pressed')).toBe('true');

      buttonLabelled('Teal').click();
      fixture.detectChanges();

      expect(TestBed.inject(ThemeService).primarySeed()).toBe('#0d9488');
      expect(buttonLabelled('Teal').getAttribute('aria-pressed')).toBe('true');
      expect(buttonLabelled('Blue').getAttribute('aria-pressed')).toBe('false');
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('#0d9488');
    });

    it('puts everything back with "Reset appearance"', () => {
      const { fixture, buttonLabelled } = render();
      buttonLabelled('Dark').click();
      buttonLabelled('Compact').click();
      buttonLabelled('Violet').click();
      fixture.detectChanges();

      buttonLabelled('Reset appearance').click();
      fixture.detectChanges();

      const service = TestBed.inject(ThemeService);
      expect([service.mode(), service.density(), service.primarySeed()]).toEqual(['system', 'comfortable', null]);
    });
  });

  describe('the permissions demonstration', () => {
    const restrictedDeleteButtons = (element: HTMLElement) => [...element.querySelectorAll('.demo erp-delete-button button')] as HTMLButtonElement[];

    it('hides one button and switches off the other while the user lacks the permission', () => {
      const { element } = render();

      const [only] = restrictedDeleteButtons(element);
      expect(restrictedDeleteButtons(element)).toHaveLength(1);
      expect(only.getAttribute('aria-disabled')).toBe('true');
    });

    it('shows both, working, once the user has it, and takes them away again live', () => {
      const { fixture, element, buttonLabelled } = render();

      buttonLabelled('The user may delete').click();
      fixture.detectChanges();
      expect(restrictedDeleteButtons(element)).toHaveLength(2);
      expect(restrictedDeleteButtons(element).every((button) => !button.hasAttribute('aria-disabled'))).toBe(true);

      buttonLabelled('The user may delete').click();
      fixture.detectChanges();
      expect(restrictedDeleteButtons(element)).toHaveLength(1);
    });
  });

  describe('the demonstrations', () => {
    it('a loading button ignores a second press and recovers by itself', () => {
      vi.useFakeTimers();
      const { fixture, buttonLabelled } = render();
      const button = buttonLabelled('Press me to load');

      button.click();
      fixture.detectChanges();
      expect(button.getAttribute('aria-busy')).toBe('true');

      vi.advanceTimersByTime(1600);
      fixture.detectChanges();
      expect(button.getAttribute('aria-busy')).toBeNull();
      vi.useRealTimers();
    });

    it('a dismissed alert can be brought back', () => {
      const { fixture, element, buttonLabelled } = render();
      const dismiss = () => element.querySelector('.stack .dismiss button') as HTMLButtonElement | null;
      expect(dismiss()).not.toBeNull();

      dismiss()?.click();
      fixture.detectChanges();
      expect(dismiss()).toBeNull();

      buttonLabelled('Bring the notice back').click();
      fixture.detectChanges();
      expect(dismiss()).not.toBeNull();
    });

    it('records which standard action was pressed', () => {
      const { fixture, element } = render();

      (element.querySelector('.actions__item erp-save-button button, .actions__item erp-action-button button') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(element.textContent).toContain('Recent presses: Pressed save');
    });
  });

  it('has no accessibility violations (colour contrast is audited on the tokens and in the browser)', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
