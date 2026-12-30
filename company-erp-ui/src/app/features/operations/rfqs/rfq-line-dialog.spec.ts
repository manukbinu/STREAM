import { HttpErrorResponse } from '@angular/common/http';
import { FormControl } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { ManufacturerSearch } from '@erp/core';
import { ModalService, PERMISSION_CHECKER } from '@erp/ui';
import { Subject, lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFromLookup } from '../../../../testing/lookup';
import { chipsOf, chooseMany, optionsOf } from '../../../../testing/multi-select';
import { MAKE_ITEMS_PERMISSION, RfqLineDialog, nextFree, quantity, type RfqLineDialogData } from './rfq-line-dialog';
import type { ItemChoice, RfqLineRow, SupplierResolution } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const ITEM: ItemChoice = { id: 4, code: 'SED-I004', name: 'Hex bolt M8', unitId: 2, unitCode: 'PCS' };
const OTHER_ITEM: ItemChoice = { id: 5, code: 'SED-I005', name: 'Hex nut M8', unitId: 3, unitCode: 'KG' };

const SUPPLIERS: SupplierResolution = {
  basis: 'manufacturer',
  suppliers: [
    { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
    { id: 8, code: 'SED-S008', name: 'Sample Trading FZE' },
  ],
};

const LINE: RfqLineRow = {
  id: 21,
  customerLineReference: '10',
  itemId: 4,
  itemCode: 'SED-I004',
  itemName: 'Hex bolt M8',
  newItem: null,
  customerMaterialNumber: 'AE-100',
  description: 'Hex bolt M8 x 40',
  quantity: 12.5,
  unitId: 2,
  unitCode: 'PCS',
  requiredDate: '2026-12-15',
  specification: 'Stainless steel.',
  manufacturerName: 'Acme Fasteners',
  partNumber: 'AF-100',
  details: [{ label: 'Tag no.', value: 'P-101' }],
  certificates: [],
  suppliers: SUPPLIERS,
};

const CE = { id: 1, code: 'CE', name: 'CE marking', description: null };
const BREATHING = { id: 2, code: 'BRE', name: 'Breathing test', description: null };
const VALVE = { id: 3, code: 'VLV', name: 'Valve test', description: 'Pressure test.' };

const MAKING: RfqLineRow = {
  ...LINE,
  itemId: null,
  itemCode: null,
  itemName: null,
  suppliers: null,
  newItem: { code: 'SED-I010', name: 'Gasket 80 mm', productGroupId: 7, manufacturerId: 6 },
};

describe('quantity', () => {
  const check = (text: string) => quantity(new FormControl(text));

  it('accepts a number with up to three decimals', () => {
    for (const text of ['1', '12', '12.5', '0.125', ' 7 ', '999999999999.999']) {
      expect(check(text), text).toBeNull();
    }
  });

  it('leaves nothing at all to the field being required', () => {
    expect(check('')).toBeNull();
    expect(check('   ')).toBeNull();
  });

  it('does not take a number with more decimals, with a comma, with letters, or with a sign', () => {
    for (const text of ['1.2345', '12,5', 'twelve', '-3', '1e3', '.5', '1.', '1 000']) {
      expect(check(text), text).toEqual({ quantityFormat: true });
    }
  });

  it('does not take nothing', () => {
    expect(check('0')).toEqual({ quantityZero: true });
    expect(check('0.000')).toEqual({ quantityZero: true });
  });
});

describe('nextFree', () => {
  it('keeps the ID when no line has asked for it', () => {
    expect(nextFree('SED-I002', [])).toBe('SED-I002');
    expect(nextFree('SED-I002', ['SED-I010'])).toBe('SED-I002');
  });

  it('goes on to the next number that no line has asked for, keeping the width of the number', () => {
    expect(nextFree('SED-I002', ['SED-I002'])).toBe('SED-I003');
    expect(nextFree('SED-I002', ['sed-i002', ' SED-I003 '])).toBe('SED-I004');
    expect(nextFree('ITEM-9', ['ITEM-9'])).toBe('ITEM-10');
  });

  it('leaves an ID that does not end in a number as it is', () => {
    expect(nextFree('GASKET', ['GASKET'])).toBe('GASKET');
  });
});

describe('RfqLineDialog', () => {
  const findItems = vi.fn();
  const suppliersOfItem = vi.fn();
  const nextItemCode = vi.fn();
  const units = vi.fn();
  const productGroups = vi.fn();
  const certificates = vi.fn();
  /** What `ManufacturerSearch` does for the new item's Manufacturer: what the server finds for what was typed, and the label of the one the line holds. */
  const findManufacturers = vi.fn();
  const manufacturerByIds = vi.fn();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    allowed = () => true;
    findItems.mockReset().mockReturnValue(of([ITEM, OTHER_ITEM]));
    suppliersOfItem.mockReset().mockReturnValue(of(SUPPLIERS));
    nextItemCode.mockReset().mockReturnValue(of('SED-I002'));
    units.mockReset().mockReturnValue(
      of([
        { id: 2, code: 'PCS', name: 'Pieces' },
        { id: 3, code: 'KG', name: 'Kilogram' },
      ]),
    );
    productGroups.mockReset().mockReturnValue(
      of([
        { id: 6, level: 'main', number: '14', description: 'Sealing', mainGroup: null },
        {
          id: 7,
          level: 'sub',
          number: '1410',
          description: 'Gaskets',
          mainGroup: { id: 6, number: '14', description: 'Sealing' },
        },
        {
          id: 8,
          level: 'sub',
          number: '1420',
          description: 'Fasteners',
          mainGroup: { id: 6, number: '14', description: 'Sealing' },
        },
      ]),
    );
    const MAKERS = [
      { value: 6, label: '29010420 · Acme Fasteners', description: 'DE' },
      { value: 9, label: 'Seal Co' },
    ];
    // Every certificate until the line has an item; then those of the item (4: CE and BRE, 5: CE and VLV) or of the new item's group.
    certificates.mockReset().mockImplementation((scope: { itemId?: number; productGroupId?: number }) =>
      of(scope.itemId === 4 ? [BREATHING, CE] : scope.itemId === 5 ? [CE, VALVE] : scope.productGroupId === 7 ? [CE] : [BREATHING, CE, VALVE]),
    );
    findManufacturers.mockReset().mockImplementation((term: string) => of(MAKERS.filter((maker) => maker.label.toLowerCase().includes(term.toLowerCase()))));
    manufacturerByIds.mockReset().mockImplementation((id: number) => of(MAKERS.find((maker) => maker.value === id) ?? null));
    TestBed.configureTestingModule({
      providers: [
        {
          provide: RfqsApi,
          useValue: {
            findItems,
            suppliersOfItem,
            nextItemCode,
            units,
            productGroups,
            certificates,
          },
        },
        { provide: ManufacturerSearch, useValue: { lookupSearch: findManufacturers, lookupResolve: manufacturerByIds } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const asked = () => textOf(dialog().querySelector('.asked') as Element);
  const lookup = () => dialog().querySelector('erp-lookup input') as HTMLInputElement;
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
  const makeItem = () => dialog().querySelector('erp-checkbox input[type="checkbox"]') as HTMLInputElement | null;
  const hasText = (text: string) => textOf(dialog()).includes(text);
  const selectText = (label: string) => textOf([...dialog().querySelectorAll('erp-select')].find((each) => textOf(each).startsWith(label)) as Element);

  async function open(line: RfqLineRow | null = null, extra: Partial<RfqLineDialogData> = {}) {
    const ref = TestBed.inject(ModalService).open<RfqLineDialog, RfqLineRow, RfqLineDialogData>(RfqLineDialog, {
      title: line === null ? 'Add line' : 'Edit line 1',
      mode: line === null ? 'create' : 'edit',
      size: 'lg',
      data: { line, ...extra },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** Types into the item lookup, waits for the server's answer to be offered, and presses the option. */
  async function chooseItem(typed: string, option: string) {
    typeInto(lookup(), typed);
    await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
    const found = options().find((candidate) => textOf(candidate).includes(option));
    if (found === undefined) {
      throw new Error(`No option "${option}". Options: ${options().map((candidate) => textOf(candidate)).join(' | ')}`);
    }
    found.click();
  }

  async function fillInTheBasics(description = 'Gasket 80 mm', amount = '4') {
    typeInto(field('Description'), description);
    typeInto(field('Quantity'), amount);
  }

  const save = () => buttonByName(dialog(), 'Save').click();

  describe('what is asked for', () => {
    it('asks for the description and the quantity, and says so, without closing', async () => {
      const ref = await open();
      const closed = vi.fn();
      ref.closed.subscribe(closed);

      save();

      await vi.waitFor(() => expect(hasText('Description is required.')).toBe(true));
      expect(hasText('Quantity is required.')).toBe(true);
      expect(closed).not.toHaveBeenCalled();
      expect(dialog()).toBeTruthy();
    });

    it('wants a quantity that is more than nothing, with at most three decimals', async () => {
      await open();
      await fillInTheBasics('Gasket', '0');

      save();
      await vi.waitFor(() => expect(hasText('The quantity must be greater than zero.')).toBe(true));

      typeInto(field('Quantity'), '1.2345');
      save();
      await vi.waitFor(() => expect(hasText('Enter the quantity as a number with at most three decimals, such as 12.5.')).toBe(true));
    });

    it('puts the line together from what was typed, with the spaces round it taken off and what is blank left out', async () => {
      const ref = await open();
      typeInto(field('Description'), '  Gasket 80 mm  ');
      typeInto(field('Quantity'), ' 4.250 ');
      typeInto(field('Customer\'s line ref.'), ' 20 ');
      typeInto(field('Needed by'), '2026-12-15');
      await chooseOption(dialog(), 'Unit of measure', 'KG');

      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toEqual({
        id: null,
        customerLineReference: '20',
        itemId: null,
        itemCode: null,
        itemName: null,
        newItem: null,
        customerMaterialNumber: null,
        description: 'Gasket 80 mm',
        quantity: 4.25,
        unitId: 3,
        unitCode: 'KG',
        requiredDate: '2026-12-15',
        specification: null,
        manufacturerName: null,
        partNumber: null,
        details: [],
        certificates: [],
        suppliers: null,
      });
    });

    it('keeps the id of the line it changes, and everything it was not told to change', async () => {
      const ref = await open(LINE);

      typeInto(field('Quantity'), '20');
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toEqual({ ...LINE, quantity: 20 });
    });

    it('is filled in with the line it changes', async () => {
      await open(LINE);

      expect(field('Description').value).toBe('Hex bolt M8 x 40');
      expect(field('Quantity').value).toBe('12.5');
      expect(field('Customer\'s line ref.').value).toBe('10');
      expect(field('Customer\'s material no.').value).toBe('AE-100');
      expect(field('Needed by').value).toBe('2026-12-15');
      expect(field('Specification').value).toBe('Stainless steel.');
      expect(field('Manufacturer').value).toBe('Acme Fasteners');
      expect(field('Part number').value).toBe('AF-100');
      expect(selectText('Unit of measure')).toContain('PCS');
    });

    it('keeps the unit a line has even when it is no longer on offer', async () => {
      const ref = await open({ ...LINE, unitId: 9, unitCode: 'BOX' });

      expect(selectText('Unit of measure')).toContain('BOX');
      save();
      const saved = await lastValueFrom(ref.closed);
      expect(saved?.unitId).toBe(9);
      expect(saved?.unitCode).toBe('BOX');
    });

    it('counts the characters of the specification against its limit', async () => {
      await open();

      expect(hasText('0 / 4000')).toBe(true);
    });
  });

  describe('the item', () => {
    it('searches the items as the person types, and shows each as its ID and name', async () => {
      await open();

      typeInto(lookup(), 'bolt');
      await vi.waitFor(() => expect(findItems).toHaveBeenCalledWith('bolt'));
      await vi.waitFor(() => expect(options().map((option) => textOf(option))).toEqual(['SED-I004 — Hex bolt M8', 'SED-I005 — Hex nut M8']));
    });

    it('says who is asked about the item that is chosen, by their IDs and names, and where they were found', async () => {
      await open();

      await chooseItem('bolt', 'SED-I004');

      await vi.waitFor(() => expect(asked()).toBe('Asked of: SED-S003 · Example Supplies LLC; SED-S008 · Sample Trading FZE — through the manufacturer'));
      expect(suppliersOfItem).toHaveBeenCalledWith(4, null, null);
    });

    it.each([
      ['item', 'named on the item'],
      ['manufacturer_self', 'the manufacturer itself'],
      ['document', "named in the customer's document"],
      ['several', 'through the manufacturer, the item or the document'],
    ] as const)('says when they are found %s', async (basis, words) => {
      suppliersOfItem.mockReturnValue(of({ basis, suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] }));
      await open();

      await chooseItem('bolt', 'SED-I004');

      await vi.waitFor(() => expect(asked()).toBe(`Asked of: SED-S003 · Example Supplies LLC — ${words}`));
    });

    it('says when no supplier is found for the item', async () => {
      suppliersOfItem.mockReturnValue(of({ basis: null, suppliers: [] }));
      await open();

      await chooseItem('bolt', 'SED-I004');

      await vi.waitFor(() => expect(asked()).toBe('No supplier found. Name one on the item, or name its manufacturer on this line.'));
    });

    it('says a supplier by its ID and name, and never how to reach it, whatever the server sends with it', async () => {
      suppliersOfItem.mockReturnValue(
        of({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', email: 'sales@example-supplies.test', phone: '02 555 0100' }] }),
      );
      const ref = await open();
      await fillInTheBasics();

      await chooseItem('bolt', 'SED-I004');
      await vi.waitFor(() => expect(asked()).toContain('SED-S003'));
      save();
      const saved = await lastValueFrom(ref.closed);

      for (const hidden of ['sales@example-supplies.test', '02 555 0100']) {
        expect(dialog()?.textContent ?? '').not.toContain(hidden);
        expect(JSON.stringify(saved)).not.toContain(hidden);
      }
      expect(saved?.suppliers).toEqual({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] });
    });

    it('says nothing, and keeps no suppliers, when they cannot be looked at', async () => {
      suppliersOfItem.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 403, error: { code: 'forbidden' } })));
      const ref = await open();
      await fillInTheBasics();

      await chooseItem('bolt', 'SED-I004');
      await vi.waitFor(() => expect(suppliersOfItem).toHaveBeenCalled());
      await vi.waitFor(() => expect(asked()).toBe(''));
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toMatchObject({ itemId: 4, itemCode: 'SED-I004', itemName: 'Hex bolt M8', suppliers: null });
    });

    it('fills in the description with the name of the item, and its unit, when the line has neither yet', async () => {
      await open();

      await chooseItem('bolt', 'SED-I004');

      await vi.waitFor(() => expect(field('Description').value).toBe('Hex bolt M8'));
      expect(selectText('Unit of measure')).toContain('PCS');
    });

    it('leaves what was typed as it is when an item is chosen', async () => {
      await open();
      typeInto(field('Description'), 'Bolts for the flange');
      await chooseOption(dialog(), 'Unit of measure', 'KG');

      await chooseItem('bolt', 'SED-I004');

      await vi.waitFor(() => expect(suppliersOfItem).toHaveBeenCalled());
      expect(field('Description').value).toBe('Bolts for the flange');
      expect(selectText('Unit of measure')).toContain('KG');
    });

    it('saves the line with the item it names, and its suppliers by ID and name', async () => {
      const ref = await open();
      await fillInTheBasics('Bolts', '40');

      await chooseItem('bolt', 'SED-I004');
      await vi.waitFor(() => expect(asked()).toContain('SED-S003'));
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toMatchObject({ itemId: 4, itemCode: 'SED-I004', itemName: 'Hex bolt M8', newItem: null, suppliers: SUPPLIERS, unitId: 2, unitCode: 'PCS' });
    });

    it('waits for the answer about the suppliers before it closes, so that the line is saved with them', async () => {
      const answer = new Subject<SupplierResolution>();
      suppliersOfItem.mockReturnValue(answer);
      const ref = await open();
      await fillInTheBasics('Bolts', '40');
      await chooseItem('bolt', 'SED-I004');
      await vi.waitFor(() => expect(asked()).toBe('Looking for suppliers…'));

      save();
      answer.next(SUPPLIERS);
      answer.complete();
      const saved = await lastValueFrom(ref.closed);

      expect(saved?.suppliers).toEqual(SUPPLIERS);
    });

    it('lets the answer for the item chosen last count, not one that arrives late for an earlier one', async () => {
      const first = new Subject<SupplierResolution>();
      suppliersOfItem.mockImplementation((id: number) =>
        id === 4 ? first : of({ basis: 'several', suppliers: [{ id: 9, code: 'SED-S009', name: 'Ninth Supplies LLC' }] }),
      );
      await open();
      await chooseItem('bolt', 'SED-I004');
      await vi.waitFor(() => expect(asked()).toBe('Looking for suppliers…'));

      await chooseItem('nut', 'SED-I005');
      await vi.waitFor(() =>
        expect(asked()).toBe('Asked of: SED-S009 · Ninth Supplies LLC — through the manufacturer, the item or the document'),
      );
      first.next(SUPPLIERS);
      first.complete();

      expect(asked()).toBe('Asked of: SED-S009 · Ninth Supplies LLC — through the manufacturer, the item or the document');
    });

    it('shows the item a line already has, and the suppliers it knows, without asking for them again', async () => {
      await open(LINE);

      expect(lookup().value).toBe('SED-I004 — Hex bolt M8');
      expect(asked()).toBe('Asked of: SED-S003 · Example Supplies LLC; SED-S008 · Sample Trading FZE — through the manufacturer');
      expect(suppliersOfItem).not.toHaveBeenCalled();
    });

    it('asks again, with what the line now says, when the manufacturer it names is changed, and saves the line with that answer', async () => {
      const ref = await open(LINE);
      suppliersOfItem.mockReturnValue(of({ basis: 'manufacturer', suppliers: [{ id: 9, code: 'SED-S009', name: 'Ninth Supplies LLC' }] }));

      typeInto(field('Manufacturer'), 'Guided Example');
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(suppliersOfItem).toHaveBeenCalledTimes(1);
      expect(suppliersOfItem.mock.calls[0].slice(0, 2)).toEqual([4, 'Guided Example']);
      expect(saved?.suppliers?.suppliers.map((supplier) => supplier.code)).toEqual(['SED-S009']);
    });

    it('takes the item away, and the suppliers with it', async () => {
      const ref = await open(LINE);

      (dialog().querySelector('erp-lookup .clear button') as HTMLButtonElement).click();
      await vi.waitFor(() => expect(asked()).toBe(''));
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toMatchObject({ id: 21, itemId: null, itemCode: null, itemName: null, suppliers: null });
    });
  });

  describe('a new item', () => {
    it('is offered to a person who may make one, while no item is chosen', async () => {
      await open();

      expect(makeItem()).not.toBeNull();
      expect(hasText('Make a new item for this line')).toBe(true);
    });

    it('is not offered to a person who may not make items', async () => {
      allowed = (code) => code !== MAKE_ITEMS_PERMISSION;
      await open();

      expect(makeItem()).toBeNull();
      expect(hasText('Make a new item')).toBe(false);
    });

    it('is not offered once an item is chosen', async () => {
      await open();
      await chooseItem('bolt', 'SED-I004');

      await vi.waitFor(() => expect(makeItem()).toBeNull());
    });

    it('asks for nothing about it, and asks nobody, until the box is ticked', async () => {
      const ref = await open();
      await fillInTheBasics();

      expect(hasText('Item name')).toBe(false);
      expect(nextItemCode).not.toHaveBeenCalled();
      expect(productGroups).not.toHaveBeenCalled();
      expect(findManufacturers).not.toHaveBeenCalled();
      expect(manufacturerByIds).not.toHaveBeenCalled();
      save();
      const saved = await lastValueFrom(ref.closed);
      expect(saved?.newItem).toBeNull();
    });

    it('shows its ID, name, group and manufacturer, with the next free ID and the description for a name, and says what is made when', async () => {
      await open();
      typeInto(field('Description'), 'Gasket 80 mm');

      makeItem()?.click();

      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      expect(field('Item name').value).toBe('Gasket 80 mm');
      expect(hasText('The next free number. You can change it.')).toBe(true);
      expect(
        hasText(
          "The item is made when you save the RFQ, with this line's specification, unit and part number, and the customer's material number is remembered on it so the next RFQ finds it by itself.",
        ),
      ).toBe(true);
      expect(selectText('Group')).toContain('Group');
      // The manufacturer is looked for on the server as the person types: nothing is asked until then.
      expect(field('Manufacturer').getAttribute('role')).toBe('combobox');
      expect(field('Manufacturer').getAttribute('placeholder')).toBe('Search by ID, name or other name');
      expect(productGroups).toHaveBeenCalledOnce();
      expect(findManufacturers).not.toHaveBeenCalled();
    });

    it('leaves the ID to be typed, with the format said, when there is none to follow yet', async () => {
      nextItemCode.mockReturnValue(of(null));
      await open();

      makeItem()?.click();

      await vi.waitFor(() => expect(hasText('Up to 30 letters, digits, hyphens or underscores.')).toBe(true));
      expect(field('Item ID').value).toBe('');
    });

    it('waits while the box is ticked: a line names an item or asks for a new one, never both', async () => {
      await open();
      expect(lookup().disabled).toBe(false);

      makeItem()?.click();
      await vi.waitFor(() => expect(lookup().disabled).toBe(true));

      makeItem()?.click();
      await vi.waitFor(() => expect(lookup().disabled).toBe(false));
    });

    it('asks for its ID and name, and for an ID that is letters, digits, hyphens and underscores', async () => {
      nextItemCode.mockReturnValue(of(null));
      await open();
      await fillInTheBasics();
      makeItem()?.click();
      await vi.waitFor(() => expect(hasText('Item ID')).toBe(true));
      typeInto(field('Item name'), '');

      save();
      await vi.waitFor(() => expect(hasText('Item ID is required.')).toBe(true));
      expect(hasText('Item name is required.')).toBe(true);

      typeInto(field('Item ID'), 'SED I 2');
      save();
      await vi.waitFor(() => expect(hasText('An item ID is letters, digits, hyphens and underscores, with no spaces.')).toBe(true));
    });

    it('saves the line asking for it, with the group and manufacturer chosen, and no item', async () => {
      const ref = await open();
      await fillInTheBasics('Gasket 80 mm', '4');
      makeItem()?.click();
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      typeInto(field('Item name'), '  Gasket   80 mm  ');
      await vi.waitFor(() => expect(productGroups).toHaveBeenCalled());
      await chooseOption(dialog(), 'Group', 'Gaskets');
      await chooseFromLookup(dialog(), 'Manufacturer', 'seal', 'Seal Co');
      expect(findManufacturers).toHaveBeenCalledWith('seal');

      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toMatchObject({
        itemId: null,
        itemCode: null,
        itemName: null,
        suppliers: null,
        newItem: { code: 'SED-I002', name: 'Gasket 80 mm', productGroupId: 7, manufacturerId: 9 },
      });
    });

    it('is ticked, and filled in, for a line that already asks for one, without asking for an ID', async () => {
      const ref = await open(MAKING);

      expect(makeItem()?.checked).toBe(true);
      expect(field('Item ID').value).toBe('SED-I010');
      expect(field('Item name').value).toBe('Gasket 80 mm');
      // The manufacturer the line holds is named by asking the server for its id.
      await vi.waitFor(() => expect(field('Manufacturer').value).toBe('29010420 · Acme Fasteners'));
      expect(manufacturerByIds).toHaveBeenCalledWith(6);
      expect(lookup().disabled).toBe(true);
      expect(nextItemCode).not.toHaveBeenCalled();
      save();
      const saved = await lastValueFrom(ref.closed);
      expect(saved).toEqual(MAKING);
    });

    it('asks for no item at all once the box is cleared, whatever was typed in it', async () => {
      const ref = await open(MAKING);
      typeInto(field('Item ID'), '');

      makeItem()?.click();
      await vi.waitFor(() => expect(lookup().disabled).toBe(false));
      expect(hasText('Item name')).toBe(false);
      save();
      const saved = await lastValueFrom(ref.closed);

      // The ID that was emptied is no reason to refuse a line that does not ask for an item.
      expect(saved).toMatchObject({ itemId: null, newItem: null });
    });

    it('proposes the next ID that no other line is asking for, and refuses one that another line is asking for', async () => {
      const ref = await open(null, { otherNewItemCodes: ['SED-I002'] });
      await fillInTheBasics();

      makeItem()?.click();
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I003'));

      typeInto(field('Item ID'), 'sed-i002');
      save();
      await vi.waitFor(() => expect(hasText('Another line of this RFQ already makes an item with this ID.')).toBe(true));
      expect(field('Item ID').getAttribute('aria-invalid')).toBe('true');

      typeInto(field('Item ID'), 'SED-I011');
      save();
      const saved = await lastValueFrom(ref.closed);
      expect(saved?.newItem?.code).toBe('SED-I011');
    });
  });

  describe('the certificates', () => {
    const chips = () => chipsOf(dialog(), 'Certificates');

    it('offers every certificate until the line has an item, and says so', async () => {
      await open();

      expect(certificates).toHaveBeenCalledWith({});
      expect(hasText('Every certificate, until the line has an item.')).toBe(true);
      expect(await optionsOf(dialog(), 'Certificates')).toEqual(['BRE — Breathing test', 'CE — CE marking', 'VLV — Valve testPressure test.']);
    });

    it('offers those of the item that is chosen, and keeps the chosen ones on the line by code', async () => {
      const ref = await open();
      await fillInTheBasics();

      await chooseItem('bolt', 'SED-I004');
      await vi.waitFor(() => expect(certificates).toHaveBeenCalledWith({ itemId: 4 }));
      await chooseMany(dialog(), 'Certificates', 'CE — CE marking');
      await chooseMany(dialog(), 'Certificates', 'BRE — Breathing test');
      save();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.certificates).toEqual([
        { id: 2, code: 'BRE', name: 'Breathing test' },
        { id: 1, code: 'CE', name: 'CE marking' },
      ]);
    });

    it('takes off what is not for the new item when the item changes, and says which', async () => {
      const ref = await open({ ...LINE, certificates: [{ id: 2, code: 'BRE', name: 'Breathing test' }, { id: 1, code: 'CE', name: 'CE marking' }] });
      await vi.waitFor(() => expect(certificates).toHaveBeenCalledWith({ itemId: 4 }));

      await chooseItem('nut', 'SED-I005');

      await vi.waitFor(() => expect(hasText('Taken off, because they are not for this product: BRE.')).toBe(true));
      await vi.waitFor(() => expect(chips()).toEqual(['CE — CE marking']));
      save();
      const saved = await lastValueFrom(ref.closed);
      expect(saved?.certificates).toEqual([{ id: 1, code: 'CE', name: 'CE marking' }]);
    });

    it('keeps what the line already asks for while its item stays, even when it is no longer offered', async () => {
      const ref = await open({ ...LINE, certificates: [{ id: 9, code: 'OLD', name: 'Old test' }] });

      await vi.waitFor(() => expect(chips()).toEqual(['OLD — Old test']));
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved?.certificates).toEqual([{ id: 9, code: 'OLD', name: 'Old test' }]);
    });

    it('asks for those of the group of an item that is about to be made', async () => {
      await open(MAKING);

      await vi.waitFor(() => expect(certificates).toHaveBeenCalledWith({ productGroupId: 7 }));
      expect(await optionsOf(dialog(), 'Certificates')).toEqual(['CE — CE marking']);
    });
  });

  describe('more details', () => {
    const groups = () => [...dialog().querySelectorAll<HTMLElement>('[role="group"][aria-label^="Detail"]')];
    const inputsOf = (index: number) => [...groups()[index].querySelectorAll('input')];
    const addDetail = () => buttonByName(dialog(), 'Add detail').click();

    it('starts with none, and adds a label and a value for each detail', async () => {
      await open();
      expect(groups()).toHaveLength(0);

      addDetail();
      addDetail();

      await vi.waitFor(() => expect(groups()).toHaveLength(2));
      expect(inputsOf(0)).toHaveLength(2);
    });

    it('is filled in with the details a line has, and takes one away by its button', async () => {
      const ref = await open({ ...LINE, details: [{ label: 'Tag no.', value: 'P-101' }, { label: 'Drawing', value: 'D-7' }] });
      expect(groups()).toHaveLength(2);
      expect(inputsOf(0).map((input) => input.value)).toEqual(['Tag no.', 'P-101']);

      buttonByName(dialog(), 'Remove detail 1').click();
      await vi.waitFor(() => expect(groups()).toHaveLength(1));
      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved?.details).toEqual([{ label: 'Drawing', value: 'D-7' }]);
    });

    it('sends the details trimmed, and leaves out a detail that has nothing in it', async () => {
      const ref = await open();
      await fillInTheBasics();
      addDetail();
      addDetail();
      await vi.waitFor(() => expect(groups()).toHaveLength(2));
      typeInto(inputsOf(0)[0], '  Tag no. ');
      typeInto(inputsOf(0)[1], ' P-101  ');

      save();
      const saved = await lastValueFrom(ref.closed);

      expect(saved?.details).toEqual([{ label: 'Tag no.', value: 'P-101' }]);
    });

    it('wants a label for a value', async () => {
      await open();
      await fillInTheBasics();
      addDetail();
      await vi.waitFor(() => expect(groups()).toHaveLength(1));
      typeInto(inputsOf(0)[1], 'P-101');

      save();

      await vi.waitFor(() => expect(hasText('Label is required.')).toBe(true));
      typeInto(inputsOf(0)[0], 'Tag no.');
      save();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
    });

    it('takes no more than thirty', async () => {
      await open();

      for (let count = 0; count < 30; count++) {
        addDetail();
      }

      await vi.waitFor(() => expect(groups()).toHaveLength(30));
      const add = buttonByName(dialog(), 'Add detail');
      expect(add.disabled || add.getAttribute('aria-disabled') === 'true').toBe(true);
    });
  });

  it('has no accessibility violations', async () => {
    await open(LINE);
    await vi.waitFor(() => expect(asked()).toContain('SED-S003'));

    await expectNoAxeViolations(dialog());
  });

  it('has none with a new item either', async () => {
    await open(MAKING);

    await expectNoAxeViolations(dialog());
  });
});
