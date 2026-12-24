import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { ACTION_PRESETS, ICON_NAMES, ModalService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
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
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] });
  });

  afterEach(() => {
    root.removeAttribute('data-theme');
    root.removeAttribute('data-density');
    root.removeAttribute('data-effects');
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

    it('switches the effects level and shows which one is on', () => {
      const { fixture, buttonLabelled } = render();
      expect(buttonLabelled('Full effects').getAttribute('aria-pressed')).toBe('true');

      buttonLabelled('Off').click();
      fixture.detectChanges();

      expect(TestBed.inject(ThemeService).effects()).toBe('off');
      expect(root.getAttribute('data-effects')).toBe('off');
      expect(buttonLabelled('Off').getAttribute('aria-pressed')).toBe('true');
      expect(buttonLabelled('Full effects').getAttribute('aria-pressed')).toBe('false');

      buttonLabelled('Reduced').click();
      fixture.detectChanges();
      expect(root.getAttribute('data-effects')).toBe('reduced');
    });

    it('changes the brand colour, and the first preset (the built-in colour) is on until another is chosen', () => {
      const { fixture, buttonLabelled } = render();
      expect(buttonLabelled('Blue').getAttribute('aria-pressed')).toBe('true');

      buttonLabelled('Teal').click();
      fixture.detectChanges();

      expect(TestBed.inject(ThemeService).primarySeed()).toBe('#0d9488');
      expect(buttonLabelled('Teal').getAttribute('aria-pressed')).toBe('true');
      expect(buttonLabelled('Blue').getAttribute('aria-pressed')).toBe('false');
      // Not the raw seed: it is moved just far enough to stand out from the surface (the theme specs pin the exact tones).
      expect(root.style.getPropertyValue('--erp-seed-primary-light-fill')).toMatch(/^#[0-9a-f]{6}$/);
    });

    it('puts everything back with "Reset appearance"', () => {
      const { fixture, buttonLabelled } = render();
      buttonLabelled('Dark').click();
      buttonLabelled('Compact').click();
      buttonLabelled('Off').click();
      buttonLabelled('Violet').click();
      fixture.detectChanges();

      buttonLabelled('Reset appearance').click();
      fixture.detectChanges();

      const service = TestBed.inject(ThemeService);
      expect([service.mode(), service.density(), service.effects(), service.primarySeed()]).toEqual(['light', 'comfortable', 'full', null]);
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

  it('shows the three levels of depth, and the skeletons', () => {
    const { element } = render();

    expect([...element.querySelectorAll('.depth__sample .depth__name, .depth__glass .depth__name')].map((name) => name.textContent)).toEqual([
      'Glass',
      'Raised',
      'Inset',
      'Flat',
    ]);
    expect(element.querySelectorAll('.skeletons erp-skeleton').length).toBeGreaterThanOrEqual(3);
    expect(element.querySelector('.skeletons')?.getAttribute('aria-busy')).toBe('true');
  });

  describe('the modal demonstrations', () => {
    const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
    const dialogs = () => [...overlay().querySelectorAll('[role="dialog"], [role="alertdialog"]')];
    const panel = () => overlay().querySelector('.panel') as HTMLElement;
    const overlayButton = (label: string) => [...overlay().querySelectorAll('button')].find((button) => button.textContent?.trim() === label) as HTMLButtonElement;

    async function settle() {
      for (let round = 0; round < 10; round++) {
        TestBed.tick();
        await Promise.resolve();
      }
    }

    beforeEach(() => {
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
    });

    afterEach(async () => {
      vi.useRealTimers();
      TestBed.inject(ModalService).closeAll();
      await settle();
      vi.restoreAllMocks();
    });

    /** The Modals card alone: the overlays section has demonstrations of its own (the drawers) with some of the same names. */
    const modalCard = (element: HTMLElement) => element.querySelector('erp-card[heading="Modals"]') as HTMLElement;

    async function open(name: string) {
      const view = render();
      view.buttonLabelled(name, modalCard(view.element)).click();
      await settle();
      return view;
    }

    it('has a demonstration for each size and each flow', () => {
      const { element } = render();

      expect([...modalCard(element).querySelectorAll('.demos__item button')].map((button) => button.textContent?.trim())).toEqual([
        'Small',
        'Medium',
        'Large',
        'Extra large',
        'Full screen',
        'Scrolling body',
        'Save and New',
        'View',
        'Edit',
        'A modal over a modal',
        'Ask a question',
        'Ask about a deletion',
        'Ask about several things',
      ]);
    });

    it.each([
      ['Small', 'sm'],
      ['Medium', 'md'],
      ['Large', 'lg'],
      ['Extra large', 'xl'],
      ['Full screen', 'fullscreen'],
      ['Scrolling body', 'md'],
    ])('opens "%s" at the size its content asks for: %s', async (name, size) => {
      await open(name);

      expect(dialogs()).toHaveLength(1);
      expect(panel().dataset['size']).toBe(size);
    });

    it('puts focus in the first field of a form', async () => {
      await open('Small');
      expect(document.activeElement?.getAttribute('role')).toBe('textbox');
      expect(document.activeElement?.closest('erp-demo-form')).not.toBeNull();
    });

    it('closes without asking when nothing was typed, and says it was dismissed', async () => {
      const { element, fixture } = await open('Medium');

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle();
      fixture.detectChanges();

      expect(dialogs()).toHaveLength(0);
      expect(element.textContent).toContain('Medium: dismissed, nothing saved.');
    });

    it('asks before closing once something was typed', async () => {
      await open('Medium');
      const field = overlay().querySelector('.well') as HTMLElement;
      field.textContent = 'Acme';
      field.dispatchEvent(new InputEvent('input', { bubbles: true }));

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle();

      expect(overlay().querySelector('[role="alertdialog"]')).not.toBeNull();
      expect(dialogs()).toHaveLength(2);
    });

    it('saves: the button shows it is busy, closing is refused meanwhile, and then it closes with its result', async () => {
      vi.useFakeTimers();
      const { element, fixture } = await open('Medium');

      overlayButton('Save').click();
      await settle();
      expect(overlayButton('Save').getAttribute('aria-busy')).toBe('true');

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle();
      expect(dialogs()).toHaveLength(1);

      await vi.advanceTimersByTimeAsync(900);
      vi.useRealTimers();
      await settle();
      fixture.detectChanges();

      expect(dialogs()).toHaveLength(0);
      expect(element.textContent).toContain('Medium: closed with "saved".');
    });

    it('Save and New saves, empties the form and keeps the modal open', async () => {
      vi.useFakeTimers();
      await open('Save and New');
      const field = overlay().querySelector('.well') as HTMLElement;
      field.textContent = 'Initech';
      field.dispatchEvent(new InputEvent('input', { bubbles: true }));

      overlayButton('Save and New').click();
      await vi.advanceTimersByTimeAsync(900);
      vi.useRealTimers();
      await settle();

      expect(dialogs()).toHaveLength(1);
      expect((overlay().querySelector('.well') as HTMLElement).textContent).toBe('');
      expect(document.activeElement).toBe(overlay().querySelector('.well'));
    });

    it('offers Save and New only where it was asked for', async () => {
      await open('Medium');
      expect(overlayButton('Save and New')).toBeUndefined();
    });

    it('shows a record read-only, with its code and status, and Edit opens it for editing', async () => {
      await open('View');
      expect(overlay().querySelector('.well')).toBeNull();
      expect(overlay().querySelector('.record')?.textContent?.trim()).toBe('NWT');
      expect(overlay().querySelector('.status')?.textContent?.trim()).toBe('Active');

      overlayButton('Edit').click();
      await settle();
      await vi.waitFor(() => expect(overlay().querySelector('.title')?.textContent?.trim()).toBe('Edit company'));

      expect([...overlay().querySelectorAll('.well')].slice(0, 2).map((well) => well.textContent)).toEqual(['Northwind Trading', 'NWT']);
      expect(dialogs()).toHaveLength(1);
    });

    it('opens a second modal from the first, which makes the first inert', async () => {
      await open('A modal over a modal');
      overlayButton('Open a second modal from here').click();
      await settle();

      const modals = [...overlay().querySelectorAll('erp-modal')];
      expect(modals).toHaveLength(2);
      expect(modals[0].hasAttribute('inert')).toBe(true);
      expect(modals[1].hasAttribute('inert')).toBe(false);
    });

    it.each([
      ['Ask a question', 'Publish', 'yes'],
      ['Ask a question', 'Not yet', 'no'],
      ['Ask about a deletion', 'Delete', 'yes'],
      ['Ask about a deletion', 'Keep it', 'no'],
    ])('"%s": pressing "%s" reports %s', async (name, answer, expected) => {
      const { element, fixture } = await open(name);
      expect(overlay().querySelector('[role="alertdialog"]')).not.toBeNull();

      overlayButton(answer).click();
      await settle();
      fixture.detectChanges();

      expect(element.textContent).toContain(`${name}: the answer was ${expected}.`);
      expect(dialogs()).toHaveLength(0);
    });

    it('a question about a deletion starts with the safe answer focused', async () => {
      await open('Ask about a deletion');

      expect(document.activeElement?.textContent?.trim()).toBe('Keep it');
    });

    it('has no accessibility violations with a modal open', async () => {
      await open('Large');

      await expectNoAxeViolations(overlay());
    });
  });

  // Axe reads the whole page, which has grown with every group of the library: more than the default five seconds of a test.
  it('has no accessibility violations (colour contrast is audited on the tokens and in the browser)', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  }, 30_000);
});
