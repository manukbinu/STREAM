import { TestBed } from '@angular/core/testing';
import { ModalService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitOverlaysSection } from './overlays-section';

describe('KitOverlaysSection', () => {
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(KitOverlaysSection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const demo = (name: string) => [...element.querySelectorAll<HTMLButtonElement>('.demos__item button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;
    return { fixture, element, demo, result: () => element.querySelector('.label[aria-live]')?.textContent?.trim() };
  }

  const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const drawer = () => overlay().querySelector<HTMLElement>('erp-drawer .panel');

  beforeEach(() => {
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    await settle();
    // A drawer that a test left open is closed through its own button.
    overlay()?.querySelector<HTMLButtonElement>('erp-drawer .close button')?.click();
    await settle();
    vi.restoreAllMocks();
  });

  it('has a card for the drawer, after the others', async () => {
    const { element } = await render();

    const titles = [...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim());
    expect(titles.at(-1)).toBe('Drawer');
    expect(titles).toContain('Select');
    expect(titles).toContain('Popover');
  });

  describe('the drawer demonstrations', () => {
    it.each([
      ['From the end', 'end', 'md'],
      ['From the start', 'start', 'sm'],
      ['From the bottom', 'bottom', 'md'],
      ['Large', 'end', 'lg'],
      ['Full width', 'end', 'full'],
    ])('opens %s as a sheet from the %s at size %s', async (name, side, size) => {
      const { demo } = await render();

      demo(name).click();
      await settle();

      expect(drawer()?.dataset['side']).toBe(side);
      expect(drawer()?.dataset['size']).toBe(size);
    });

    it('has a form in it, and a footer, and focus on the first field', async () => {
      const { demo } = await render();

      demo('From the end').click();
      await settle();

      expect(overlay().querySelector('erp-drawer erp-text-input')).not.toBeNull();
      expect(overlay().querySelector('erp-drawer .footer')?.textContent).toContain('Apply');
      expect(document.activeElement).toBe(overlay().querySelector('erp-drawer input'));
    });

    it('says how it was closed, and gives focus back to its button', async () => {
      const { demo, result, fixture } = await render();
      demo('From the end').focus(); // a press puts the focus on the button; a click made by a test does not
      demo('From the end').click();
      await settle();

      (overlay().querySelector('erp-drawer .footer .button[data-variant="primary"]') as HTMLButtonElement).click();
      await settle();
      fixture.detectChanges();

      expect(drawer()).toBeNull();
      expect(result()).toContain('From the end: closed with "applied".');
      expect(document.activeElement).toBe(demo('From the end'));
    });

    it('says it was dismissed when Escape closes it', async () => {
      const { demo, result, fixture } = await render();
      demo('From the start').click();
      await settle();

      (document.activeElement as HTMLElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
      await settle();
      fixture.detectChanges();

      expect(drawer()).toBeNull();
      expect(result()).toContain('From the start: dismissed, nothing applied.');
    });

    it('opens a list above the drawer, and Escape closes the list before the drawer', async () => {
      const { demo } = await render();
      demo('From the end').click();
      await settle();

      const statuses = [...overlay().querySelectorAll<HTMLElement>('erp-multi-select')].find((field) => field.textContent?.includes('Statuses')) as HTMLElement;
      const trigger = statuses.querySelector('.trigger') as HTMLButtonElement;
      trigger.focus();
      trigger.click();
      await settle();
      expect(overlay().querySelector('[role="listbox"]')).not.toBeNull();

      trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
      await settle();
      expect(overlay().querySelector('[role="listbox"]')).toBeNull();
      expect(drawer()).not.toBeNull();
    });

    it('asks a question from the drawer as a modal over it, and the drawer is still there after "no"', async () => {
      const { demo } = await render();
      demo('Ask a question').click();
      await settle();

      ([...overlay().querySelectorAll<HTMLButtonElement>('erp-drawer button')].find((button) => button.textContent?.includes('Reset everything')) as HTMLButtonElement).click();
      await settle();
      expect(overlay().querySelector('erp-modal')).not.toBeNull();

      ([...overlay().querySelectorAll<HTMLButtonElement>('erp-modal button')].find((button) => button.textContent?.trim() === 'Keep them') as HTMLButtonElement).click();
      await settle();

      expect(overlay().querySelector('erp-modal')).toBeNull();
      expect(drawer()).not.toBeNull();
    });

    it('refuses a drawer from inside a modal, and says why', async () => {
      const { demo } = await render();
      demo('From inside a modal').click();
      await settle();

      ([...overlay().querySelectorAll<HTMLButtonElement>('erp-modal button')].find((button) => button.textContent?.includes('Open a drawer from here')) as HTMLButtonElement).click();
      await settle();

      expect(drawer()).toBeNull();
      expect(overlay().querySelector('erp-modal erp-alert')?.textContent).toContain('A drawer cannot be opened over a modal');
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations with a drawer open', async () => {
    const { demo } = await render();
    demo('From the end').click();
    await settle();

    await expectNoAxeViolations(document.body);
  });
});
