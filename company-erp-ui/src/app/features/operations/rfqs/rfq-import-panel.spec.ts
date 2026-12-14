import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { RfqImportPanel } from './rfq-import-panel';
import type { RfqImportDetail, RfqImportRemark } from './rfq-models';

const remark = (severity: RfqImportRemark['severity'], message: string, line: number | null = null, code = 'rfq_read.sample'): RfqImportRemark => ({ code, severity, message, line });

const reading = (overrides: Partial<RfqImportDetail> = {}): RfqImportDetail => ({
  id: 5,
  status: 'ready',
  rfqId: 77,
  reader: 'SAP RFQ form',
  needsCheck: false,
  isChecked: false,
  warnings: [],
  errorCode: null,
  errorMessage: null,
  ...overrides,
});

describe('RfqImportPanel', () => {
  function render(value: RfqImportDetail, options: { canCheck?: boolean; checking?: boolean } = {}) {
    const fixture = TestBed.createComponent(RfqImportPanel);
    fixture.componentRef.setInput('reading', value);
    fixture.componentRef.setInput('canCheck', options.canCheck ?? true);
    fixture.componentRef.setInput('checking', options.checking ?? false);
    const checked = vi.fn();
    fixture.componentInstance.checked.subscribe(checked);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, checked };
  }

  const items = (element: HTMLElement, group: string) => [...(element.querySelector(group)?.querySelectorAll('li') ?? [])].map((item) => textOf(item));

  it('says what it is: how the files were read', () => {
    const { element } = render(reading({ warnings: [remark('info', 'The customer is Acme.')] }));

    expect(textOf(element)).toContain('How the files were read');
  });

  describe('what is to be checked', () => {
    const WARNINGS = [
      remark('check', 'The title of the RFQ was taken from the name of a file. Check it.'),
      remark('warning', 'The delivery date of line 3 could not be read (soon). Enter it.', 3),
      remark('check', 'The buyer was read from a guess.', 2),
      remark('warning', 'No lines with a quantity were found in the sheet.'),
    ];

    it('lists the warnings first and then the checks, each in the order it came, each with the word that says which it is', () => {
      const { element } = render(reading({ needsCheck: true, warnings: WARNINGS }));

      expect(textOf(element)).toContain('To check');
      expect(items(element, 'erp-alert')).toEqual([
        'Warning Line 3: The delivery date of line 3 could not be read (soon). Enter it.',
        'Warning No lines with a quantity were found in the sheet.',
        'Check The title of the RFQ was taken from the name of a file. Check it.',
        'Check Line 2: The buyer was read from a guess.',
      ]);
    });

    it('does not repeat what the reading said of the lines that had no item: the items are made after that, and the window\'s own list says what is missing now', () => {
      const { element } = render(
        reading({
          needsCheck: true,
          warnings: [
            remark('warning', 'Lines 3, 7 and 9 have no item yet. Choose an item for each, or ask for a new one, before the RFQ is submitted.', null, 'rfq_import.items_missing'),
            remark('check', 'The title of the RFQ was taken from the name of a file. Check it.'),
          ],
        }),
      );

      expect(items(element, 'erp-alert')).toEqual(['Check The title of the RFQ was taken from the name of a file. Check it.']);
      expect(textOf(element)).not.toContain('have no item yet');
    });

    it('names the line a remark is about, and does not name it twice when the remark already does', () => {
      const { element } = render(
        reading({
          warnings: [remark('warning', 'Line 2 has no unit. Choose one.', 2), remark('warning', 'Line 3: the unit \'EA\' is switched off.', 3), remark('check', 'The spec was cut.', 4)],
        }),
      );

      expect(items(element, 'erp-alert')).toEqual(['Warning Line 2 has no unit. Choose one.', "Warning Line 3: the unit 'EA' is switched off.", 'Check Line 4: The spec was cut.']);
    });

    it('is a warning when something is missing or does not agree, and only to be looked at when all there is are checks', () => {
      const withWarning = render(reading({ warnings: [remark('warning', 'Something is missing.'), remark('check', 'A guess.')] }));
      const checksOnly = render(reading({ warnings: [remark('check', 'A guess.')] }));

      expect(withWarning.element.querySelector('erp-alert [role]')?.getAttribute('role')).toBe('alert');
      expect(checksOnly.element.querySelector('erp-alert [role]')?.getAttribute('role')).toBe('status');
    });

    it('has nothing under it when there is nothing to check', () => {
      const { element } = render(reading({ warnings: [remark('info', 'Done.')] }));

      expect(textOf(element)).not.toContain('To check');
    });
  });

  describe('saying it was looked at', () => {
    const NEEDS = reading({ needsCheck: true, warnings: [remark('check', 'The title was taken from a file name.')] });

    it('offers "I have checked this" to a person who may, while something is open, and says so when pressed', () => {
      const { element, checked } = render(NEEDS);

      buttonByName(element, 'I have checked this').click();

      expect(checked).toHaveBeenCalledOnce();
    });

    it('does not offer it to a person who may not change the RFQ', () => {
      const { element } = render(NEEDS, { canCheck: false });

      expect(() => buttonByName(element, 'I have checked this')).toThrow();
      expect(textOf(element)).toContain('The title was taken from a file name.');
    });

    it('shows it is busy while it is on its way', () => {
      const { element } = render(NEEDS, { checking: true });

      expect(buttonByName(element, 'I have checked this').getAttribute('aria-busy')).toBe('true');
    });

    it('says "Checked" once it was looked at, and offers nothing more', () => {
      const { element } = render(reading({ needsCheck: false, isChecked: true, warnings: [remark('check', 'The title was taken from a file name.')] }));

      expect(textOf(element)).toContain('Checked');
      expect(() => buttonByName(element, 'I have checked this')).toThrow();
      // What was checked is still there to read.
      expect(textOf(element)).toContain('The title was taken from a file name.');
    });

    it('says nothing of it when there was nothing to look at', () => {
      const { element } = render(reading({ warnings: [remark('info', 'Done.')] }));

      expect(textOf(element)).not.toContain('Checked');
      expect(() => buttonByName(element, 'I have checked this')).toThrow();
    });
  });

  describe('what was done for the person', () => {
    it('is shut, with how many things were done in its name, and holds them when it is opened', () => {
      const { element } = render(reading({ warnings: [remark('info', 'The customer is Acme.'), remark('info', 'The currency is USD.'), remark('warning', 'A thing.')] }));

      const disclosure = element.querySelector('details') as HTMLDetailsElement;
      expect(textOf(disclosure.querySelector('summary') as Element)).toBe('Done for you (2)');
      expect(disclosure.open).toBe(false);
      expect(items(element, 'details')).toEqual(['The customer is Acme.', 'The currency is USD.']);
    });

    it('is not there when nothing was done', () => {
      const { element } = render(reading({ warnings: [remark('warning', 'A thing.')] }));

      expect(element.querySelector('details')).toBeNull();
    });
  });

  describe('a layout nobody knows', () => {
    it('says so, and says what to do', () => {
      const { element } = render(reading({ status: 'unreadable', reader: null, rfqId: 77 }));

      expect(textOf(element)).toContain('The system does not know this layout yet. The files are attached; enter the lines by hand.');
      expect(textOf(element)).not.toContain('there is nothing in them to look at');
    });
  });

  describe('a reading that is still going', () => {
    it('says the lines appear when it is done', () => {
      const { element } = render(reading({ status: 'reading', rfqId: null }));

      expect(textOf(element)).toContain('The files are still being read.');
    });
  });

  describe('a reading by the AI reader', () => {
    const AI = [
      remark('check', 'The files were read by an AI reader, so every value in the RFQ is to be looked at.', null, 'ai_read.reader'),
      remark('check', 'The part number of line 2 is not in the file; the reader worked it out from the description.', 2, 'ai_read.not_in_file'),
      remark('check', 'The wording of the description of line 4 was changed to fit the item.', 4, 'ai_read.wording'),
      remark('check', 'The customer asks for the certificates to be sent with the goods.', null, 'ai_read.note'),
    ];

    it('shows each of the remarks the AI reader makes, as a check, with its line when it has one, and does not mistake them for a warning', () => {
      const { element } = render(reading({ reader: 'AI reader', needsCheck: true, warnings: AI }));

      expect(textOf(element)).toContain('To check');
      expect(items(element, 'erp-alert')).toEqual([
        'Check The files were read by an AI reader, so every value in the RFQ is to be looked at.',
        'Check Line 2: The part number of line 2 is not in the file; the reader worked it out from the description.',
        'Check Line 4: The wording of the description of line 4 was changed to fit the item.',
        'Check The customer asks for the certificates to be sent with the goods.',
      ]);
      expect(element.querySelector('erp-alert [data-tone="info"]')).not.toBeNull();
      expect(element.querySelector('erp-alert [data-tone="warning"]')).toBeNull();
    });

    it('offers the button that says they were looked at, and says it was', () => {
      const first = render(reading({ reader: 'AI reader', needsCheck: true, warnings: AI }));
      expect(buttonByName(first.element, 'I have checked this')).toBeTruthy();
      first.fixture.destroy();

      const second = render(reading({ reader: 'AI reader', needsCheck: false, isChecked: true, warnings: AI }));
      expect(textOf(second.element)).toContain('Checked');
      expect(() => buttonByName(second.element, 'I have checked this')).toThrow();
    });

    it('puts them with the warnings and the rest, warnings first, when the reading has both', () => {
      const { element } = render(reading({ reader: 'AI reader', needsCheck: true, warnings: [...AI, remark('warning', 'Line 5 has no quantity.', 5, 'rfq_read.no_quantity'), remark('info', 'The customer is Acme.', null, 'rfq_read.customer')] }));

      const listed = items(element, 'erp-alert');
      expect(listed[0]).toBe('Warning Line 5 has no quantity.');
      expect(listed).toHaveLength(5);
      expect(textOf(element)).toContain('Done for you (1)');
    });

    it('does not fail when the answer has no remarks at all, or a remark of a kind it has never seen', () => {
      const unusual = reading({ needsCheck: true, warnings: [remark('check', 'Something new.', null, 'ai_read.something_new')] });
      expect(items(render(unusual).element, 'erp-alert')).toEqual(['Check Something new.']);

      const bare = { ...reading(), warnings: undefined } as unknown as RfqImportDetail;
      expect(() => render(bare)).not.toThrow();
    });

    it('has no accessibility violations', async () => {
      await expectNoAxeViolations(render(reading({ reader: 'AI reader', needsCheck: true, warnings: AI })).element);
    });
  });

  it('says there is nothing to look at when the files were read and had nothing to say', () => {
    const { element } = render(reading());

    expect(textOf(element)).toContain('The files were read, and there is nothing in them to look at.');
  });

  it('has no accessibility violations', async () => {
    const { element } = render(
      reading({ needsCheck: true, warnings: [remark('warning', 'Line 1 has no unit.', 1), remark('check', 'A guess.'), remark('info', 'The customer is Acme.')] }),
    );

    await expectNoAxeViolations(element);
  });

  it('has none when it was checked, or could not be read', async () => {
    await expectNoAxeViolations(render(reading({ isChecked: true, warnings: [remark('check', 'A guess.')] })).element);
    await expectNoAxeViolations(render(reading({ status: 'unreadable' })).element);
  });
});
