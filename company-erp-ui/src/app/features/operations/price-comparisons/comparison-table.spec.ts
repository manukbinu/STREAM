import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideValidationMessages } from '@erp/ui';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { HANDELS, SUPPLIES, TRADING, bolt, comparisonDetail, comparisonFigures, comparisonItem, comparisonOffer, figuresWithoutCurrency, gasket, unquoted, valve } from '../../../../testing/comparison';
import { buttonByName, typeInto, wordsOf } from '../../../../testing/dom';
import { COMPARISON_MESSAGES, ComparisonDecisions } from './comparison-decisions';
import type { ComparisonFigures } from './comparison-models';
import { ComparisonTable } from './comparison-table';

@Component({
  imports: [ComparisonTable],
  providers: [provideValidationMessages(COMPARISON_MESSAGES)],
  template: `<erp-comparison-table [figures]="figures()" [decisions]="decisions" [editable]="editable()" (changeQuantity)="quantity($event)" />`,
})
class Host {
  readonly figures = signal<ComparisonFigures>(comparisonFigures());
  readonly editable = signal(true);
  readonly decisions = new ComparisonDecisions();
  readonly quantity = vi.fn();
}

describe('ComparisonTable', () => {
  function create(figures: ComparisonFigures = comparisonFigures(), editable = true) {
    const fixture = TestBed.createComponent(Host);
    const host = fixture.componentInstance;
    host.figures.set(figures);
    host.editable.set(editable);
    host.decisions.fill(comparisonDetail({ figures }));
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const headings = () => [...element.querySelectorAll('thead th')].map((heading) => wordsOf(heading));
    const cells = (row: Element) => [...row.querySelectorAll('th, td')];
    const row = (number: number) => cells(element.querySelectorAll('tbody tr')[number - 1]);
    const sums = () => [...element.querySelectorAll('tfoot tr')].map((each) => cells(each).map((cell) => wordsOf(cell)));
    /** The radio button of an item in the column of that heading. */
    const radio = (number: number, heading: string, which = 0) =>
      row(number)[headings().findIndex((each) => each.startsWith(heading))].querySelectorAll<HTMLInputElement>('input[type="radio"]')[which];
    const choose = (number: number, heading: string, which = 0) => {
      radio(number, heading, which).click();
      fixture.detectChanges();
    };
    const selected = (number: number) => row(number).at(-1) as HTMLElement;
    return { fixture, host, element, headings, row, sums, radio, choose, selected };
  }

  it('has a row for every item and a column for every supplier with its ID and name, and sums them up', async () => {
    const { element, headings, row, sums } = create();

    expect(headings()).toEqual(['Item', 'SED-S003 Sample Trading FZE', 'SED-S008 Example Supplies LLC', 'SED-S014 Muster Handels GmbH', 'No supplier', 'Selected']);
    expect(row(1)[0].tagName).toBe('TH');
    expect(wordsOf(row(1)[0])).toContain('1. Spiral gasket SED-I001 · Customer line 10 · Flexa FG-4 10 EA');
    expect(sums()).toEqual([
      ['Items priced', '3 of 3', '3 of 3', '2 of 3', '', '3 of 3'],
      ['Total USD', '2,595.00', '2,459.50', '239.00', '', '2,430.00'],
    ]);
    await expectNoAxeViolations(element);
  });

  it('has the lowest price of every item selected, with what it comes to and whose it is', () => {
    const { radio, selected } = create();

    expect([radio(1, 'SED-S003').checked, radio(2, 'SED-S008').checked, radio(3, 'SED-S014').checked]).toEqual([true, true, true]);
    expect([1, 2, 3].map((number) => wordsOf(selected(number)))).toEqual(['130.00 SED-S003', '2,200.00 SED-S008', '100.00 SED-S014']);
  });

  it('selects another supplier at once, and asks why when that is not the lowest price', () => {
    const { host, fixture, choose, radio, selected } = create();
    choose(1, 'SED-S008');

    expect([radio(1, 'SED-S003').checked, radio(1, 'SED-S008').checked]).toEqual([false, true]);
    expect(wordsOf(selected(1))).toContain('142.00 SED-S008');

    // The server says a moment later that a lower price is not selected.
    host.figures.set(comparisonFigures({ items: [gasket({ choice: 'supplier', chosenSupplierId: SUPPLIES, selectedSupplierId: SUPPLIES, needsReason: true }), valve(), bolt()] }));
    fixture.detectChanges();
    const reason = selected(1).querySelector('textarea') as HTMLTextAreaElement;
    expect(reason.getAttribute('aria-label')).toBe('Reason for item 1');
    expect(reason.placeholder).toBe('Why not the lowest price?');
    expect(reason.required || reason.getAttribute('aria-required') === 'true').toBe(true);

    typeInto(reason, 'In stock');
    expect(host.decisions.input().lines).toEqual([{ key: 'rfq-101', quantity: 10, unitId: 7, choice: 'supplier', supplierId: SUPPLIES, reason: 'In stock' }]);

    choose(1, 'SED-S003');
    expect(selected(1).querySelector('textarea')).toBeNull();
  });

  it('can say that nobody quotes an item, or leave it out, which keeps it there to be taken in again', () => {
    const { element, host, choose, selected } = create();
    choose(1, 'No supplier', 0);
    choose(2, 'No supplier', 1);

    expect(wordsOf(selected(1))).toBe('Not quoted');
    expect(wordsOf(selected(2))).toBe('Left out');
    expect(selected(1).querySelector('textarea')?.placeholder).toBe('Reason, if there is one');
    expect(element.querySelectorAll('tbody tr')[1].getAttribute('data-tone')).toBe('muted');
    expect(host.decisions.input().lines.map((line) => line.choice)).toEqual(['not_quoted', 'left_out']);
  });

  it('says what is still to be decided, and that nobody has a price without being asked to', () => {
    const { selected, radio } = create(comparisonFigures({ items: [comparisonItem(1, [comparisonOffer(TRADING, 0)]), unquoted(2)] }));

    expect(wordsOf(selected(1))).toBe('To be decided');
    expect(radio(2, 'No supplier').checked).toBe(true);
    expect(wordsOf(selected(2))).toBe('Not quoted');
  });

  it('shows the prices as they were written, and no sums, until the currency is chosen', () => {
    const { row, sums, selected } = create(figuresWithoutCurrency());

    expect(wordsOf(row(1)[3])).toContain('EUR 12.80 Not compared');
    expect(sums()).toEqual([
      ['Items priced', '0 of 3', '0 of 3', '0 of 3', '', '0 of 3'],
      ['Total', '', '', '', '', ''],
    ]);
    expect(wordsOf(selected(1))).toBe('To be decided');
  });

  it('changes a quantity in a window of its own', () => {
    const { element, host } = create();

    buttonByName(element, 'Change the quantity or unit of item 2').click();

    expect(host.quantity).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ key: 'rfq-102' }));
  });

  it('says that an item was added in a revision, and has the specification to be opened', () => {
    const { row } = create(comparisonFigures({ items: [gasket(), comparisonItem(2, [comparisonOffer(HANDELS, 9, { isLowest: true })], { isAdded: true })] }));

    expect(wordsOf(row(2)[0])).toContain('Added in a revision');
    expect(wordsOf(row(1)[0].querySelector('details') as HTMLElement)).toBe('Specification DN100 PN16');
    expect(row(2)[0].querySelector('details')).toBeNull();
  });

  it('is only read when it cannot be changed: what was kept, with the reason', async () => {
    const items = [
      gasket({ choice: 'supplier', chosenSupplierId: SUPPLIES, selectedSupplierId: SUPPLIES, reason: 'In stock', needsReason: true }),
      valve(),
      unquoted(3, { choice: 'left_out', outcome: 'left_out' }),
    ];
    const { element, headings, selected } = create(comparisonFigures({ items }), false);

    expect(headings()).not.toContain('No supplier');
    expect(element.querySelector('input, textarea')).toBeNull();
    expect(element.querySelector('button')).toBeNull();
    expect([1, 2, 3].map((number) => wordsOf(selected(number)))).toEqual(['142.00 SED-S008 In stock', '2,200.00 SED-S008', 'Left out']);
    await expectNoAxeViolations(element);
  });
});
