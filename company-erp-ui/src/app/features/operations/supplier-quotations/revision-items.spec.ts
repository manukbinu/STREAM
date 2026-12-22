import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup } from '@angular/forms';
import { ConfirmService } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFromLookup, lookupOptionsFor } from '../../../../testing/lookup';
import { quotationLine } from '../../../../testing/quotation';
import { RfqsApi } from '../rfqs/rfqs-api';
import { RevisionItems } from './revision-items';
import { rowsOf, type RevisionRow } from './revision-rows';

const UNITS = [
  { id: 7, code: 'EA', name: 'Each' },
  { id: 8, code: 'SET', name: 'Set' },
];

@Component({
  imports: [RevisionItems],
  template: `<erp-revision-items [within]="form" [rows]="rows()" [units]="units" (rowsChange)="rows.set($event)" />`,
})
class Host {
  /** The form of the window the items are in. */
  readonly form = new FormGroup({ subject: new FormControl('') });
  readonly rows = signal<readonly RevisionRow[]>(rowsOf([quotationLine(1), quotationLine(2, { requiredDate: '2027-01-12' })]));
  readonly units = UNITS;
}

describe('RevisionItems', () => {
  const findItems = vi.fn<RfqsApi['findItems']>();
  const ask = vi.fn<ConfirmService['ask']>();

  beforeEach(() => {
    findItems.mockReset().mockReturnValue(of([{ id: 77, code: 'ITM-077', name: 'Gasket', unitId: 8, unitCode: 'SET' }]));
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: RfqsApi, useValue: { findItems } },
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
  });

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    await settle();
    return { host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  afterEach(() => {
    document.body.innerHTML = '';
  });

  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')];
  /** The item that is open, in the place of the table. */
  const item = () => document.querySelector('erp-revision-item [role="group"]') as HTMLElement;
  const press = async (element: HTMLElement, name: string) => {
    buttonByName(element, name).click();
    await settle();
  };

  it('starts as everything the version before asked for, asked as before', async () => {
    const { element } = await render();

    expect(rows(element).map((row) => textOf(row))).toEqual([expect.stringContaining('Pump 1'), expect.stringContaining('Pump 2')]);
    expect(textOf(rows(element)[1])).toContain('ITM-002 · Example Works · P-2');
    expect(textOf(rows(element)[1])).toContain('20 EA');
    expect(textOf(rows(element)[1])).toContain('12 Jan 2027');
    expect(textOf(rows(element)[1])).toContain('As before');
    await expectNoAxeViolations(element);
  });

  it('leaves an item out, keeps it on the screen, and puts it back', async () => {
    const { element, host } = await render();

    await press(element, 'Leave out, item 1');
    expect(textOf(rows(element)[0])).toContain('Left out');
    expect(host.rows()[0].leftOut).toBe(true);
    await expectNoAxeViolations(element);

    await press(element, 'Put back, item 1');
    expect(textOf(rows(element)[0])).toContain('As before');
  });

  it('changes an item in the place of the table, and says what is asked differently', async () => {
    const { element, host } = await render();

    await press(element, 'Change, item 2');
    expect(rows(element)).toEqual([]);
    expect(item().getAttribute('aria-label')).toBe('Change item 2');
    expect(textOf(item())).toContain('Asked before: 20 EA, needed by 12 Jan 2027');
    await press(element, 'Cancel changing this item');

    await press(element, 'Change, item 1');
    expect(document.activeElement).toBe(fieldByLabel(item(), 'Description'));
    // The item itself stays the company's item it is: only what is asked of it changes.
    expect(textOf(item())).not.toContain('One of your own items');
    await expectNoAxeViolations(element);
    typeInto(fieldByLabel(item(), 'Quantity'), '15');
    await chooseOption(item(), 'Unit', 'SET');
    typeInto(fieldByLabel(item(), 'Specification'), 'Flanged ends');
    await press(item(), 'Change item');

    expect(item()).toBeNull();
    expect(textOf(rows(element)[0])).toContain('15 SET');
    expect(textOf(rows(element)[0])).toContain('Quantity was 10');
    expect(textOf(rows(element)[0])).toContain('Unit was EA');
    expect(textOf(rows(element)[0])).toContain('Specification changed');
    expect(host.rows()[0].now).toMatchObject({ itemId: 41, itemCode: 'ITM-001', quantity: 15, unitId: 8 });
  });

  it('adds one of the company\'s items, which fills in its description and its unit', async () => {
    const { element, host } = await render();

    await press(element, 'Add item');
    await expectNoAxeViolations(element);
    expect(document.activeElement).toBe(fieldByLabel(item(), 'Item'));
    await chooseFromLookup(item(), 'Item', 'gas', 'Gasket');
    await vi.waitFor(() => expect(fieldByLabel(item(), 'Description').value).toBe('Gasket'));
    typeInto(fieldByLabel(item(), 'Quantity'), '4');
    await press(item(), 'Add item');

    const added = rows(element)[2];
    expect(textOf(added)).toContain('New item');
    expect(textOf(added)).toContain('ITM-077');
    expect(textOf(added)).toContain('4 SET');
    expect(host.rows()[2]).toMatchObject({ before: null, now: { itemId: 77, itemCode: 'ITM-077', description: 'Gasket', quantity: 4, unitId: 8, unitCode: 'SET' } });
  });

  it('adds an item that is only described, changes it again, and takes it away for good', async () => {
    const { element, host } = await render();

    await press(element, 'Add item');
    typeInto(fieldByLabel(item(), 'Description'), 'Mounting kit');
    typeInto(fieldByLabel(item(), 'Quantity'), '1');
    await press(item(), 'Add item');

    await press(element, 'Change, the added item Mounting kit');
    expect(item().getAttribute('aria-label')).toBe('Change the added item');
    expect(textOf(item())).not.toContain('Asked before');
    typeInto(fieldByLabel(item(), 'Quantity'), '2');
    await press(item(), 'Change item');
    expect(textOf(rows(element)[2])).toContain('New item');
    expect(host.rows()[2].now).toMatchObject({ itemId: null, description: 'Mounting kit', quantity: 2, unitId: null, unitCode: null });

    await press(element, 'Remove, the added item Mounting kit');
    expect(host.rows().length).toBe(2);
  });

  it('asks for a description and a quantity that can be counted', async () => {
    const { element, host } = await render();

    await press(element, 'Add item');
    typeInto(fieldByLabel(item(), 'Quantity'), '0');
    await press(item(), 'Add item');

    expect(fieldByLabel(item(), 'Description').getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement).toBe(fieldByLabel(item(), 'Description'));
    expect(fieldByLabel(item(), 'Quantity').getAttribute('aria-invalid')).toBe('true');
    expect(host.rows().length).toBe(2);
  });

  it('keeps the unit an item has although it is no longer offered', async () => {
    const { element, host } = await render();
    host.rows.set(rowsOf([quotationLine(1, { unitId: 99, unitCode: 'OLD' })]));
    await settle();

    await press(element, 'Change, item 1');
    typeInto(fieldByLabel(item(), 'Quantity'), '11');
    await press(item(), 'Change item');

    expect(host.rows()[0].now).toMatchObject({ unitId: 99, unitCode: 'OLD', quantity: 11 });
  });

  it('gives the keyboard back to where the item was opened from, and leaves the item as it was when it is cancelled', async () => {
    const { element, host } = await render();
    const before = host.rows();

    // Nothing was typed: nothing to ask about.
    await press(element, 'Change, item 2');
    await press(item(), 'Cancel changing this item');
    expect(ask).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(buttonByName(element, 'Change, item 2'));

    await press(element, 'Change, item 2');
    typeInto(fieldByLabel(item(), 'Quantity'), '999');
    ask.mockResolvedValueOnce(false);
    await press(item(), 'Cancel changing this item');
    expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Discard changes?', confirmLabel: 'Discard' }));
    expect(fieldByLabel(item(), 'Quantity').value).toBe('999');

    await press(item(), 'Cancel changing this item');
    expect(host.rows()).toBe(before);
    expect(document.activeElement).toBe(buttonByName(element, 'Change, item 2'));

    await press(element, 'Change, item 1');
    typeInto(fieldByLabel(item(), 'Quantity'), '3');
    await press(item(), 'Change item');
    expect(document.activeElement).toBe(buttonByName(element, 'Change, item 1'));

    await press(element, 'Add item');
    await press(item(), 'Cancel adding an item');
    expect(document.activeElement).toBe(buttonByName(element, 'Add item'));
  });

  it('is done with the item at Enter in a line of text, which would have saved the whole window, and leaves the Enter of a list to the list', async () => {
    const { element, host } = await render();
    const enter = async (field: HTMLElement) => {
      const event = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
      field.dispatchEvent(event);
      await settle();
      return event.defaultPrevented;
    };

    await press(element, 'Add item');
    // In the list of a search, Enter chooses.
    await lookupOptionsFor(item(), 'Item', 'gas');
    await enter(fieldByLabel(item(), 'Item'));
    expect(fieldByLabel(item(), 'Description').value).toBe('Gasket');
    expect(host.rows().length).toBe(2);

    // In a text of several lines it is a new line.
    expect(await enter(fieldByLabel(item(), 'Specification'))).toBe(false);
    typeInto(fieldByLabel(item(), 'Quantity'), '5');
    expect(await enter(fieldByLabel(item(), 'Quantity'))).toBe(true);
    expect(host.rows()[2].now).toMatchObject({ itemId: 77, quantity: 5 });
  });

  it('is part of the form of the window while it is open: what was typed is unsaved, what is wrong is wrong, and nothing of it is left behind', async () => {
    const { element, host } = await render();

    await press(element, 'Change, item 1');
    expect([host.form.dirty, host.form.valid]).toEqual([false, true]);
    typeInto(fieldByLabel(item(), 'Quantity'), 'ten');
    expect([host.form.dirty, host.form.valid]).toEqual([true, false]);

    await press(item(), 'Cancel changing this item');
    expect([host.form.dirty, host.form.valid]).toEqual([false, true]);
    expect(Object.keys(host.form.controls)).toEqual(['subject']);
  });
});
