import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ModalService, provideValidationMessages } from '@erp/ui';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { fieldNamed, wordsUnder } from '../../../../testing/item-lines';
import { pricedLine, quotationLine } from '../../../../testing/quotation';
import { QUOTATION_MESSAGES, answerRow, type AnswerRow } from './quotation-answers';
import { QuotationLines } from './quotation-lines';
import type { QuotationLine } from './quotation-models';

@Component({
  imports: [QuotationLines],
  providers: [provideValidationMessages(QUOTATION_MESSAGES)],
  template: `<erp-quotation-lines [rows]="rows()" [editable]="editable()" currency="USD" />`,
})
class Host {
  readonly rows = signal<readonly AnswerRow[]>([]);
  readonly editable = signal(false);
}

describe('QuotationLines', () => {
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render(lines: readonly QuotationLine[], editable = false) {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    const rows = lines.map((line) => answerRow(line, 'USD'));
    fixture.componentInstance.rows.set(rows);
    fixture.componentInstance.editable.set(editable);
    fixture.detectChanges();
    await settle();
    return { fixture, rows, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  afterEach(() => {
    TestBed.inject(ModalService).closeAll();
    document.body.innerHTML = '';
  });

  const heads = (element: HTMLElement) => [...element.querySelectorAll('thead th')].map((head) => textOf(head));
  const rowsOf = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')];
  /** What the line under the table says, one thing after another. */
  const total = (element: HTMLElement) => [...(element.querySelector('.total') as HTMLElement).children].map((each) => textOf(each));

  describe('only looked at', () => {
    it('is words: what was asked, and what the supplier answers', async () => {
      const { element } = await render([
        pricedLine(1, { unitPrice: 1250.5, countryOfOrigin: 'Italy', offeredManufacturer: 'Other Works', offeredPartNumber: 'X-1', remarks: 'Ex stock', requiredDate: '2027-01-12' }),
        quotationLine(2),
      ]);

      const [first, second] = rowsOf(element).map((row) => textOf(row));
      for (const words of ['Pump 1', 'ITM-001 · Example Works · P-1', '10 EA', '12 Jan 2027', '1,250.50 USD', '30', '12,505.00', 'Other Works · X-1', 'Made in Italy', 'Ex stock']) {
        expect(first).toContain(words);
      }
      expect(second).toContain('No price');
      expect(element.querySelector('input')).toBeNull();
      expect(heads(element)).not.toContain('Currency');
      expect(total(element)).toEqual(['Total of 1 of 2 items', '12,505.00 USD']);
    });

    it('says what is asked differently, the price before, the certificates and the specification of an item', async () => {
      const { element } = await render([
        pricedLine(1, {
          changes: ['Quantity was 4', 'Needed by was 1 Jan 2027'],
          previousUnitPrice: 11,
          previousCurrency: 'EUR',
          specification: 'Flanged ends',
          certificates: [{ id: 1, code: 'EN10204', name: 'Material certificate 3.1' }],
        }),
      ]);

      const row = textOf(rowsOf(element)[0]);
      expect(row).toContain('Changed');
      expect(row).toContain('Quantity was 4; Needed by was 1 Jan 2027');
      expect(row).toContain('Before: 11.00 EUR');
      expect(row).toContain('EN10204Material certificate 3.1');
      // A specification can be pages long: it is opened by whoever wants to read it.
      const specification = element.querySelector('details') as HTMLDetailsElement;
      expect(textOf(specification.querySelector('summary') as HTMLElement)).toBe('Specification');
      expect(specification.open).toBe(false);
      expect(textOf(specification)).toContain('Flanged ends');
    });

    it('says of an item that was added that it is new, and not that it was changed', async () => {
      const { element } = await render([quotationLine(1), quotationLine(2, { changes: ['New item'] })]);

      expect(textOf(rowsOf(element)[1])).toContain('New item');
      expect(textOf(element)).not.toContain('Changed');
    });

    it('says that there are no prices yet, and that every item has one', async () => {
      const none = await render([quotationLine(1), quotationLine(2)]);
      expect(total(none.element)).toEqual(['No prices yet']);
      none.fixture.destroy();

      const all = await render([pricedLine(1), pricedLine(2, { currency: 'EUR' })]);
      expect(total(all.element)).toEqual(['Total of all 2 items', '125.00 USD', '250.00 EUR']);
      all.fixture.destroy();

      const one = await render([pricedLine(1)]);
      expect(total(one.element)).toEqual(['Total of the item', '125.00 USD']);
    });

    it('says what is missing when there are no items', async () => {
      const { element } = await render([]);

      expect(textOf(element)).toContain('Choose the RFQ and the supplier to see what was asked.');
      expect(element.querySelector('.total')).toBeNull();
    });
  });

  describe('filled in', () => {
    it('has the price, the currency and the days of every item in the table, and the total follows', async () => {
      const { element, rows } = await render([quotationLine(1), quotationLine(2)], true);
      expect(heads(element)).toEqual(['#', 'Item', 'Quantity', 'Needed by', 'Unit price', 'Currency', 'Delivery (days)', 'Amount', 'Offered', 'Actions']);

      typeInto(fieldNamed(element, 'Unit price of item 1'), '2.50');
      typeInto(fieldNamed(element, 'Delivery days of item 1'), '14');
      await settle();

      expect(fieldNamed(element, 'Currency of item 1').value).toBe('USD');
      expect(textOf(rowsOf(element)[0])).toContain('25.00');
      expect(total(element)).toEqual(['Total of 1 of 2 items', '25.00 USD']);
      expect(rows[0].answers.dirty).toBe(true);
      expect(rows[1].answers.dirty).toBe(false);
    });

    it('says beside the field what is wrong with it, by the item it is of', async () => {
      const { element } = await render([quotationLine(1)], true);
      const price = fieldNamed(element, 'Unit price of item 1');

      typeInto(price, '12,5');
      price.dispatchEvent(new Event('blur'));
      await settle();

      expect(price.getAttribute('aria-invalid')).toBe('true');
      expect(wordsUnder(price)).toContain('Enter');
    });

    it('goes to the same field of the next item with Enter, and lets nothing else hear of it: the window would save', async () => {
      const { element } = await render([quotationLine(1), quotationLine(2)], true);
      const heard = vi.fn((event: Event) => event.defaultPrevented);
      element.parentElement?.addEventListener('keydown', heard);
      const press = (field: HTMLInputElement) => {
        field.focus();
        field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      };

      press(fieldNamed(element, 'Unit price of item 1'));
      expect(document.activeElement).toBe(fieldNamed(element, 'Unit price of item 2'));

      // In the last row there is nowhere to go: it stays, and still does not save.
      press(fieldNamed(element, 'Unit price of item 2'));
      expect(document.activeElement).toBe(fieldNamed(element, 'Unit price of item 2'));
      expect(heard.mock.results.map((result) => result.value)).toEqual([true, true]);
    });

    it('leaves Enter alone on a button, which presses it', async () => {
      const { element } = await render([quotationLine(1)], true);
      const event = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });

      buttonByName(element, 'All answers, item 1').dispatchEvent(event);

      expect(event.defaultPrevented).toBe(false);
    });
  });

  describe('all answers of an item', () => {
    const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

    async function open(line: QuotationLine) {
      const page = await render([line], true);
      buttonByName(page.element, 'All answers, item 1').click();
      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
      return page;
    }

    it('are in a window of their own, with what was asked beside them, and are put in the table', async () => {
      const { element, rows } = await open(quotationLine(1, { specification: 'Flanged ends', previousUnitPrice: 11, previousCurrency: 'EUR' }));
      for (const words of ['Item 1', 'Pump 1', '10 EA', 'Flanged ends', '11.00 EUR']) {
        expect(textOf(dialog())).toContain(words);
      }
      await expectNoAxeViolations(dialog());

      typeInto(fieldByLabel(dialog(), 'Unit price'), '3');
      typeInto(fieldByLabel(dialog(), 'Country of origin'), 'Italy');
      typeInto(fieldByLabel(dialog(), 'Manufacturer offered'), 'Other Works');
      typeInto(fieldByLabel(dialog(), 'Remarks'), 'Ex stock');
      buttonByName(dialog(), 'Put in the table').click();
      await vi.waitFor(() => expect(dialog()).toBeNull());
      await settle();

      expect(fieldNamed(element, 'Unit price of item 1').value).toBe('3');
      expect(fieldNamed(element, 'Currency of item 1').value).toBe('USD');
      expect(textOf(rowsOf(element)[0])).toContain('Other WorksMade in ItalyEx stock');
      expect(rows[0].answers.dirty).toBe(true);
    });

    it('stay as they were when the window is left', async () => {
      const { rows } = await open(quotationLine(1));

      buttonByName(dialog(), 'Cancel').click();
      await vi.waitFor(() => expect(dialog()).toBeNull());

      expect(rows[0].answers.dirty).toBe(false);
    });

    it('are not put in while one of them will not do', async () => {
      const { rows } = await open(quotationLine(1));

      typeInto(fieldByLabel(dialog(), 'Unit price'), 'a lot');
      buttonByName(dialog(), 'Put in the table').click();
      await settle();

      expect(dialog()).not.toBeNull();
      expect(fieldByLabel(dialog(), 'Unit price').getAttribute('aria-invalid')).toBe('true');
      expect(rows[0].answers.dirty).toBe(false);
    });
  });

  it('keeps the fields of two versions apart, although their items have the same numbers', async () => {
    const { element, host } = await render([quotationLine(1)], true);
    typeInto(fieldNamed(element, 'Unit price of item 1'), '9');
    await settle();

    const other = [answerRow(quotationLine(1), 'USD')];
    host.rows.set(other);
    await settle();
    typeInto(fieldNamed(element, 'Unit price of item 1'), '7');
    await settle();

    expect(other[0].answers.controls.unitPrice.value).toBe('7');
  });

  it.each([
    ['only looked at', false],
    ['filled in', true],
  ])('has nothing an accessibility check can fault: %s', async (_name, editable) => {
    const { element } = await render(
      [pricedLine(1, { changes: ['Quantity was 4'], specification: 'Flanged ends', certificates: [{ id: 1, code: 'EN10204', name: 'Material certificate 3.1' }], previousUnitPrice: 1, previousCurrency: 'USD' }), quotationLine(2)],
      editable,
    );

    await expectNoAxeViolations(element);
  });
});
