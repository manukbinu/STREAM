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
      'Switch',
      'File upload',
      'Segmented control',
      'Radio group',
      'Text area',
      'Multi-select',
      'Lookup',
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

  it('has single radio buttons that are one group, and follow the same choice as the list', async () => {
    const { fixture, element } = await render();
    const singles = () => [...element.querySelectorAll<HTMLInputElement>('erp-radio input')];
    expect(singles().map((radio) => [radio.name, radio.checked])).toEqual([
      ['kit-radio', false],
      ['kit-radio', true],
      ['kit-radio', false],
      ['kit-radio', false],
    ]);

    singles()[0].click();
    fixture.detectChanges();

    expect(singles().map((radio) => radio.checked)).toEqual([true, false, false, false]);
    expect([...element.querySelectorAll('.hint')].map((hint) => hint.textContent)).toContain('Chosen: email');
  });

  describe('the multi-select demonstrations', () => {
    const chipsOf = (element: HTMLElement, label: string) => {
      const field = [...element.querySelectorAll('erp-multi-select')].find((candidate) => candidate.querySelector('label')?.textContent?.trim().startsWith(label));
      return [...(field?.querySelectorAll('.chip .label') ?? [])].map((chip) => chip.textContent?.trim());
    };

    it('shows what is chosen as chips, in the order of the options', async () => {
      const { element } = await render();

      expect(chipsOf(element, 'Roles, some chosen')).toEqual(['Administrator', 'Accountant']);
    });

    it('keeps a role that no option has, as it is, and says nothing of a role that cannot be changed except by its chip having no way out', async () => {
      const { element } = await render();

      expect(chipsOf(element, 'A role that has since been deleted')).toEqual(['Purchasing officer', '99']);
      const locked = [...element.querySelectorAll('erp-multi-select')].find((candidate) => candidate.querySelector('label')?.textContent?.includes('cannot be changed'));
      expect(locked?.querySelector('.chip[data-locked] .remove')?.hasAttribute('disabled')).toBe(true);
    });

    it('says what is wrong with the ones that are said to be wrong, including what the server said', async () => {
      const { element } = await render();

      const messages = [...element.querySelectorAll('erp-multi-select .error')].map((error) => error.textContent?.trim());
      expect(messages).toContain('Roles, left empty is required.');
      expect(messages).toContain('An administrator needs a second role.');
    });

    it('shows the read-only ones as flat chips, and an empty one as a dash', async () => {
      const { element } = await render();

      // One is the list that is held, and one the list that is asked of the server.
      expect(element.querySelectorAll('erp-multi-select .chips[data-readonly]')).toHaveLength(2);
      expect(element.querySelector('erp-multi-select erp-field-value')).not.toBeNull();
    });

    it('holds the values it shows back while the options load, and shows them when the button says they have', async () => {
      const { fixture, element } = await render();
      const loading = () => [...element.querySelectorAll('erp-multi-select')].find((candidate) => candidate.querySelector('label')?.textContent?.startsWith('Roles, on their way')) as HTMLElement;
      expect(loading().querySelectorAll('.chip')).toHaveLength(0);

      [...element.querySelectorAll<HTMLButtonElement>('button')].find((button) => button.textContent?.trim() === 'Finish loading')?.click();
      fixture.detectChanges();
      await settle();

      expect([...loading().querySelectorAll('.chip .label')].map((chip) => chip.textContent?.trim())).toEqual(['Purchasing officer', 'Accountant']);
    });

    it('draws the bar of filters as pills that say which is chosen, or how many', async () => {
      const { element } = await render();

      const pills = [...element.querySelectorAll<HTMLElement>('erp-multi-select[data-variant="chip"] .trigger')];
      expect(pills.map((pill) => pill.getAttribute('aria-label'))).toEqual([
        'Status: Active',
        'Branches: 3 selected',
        'Roles: Any role',
        'Status, read-only: 2 selected',
        'Status, disabled: Not available',
      ]);
    });

    it('turns an option on in a list that is open, and the chip appears', async () => {
      const { fixture, element } = await render();
      const field = [...element.querySelectorAll('erp-multi-select')].find((candidate) => candidate.querySelector('label')?.textContent?.startsWith('Roles')) as HTMLElement;

      (field.querySelector('.trigger') as HTMLButtonElement).click();
      await settle();
      (overlay().querySelectorAll('[role="option"]')[1] as HTMLElement).click();
      await settle();
      fixture.detectChanges();

      expect([...field.querySelectorAll('.chip .label')].map((chip) => chip.textContent?.trim())).toEqual(['Purchasing officer']);
    });
  });

  describe('the demonstrations of a multi-select that asks the server', () => {
    const fieldOf = (element: HTMLElement, label: string) =>
      [...element.querySelectorAll('erp-multi-select')].find((candidate) => candidate.querySelector('label')?.textContent?.trim().startsWith(label)) as HTMLElement;
    const chipsIn = (field: HTMLElement) => [...field.querySelectorAll('.chip .label')].map((chip) => chip.textContent?.trim());
    const rowsOf = () => [...overlay().querySelectorAll('[role="option"]')].map((option) => (option.querySelector('.option-label') ?? option.querySelector('.option-text'))?.textContent?.trim());

    beforeEach(() => vi.useFakeTimers());

    it('names what is held from the labels it was given, with no question asked, and shows a value that nothing names as it is', async () => {
      const { element } = await render();

      expect(chipsIn(fieldOf(element, 'Manufacturers, some chosen'))).toEqual(['29010402 · Bluewater Pumps', '29010414 · Oasis Strainers']);
      expect(chipsIn(fieldOf(element, 'A manufacturer nothing names'))).toEqual(['29010402 · Bluewater Pumps', '404']);
      expect(fieldOf(element, 'A manufacturer nothing names').querySelector('.chip[data-unknown]')).not.toBeNull();
    });

    it('draws the chips in the order they were chosen in, which is the order of the value and not of the list', async () => {
      const { element } = await render();

      expect(chipsIn(fieldOf(element, 'In the order they were chosen'))).toEqual(['29010417 · Zeta Valves', '29010400 · Acme Fasteners']);
    });

    it('asks the pretend server when it is opened, shows what it answers, and turns a choice into a chip', async () => {
      const { fixture, element } = await render();
      const field = fieldOf(element, 'Manufacturers');

      (field.querySelector('.trigger') as HTMLButtonElement).click();
      await settle();
      expect(overlay().textContent).toContain('Loading');

      await vi.advanceTimersByTimeAsync(500);
      await settle();
      expect(rowsOf()).toHaveLength(8);
      expect(rowsOf()[0]).toBe('29010400 · Acme Fasteners');

      (overlay().querySelectorAll('[role="option"]')[1] as HTMLElement).click();
      await settle();
      fixture.detectChanges();
      expect(chipsIn(field)).toEqual(['29010401 · Atlas Valves']);
    });

    it('says the search failed, and tries again when the row is pressed', async () => {
      const { element } = await render();
      const field = fieldOf(element, 'Fails the first time');

      (field.querySelector('.trigger') as HTMLButtonElement).click();
      await settle();
      await vi.advanceTimersByTimeAsync(400);
      await settle();
      expect(overlay().textContent).toContain('The search failed.');

      (overlay().querySelector('.retry') as HTMLElement).click();
      await settle();
      await vi.advanceTimersByTimeAsync(400);
      await settle();

      expect(rowsOf()).toHaveLength(8);
    });

    it('says what the screen says when there is nothing to find, with nothing typed', async () => {
      const { element } = await render();

      (fieldOf(element, 'Finds nothing').querySelector('.trigger') as HTMLButtonElement).click();
      await settle();
      await vi.advanceTimersByTimeAsync(300);
      await settle();

      expect(overlay().textContent).toContain('This company has no manufacturers yet');
    });
  });

  describe('the lookup demonstrations', () => {
    const lookup = (element: HTMLElement, label: string) =>
      [...element.querySelectorAll('erp-lookup')].find((candidate) => candidate.querySelector('label')?.textContent?.trim().startsWith(label)) as HTMLElement;
    const typeInto = async (element: HTMLElement, label: string, text: string) => {
      const input = lookup(element, label).querySelector('input') as HTMLInputElement;
      input.focus();
      input.value = text;
      input.dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
    };

    beforeEach(() => vi.useFakeTimers());

    it('shows the label of a value that is already there, without a search, once the server has answered', async () => {
      const { element } = await render();
      expect((lookup(element, 'Supplier, already chosen').querySelector('input') as HTMLInputElement).value).toBe('');

      await vi.advanceTimersByTimeAsync(300);
      await settle();

      expect((lookup(element, 'Supplier, already chosen').querySelector('input') as HTMLInputElement).value).toBe('Desert Rose Catering');
    });

    it('shows the value itself for one the server no longer has', async () => {
      const { element } = await render();

      await vi.advanceTimersByTimeAsync(300);
      await settle();

      expect((lookup(element, 'A value the server no longer has').querySelector('input') as HTMLInputElement).value).toBe('404');
    });

    it('asks once the person has stopped, shows what the server answers, and chooses the first with Enter', async () => {
      const { fixture, element } = await render();
      await typeInto(element, 'Waits for two letters', 'n');
      await vi.advanceTimersByTimeAsync(300);
      await settle();
      expect(overlay().textContent).toContain('Type at least 2 characters to search.');

      await typeInto(element, 'Waits for two letters', 'nor');
      await vi.advanceTimersByTimeAsync(250 + 500);
      await settle();
      expect([...overlay().querySelectorAll('[role="option"]')].map((option) => option.querySelector('.option-label')?.textContent?.trim())).toEqual(['Northwind Trading']);

      const input = lookup(element, 'Waits for two letters').querySelector('input') as HTMLInputElement;
      input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await settle();
      fixture.detectChanges();

      expect(input.value).toBe('Northwind Trading');
      expect(element.textContent).toContain('Value: 15');
    });

    it('says the search failed, and tries again when the row is pressed', async () => {
      const { element } = await render();
      await typeInto(element, 'Fails the first time', 'ac');
      await vi.advanceTimersByTimeAsync(250 + 400);
      await settle();
      expect(overlay().textContent).toContain('The search failed.');

      (overlay().querySelector('.retry') as HTMLElement).click();
      await settle();
      await vi.advanceTimersByTimeAsync(400);
      await settle();

      expect([...overlay().querySelectorAll('[role="option"]')].map((option) => option.querySelector('.option-label')?.textContent?.trim())).toEqual(['Acme Industrial Supplies', 'Acme Logistics', 'Atlas Packaging']);
    });

    it('says there is nothing when the server finds nothing', async () => {
      const { element } = await render();
      await typeInto(element, 'Finds nothing', 'x');
      await vi.advanceTimersByTimeAsync(250 + 300);
      await settle();

      expect(overlay().textContent).toContain('No results.');
    });
  });

  describe('the file upload that takes several files', () => {
    const uploadOf = (element: HTMLElement, label: string) =>
      [...element.querySelectorAll('erp-file-upload')].find((candidate) => candidate.querySelector('label')?.textContent?.trim().startsWith(label)) as HTMLElement;
    const names = (upload: HTMLElement) => [...upload.querySelectorAll('.entry .name')].map((name) => name.textContent?.trim());

    it('shows what the customer sends: a well with no file in it says what it takes', async () => {
      const { element } = await render();
      const upload = uploadOf(element, "The customer's files");

      expect(names(upload)).toEqual([]);
      expect(upload.textContent).toContain('2 files');
      expect(upload.querySelector('input[type="file"]')?.hasAttribute('multiple')).toBe(true);
    });

    it('lists what is chosen, with a button of its own to take each away, and offers no more room when it is full', async () => {
      const { fixture, element } = await render();
      const upload = uploadOf(element, 'Two chosen, so it is full');

      expect(names(upload)).toEqual(['Enquiry 2026-0012.pdf', 'Quantities.xlsx']);
      expect(upload.querySelector('.actions button')).toBeNull();

      upload.querySelector<HTMLButtonElement>('button[aria-label="Remove Quantities.xlsx"]')?.click();
      fixture.detectChanges();

      expect(names(upload)).toEqual(['Enquiry 2026-0012.pdf']);
      expect(upload.querySelector('.actions button')?.textContent).toContain('Add another');
    });

    it('says a file is needed when none is chosen, and shows a read-only one as flat text', async () => {
      const { element } = await render();

      expect(uploadOf(element, 'At least one is needed').querySelector('.error')?.textContent).toContain('required');
      expect(uploadOf(element, 'Read-only').querySelector('erp-field-value')?.textContent).toContain('Enquiry 2026-0012.pdf');
    });
  });

  describe('the form modal demonstrations', () => {
    it('says what the filled button does when the verb is not "Save"', async () => {
      const { demo } = await render();

      demo('Another verb').click();
      await settle();

      expect(footer('Read files')).toBeDefined();
      expect(footer('Save')).toBeUndefined();
      expect(footer('Cancel')).toBeDefined();
    });

    it('opens each in a modal, with a form of fields in sections', async () => {
      const { demo } = await render();

      for (const name of ['Add company', 'The server refuses', 'The server is away', 'Save and New', 'Another verb', 'A small one', 'Edit company', 'Completed while it is open', 'View company']) {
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

    it('has nothing left to save once it is completed, until it is changed again', async () => {
      const { demo } = await render();
      demo('Completed while it is open').click();
      await settle();

      footer('Complete').click();
      await settle();
      expect(footer('Save')).toBeUndefined();
      expect(footer('Close')).toBeDefined();
      expect(overlay().querySelector('.body input')).toBeNull();

      footer('Change again').click();
      await settle();
      expect(footer('Save')).toBeDefined();
      expect(inOverlay('Company name').value).toBe('Northwind Trading');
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

  // Axe reads the whole card of every control of the group, which has grown with each of them: under the load of a whole run it takes more than the default five seconds of a test.
  it('has no accessibility violations (colour contrast is audited on the tokens and in the browser)', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  }, 30_000);
});
