import { TestBed } from '@angular/core/testing';
import { ModalService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitFormsSection } from './forms-section';

describe('KitFormsSection', () => {
  const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const dialogs = () => [...overlay().querySelectorAll('[role="dialog"]')];

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(KitFormsSection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const demo = (name: string) => [...element.querySelectorAll<HTMLButtonElement>('.flows__item button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;
    return { fixture, element, demo, result: () => element.querySelector('.result')?.textContent?.trim() };
  }

  const inOverlay = (label: string) => {
    const labelled = [...overlay().querySelectorAll<HTMLLabelElement>('label')].find((candidate) => candidate.textContent?.trim().startsWith(label));
    return overlay().querySelector(`#${labelled?.htmlFor}`) as HTMLInputElement;
  };
  const type = async (label: string, text: string) => {
    const field = inOverlay(label);
    field.value = text;
    field.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
  };
  const footer = (label: string) => [...overlay().querySelectorAll<HTMLButtonElement>('.footer button')].find((button) => (button.getAttribute('aria-label') ?? button.textContent)?.trim() === label) as HTMLButtonElement;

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

  it('has a card for every component of the group', async () => {
    const { element } = await render();

    expect([...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim())).toEqual([
      'Text input',
      'Password input',
      'Checkbox',
      'Segmented control',
      'Radio group',
      'Text area',
      'Form layout',
      'Form modal',
    ]);
  });

  it('shows what is wrong with the fields it says are wrong, including what the server said, as a form does after Save', async () => {
    const { element } = await render();

    const messages = [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim());
    expect(messages).toContain('Billing name is required.');
    expect(messages).toContain('That username is taken.');
    expect(messages).toContain('Confirm password is required.');
  });

  it('shows a read-only field of every kind as flat text', async () => {
    const { element } = await render();

    const values = [...element.querySelectorAll('.field[data-readonly] .value')].map((value) => value.textContent?.replace(/\s+/g, ' ').trim());
    expect(values).toEqual(expect.arrayContaining(['United Arab Emirates', 'Match my device', 'Email', 'Rose']));
  });

  it('follows a two-way bound segmented control and radio group', async () => {
    const { fixture, element } = await render();
    const hint = (label: string) =>
      [...element.querySelectorAll('.hint')].map((candidate) => candidate.textContent).find((text) => text?.startsWith(label));
    expect(hint('Chosen: dark')).toBeDefined();

    const light = [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')].find((radio) => radio.textContent?.trim() === 'Light') as HTMLButtonElement;
    light.click();
    fixture.detectChanges();

    expect(hint('Chosen: light')).toBeDefined();
  });

  describe('the form modal demonstrations', () => {
    it('opens each in a modal, with a form of fields in sections', async () => {
      const { demo } = await render();

      for (const name of ['Add company', 'The server refuses', 'The server is away', 'Save and New', 'A small one', 'Edit company', 'View company']) {
        demo(name).click();
        await settle();
        expect(dialogs()).toHaveLength(1);
        expect(overlay().querySelector('erp-form-section')).not.toBeNull();
        TestBed.inject(ModalService).closeAll();
        await settle();
      }
    });

    it('saves in a moment, and says so', async () => {
      vi.useFakeTimers();
      const { fixture, demo, result } = await render();
      demo('Add company').click();
      await settle();
      await type('Company name', 'Northwind Trading');
      await type('Code', 'NWT');

      footer('Save').click();
      await vi.advanceTimersByTimeAsync(1000);
      vi.useRealTimers();
      await settle();
      fixture.detectChanges();

      expect(dialogs()).toHaveLength(0);
      expect(result()).toContain('closed with "Northwind Trading"');
    });

    it('refuses the first save, with the code beside its field and the rest in an alert, and takes the second', async () => {
      vi.useFakeTimers();
      const { fixture, demo, result } = await render();
      demo('The server refuses').click();
      await settle();
      await type('Company name', 'Northwind Trading');
      await type('Code', 'nwt');

      footer('Save').click();
      await vi.advanceTimersByTimeAsync(1000);
      await settle();

      expect([...overlay().querySelectorAll('.body .error')].map((error) => error.textContent?.trim())).toEqual(['The code NWT is already used by another company.']);
      expect(overlay().querySelector('.body erp-alert')?.textContent).toContain('The tax number is not registered.');
      expect(dialogs()).toHaveLength(1);

      await type('Code', 'nwt2');
      footer('Save').click();
      await vi.advanceTimersByTimeAsync(1000);
      vi.useRealTimers();
      await settle();
      fixture.detectChanges();

      expect(dialogs()).toHaveLength(0);
      expect(result()).toContain('closed with');
    });

    it('says only a message when the server is away', async () => {
      vi.useFakeTimers();
      const { demo } = await render();
      demo('The server is away').click();
      await settle();
      await type('Company name', 'Northwind Trading');
      await type('Code', 'NWT');

      footer('Save').click();
      await vi.advanceTimersByTimeAsync(1000);
      await settle();

      expect(overlay().querySelector('.body erp-alert')?.textContent).toContain('did not answer');
      expect(overlay().querySelectorAll('.body .error')).toHaveLength(0);
      expect(dialogs()).toHaveLength(1);
    });

    it('Save and New keeps the country and starts over', async () => {
      vi.useFakeTimers();
      const { demo } = await render();
      demo('Save and New').click();
      await settle();
      await type('Company name', 'Northwind Trading');
      await type('Code', 'NWT');

      footer('Save and New').click();
      await vi.advanceTimersByTimeAsync(1000);
      vi.useRealTimers();
      await settle();

      expect(dialogs()).toHaveLength(1);
      expect(inOverlay('Company name').value).toBe('');
      expect(overlay().querySelector('[role="radio"][aria-checked="true"]')?.textContent?.trim()).toBe('India');
    });

    it('shows a record, and Edit opens the same record for editing', async () => {
      const { demo } = await render();
      demo('View company').click();
      await settle();
      expect(overlay().querySelector('input:not([type="checkbox"]), textarea')).toBeNull();

      footer('Edit').click();
      await settle();
      await vi.waitFor(() => expect(overlay().querySelector('.title')?.textContent?.trim()).toBe('Edit company'));

      expect(inOverlay('Company name').value).toBe('Northwind Trading');
    });
  });

  it('has no accessibility violations (colour contrast is audited on the tokens and in the browser)', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
