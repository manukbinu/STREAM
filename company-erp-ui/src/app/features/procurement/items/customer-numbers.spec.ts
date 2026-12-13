import { TestBed } from '@angular/core/testing';
import { ModalService } from '@erp/ui';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { CustomerNumbers } from './customer-numbers';
import { normalisedNumber } from './customer-number-dialog';
import type { CustomerChoice, CustomerPartNumber } from './item-models';

const ACME: CustomerChoice = { id: 11, code: 'SED-C001', name: 'Acme Energy LLC' };
const NORTHWIND: CustomerChoice = { id: 12, code: 'SED-C002', name: 'Northwind Power' };

const FIRST: CustomerPartNumber = { id: 31, customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: 'AE-100' };
const SECOND: CustomerPartNumber = { id: 32, customerId: 12, customerCode: 'SED-C002', customerName: 'Northwind Power', materialNumber: 'NW-7' };

const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());

afterEach(() => TestBed.inject(ModalService).closeAll());

describe('CustomerNumbers', () => {
  function render(codes: readonly CustomerPartNumber[] = [], customers: readonly CustomerChoice[] = [ACME, NORTHWIND], editable = true) {
    const fixture = TestBed.createComponent(CustomerNumbers);
    fixture.componentRef.setInput('codes', codes);
    fixture.componentRef.setInput('customers', customers);
    fixture.componentRef.setInput('editable', editable);
    const changed = vi.fn();
    fixture.componentInstance.codesChange.subscribe(changed);
    fixture.detectChanges();
    return { element: fixture.nativeElement as HTMLElement, changed };
  }

  it('says what the numbers are while there are none', () => {
    const { element } = render();

    expect(textOf(element)).toContain('No customer part numbers yet');
    expect(textOf(element)).toContain('The numbers your customers call this item by.');
  });

  it('shows each customer by its ID and name, with the number it gives the item', () => {
    const { element } = render([FIRST, SECOND]);

    for (const text of ['Customer', 'Customer\'s part number', 'SED-C001 — Acme Energy LLC', 'AE-100', 'SED-C002 — Northwind Power', 'NW-7']) {
      expect(textOf(element)).toContain(text);
    }
  });

  it('adds a number through its dialog, naming the customer as the table does', async () => {
    const { element, changed } = render([FIRST]);

    buttonByName(element, 'Add customer part number').click();
    await dialogIsOpen();
    await chooseOption(dialog(), 'Customer', 'SED-C002 — Northwind Power');
    typeInto(fieldByLabel(dialog(), 'Customer\'s part number'), '  NW  7 ');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([FIRST, { id: null, customerId: 12, customerCode: 'SED-C002', customerName: 'Northwind Power', materialNumber: 'NW 7' }]));
  });

  it('asks for the customer and the number', async () => {
    const { element, changed } = render();

    buttonByName(element, 'Add customer part number').click();
    await dialogIsOpen();
    buttonByName(dialog(), 'Save').click();

    // A select says it in words of its own: it does not name itself in the sentence, as a text field does.
    await vi.waitFor(() => expect(textOf(dialog())).toContain('This field is required.'));
    expect(textOf(dialog())).toContain('Customer\'s part number is required.');
    expect(changed).not.toHaveBeenCalled();
  });

  it('does not take a number longer than a hundred characters', async () => {
    const { element, changed } = render();

    buttonByName(element, 'Add customer part number').click();
    await dialogIsOpen();
    await chooseOption(dialog(), 'Customer', 'SED-C001');
    typeInto(fieldByLabel(dialog(), 'Customer\'s part number'), 'x'.repeat(101));
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('must be at most 100 characters.'));
    expect(changed).not.toHaveBeenCalled();
  });

  it('keeps the dialog open and says so when the customer has the number on this item already, whatever its case', async () => {
    const { element, changed } = render([FIRST]);

    buttonByName(element, 'Add customer part number').click();
    await dialogIsOpen();
    await chooseOption(dialog(), 'Customer', 'SED-C001');
    typeInto(fieldByLabel(dialog(), 'Customer\'s part number'), ' ae-100 ');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('This customer already has this part number for the item.'));
    expect(changed).not.toHaveBeenCalled();
  });

  it('lets another customer have the same number', async () => {
    const { element, changed } = render([FIRST]);

    buttonByName(element, 'Add customer part number').click();
    await dialogIsOpen();
    await chooseOption(dialog(), 'Customer', 'SED-C002');
    typeInto(fieldByLabel(dialog(), 'Customer\'s part number'), 'AE-100');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(changed).toHaveBeenCalledTimes(1));
  });

  it('changes a number in its own dialog, filled in with what the row says', async () => {
    const { element, changed } = render([FIRST, SECOND]);

    buttonByName(element, 'Edit, SED-C001 AE-100').click();
    await dialogIsOpen();
    expect(fieldByLabel(dialog(), 'Customer\'s part number').value).toBe('AE-100');
    expect(textOf(dialog())).toContain('SED-C001 — Acme Energy LLC');
    typeInto(fieldByLabel(dialog(), 'Customer\'s part number'), 'AE-101');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([{ ...FIRST, materialNumber: 'AE-101' }, SECOND]));
  });

  it('keeps the customer a row has even though it is no longer offered', async () => {
    const { element, changed } = render([FIRST], [NORTHWIND]);

    buttonByName(element, 'Edit, SED-C001 AE-100').click();
    await dialogIsOpen();
    expect(textOf(dialog())).toContain('SED-C001 — Acme Energy LLC');
    typeInto(fieldByLabel(dialog(), 'Customer\'s part number'), 'AE-102');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([{ ...FIRST, materialNumber: 'AE-102' }]));
  });

  it('takes a row away', () => {
    const { element, changed } = render([FIRST, SECOND]);

    buttonByName(element, 'Remove, SED-C001 AE-100').click();

    expect(changed).toHaveBeenCalledWith([SECOND]);
  });

  it('offers nothing to change when it is only being looked at', () => {
    const { element } = render([FIRST], [ACME, NORTHWIND], false);

    expect(textOf(element)).toContain('AE-100');
    expect(textOf(element)).not.toContain('Add customer part number');
    expect(() => buttonByName(element, 'Edit, SED-C001 AE-100')).toThrow();
    expect(() => buttonByName(element, 'Remove, SED-C001 AE-100')).toThrow();
  });

  it('has no accessibility violations', async () => {
    const { element } = render([FIRST, SECOND]);

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations in its dialog either', async () => {
    const { element } = render([FIRST]);

    buttonByName(element, 'Edit, SED-C001 AE-100').click();
    await dialogIsOpen();

    await expectNoAxeViolations(dialog());
  });
});

describe('normalisedNumber', () => {
  it('is how the server compares customers\' numbers: without the spaces round it or inside it more than one, whatever the case', () => {
    expect(normalisedNumber('  ae   100 ')).toBe('AE 100');
    expect(normalisedNumber('AE 100')).toBe('AE 100');
  });
});
