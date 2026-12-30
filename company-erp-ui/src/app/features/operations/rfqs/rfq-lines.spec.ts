import { TestBed } from '@angular/core/testing';
import { ModalService, PERMISSION_CHECKER } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { MAKE_ITEMS_PERMISSION } from './rfq-line-dialog';
import { RfqLines } from './rfq-lines';
import { MAX_LINES, type RfqLineRow, type SupplierResolution } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const line = (overrides: Partial<RfqLineRow> = {}): RfqLineRow => ({
  id: 1,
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
  specification: null,
  manufacturerName: null,
  partNumber: null,
  details: [],
  certificates: [],
  suppliers: {
    basis: 'manufacturer',
    suppliers: [
      { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
      { id: 8, code: 'SED-S008', name: 'Sample Trading FZE' },
    ],
  },
  ...overrides,
});

describe('RfqLines', () => {
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        {
          provide: RfqsApi,
          useValue: {
            units: () => of([{ id: 2, code: 'PCS', name: 'Pieces' }]),
            productGroups: () => of([]),
            certificates: () => of([]),
            findItems: () => of([]),
            nextItemCode: () => of(null),
            suppliersOfItem: () => of({ basis: null, suppliers: [] }),
          },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  /** `windows` is what the window that holds the lines says about the Item window: whether the items it lacks can be made there, and whether that is being done now. */
  function render(lines: readonly RfqLineRow[], editable = true, windows: { readonly can?: boolean; readonly adding?: boolean } = {}) {
    const fixture = TestBed.createComponent(RfqLines);
    fixture.componentRef.setInput('lines', lines);
    fixture.componentRef.setInput('editable', editable);
    fixture.componentRef.setInput('canAddItems', windows.can ?? false);
    fixture.componentRef.setInput('addingItems', windows.adding ?? false);
    const changed = vi.fn();
    const requested = vi.fn();
    fixture.componentInstance.linesChange.subscribe(changed);
    fixture.componentInstance.itemsRequested.subscribe(requested);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, changed, requested };
  }

  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')];
  const cells = (row: HTMLElement) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell));
  const menuItems = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')];
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());

  describe('the table', () => {
    it('has a column for what a line says, and the suppliers of its item', () => {
      const { element } = render([line()]);

      expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual([
        '#',
        "Customer's line ref.",
        "Customer's material no.",
        'Description',
        'Item',
        'Certificates',
        'Quantity',
        'Needed by',
        'Suppliers',
        'Actions',
      ]);
    });

    it('shows a line with its place, what was asked for, its item, its quantity with the unit, the date it is needed and its suppliers', () => {
      const { element } = render([line()]);

      // The last cell is the row's buttons, which have names and no text.
      expect(cells(rows(element)[0])).toEqual(['1', '10', 'AE-100', 'Hex bolt M8 x 40', 'SED-I004 — Hex bolt M8', '—No certificates', '12.5 PCS', '15 Dec 2026', 'SED-S003 · Example Supplies LLCSED-S008 · Sample Trading FZE', '']);
      expect(buttonByName(element, 'Edit, Line 1')).toBeTruthy();
      expect(buttonByName(element, 'Delete, Line 1')).toBeTruthy();
    });

    it('writes a quantity as it is read, with the unit if there is one', () => {
      const { element } = render([line({ quantity: 1500, unitCode: 'KG' }), line({ id: 2, quantity: 0.125, unitId: null, unitCode: null, requiredDate: null })]);

      const [first, second] = rows(element).map(cells);
      expect(first[6]).toBe('1,500 KG');
      expect(second[6]).toBe('0.125');
      expect(second[7]).toBe('');
    });

    it('shows the certificates a line asks for by their codes, with their names for a screen reader', () => {
      const { element } = render([line({ certificates: [{ id: 1, code: 'CE', name: 'CE marking' }, { id: 2, code: 'ISO', name: 'ISO 9001' }] })]);

      expect(cells(rows(element)[0])[5]).toBe('CECE markingISOISO 9001');
      expect([...element.querySelectorAll('[aria-label="Certificates"] li')]).toHaveLength(2);
    });

    it('says what to add when there are no lines', () => {
      const { element } = render([]);

      expect(textOf(element)).toContain('No lines yet');
      expect(textOf(element)).toContain('Add the items the customer asked for.');
    });

    it('counts the lines from one, in the order they are held', () => {
      const { element } = render([line({ description: 'First' }), line({ id: 2, description: 'Second' }), line({ id: null, description: 'Third' })]);

      expect(rows(element).map((row) => cells(row).slice(0, 4).join('|'))).toEqual(['1|10|AE-100|First', '2|10|AE-100|Second', '3|10|AE-100|Third']);
    });
  });

  describe('the item of a line', () => {
    it('says an item that is only asked for is new, with the ID it will have', () => {
      const { element } = render([line({ itemId: null, itemCode: null, itemName: null, suppliers: null, newItem: { code: 'SED-I010', name: 'Gasket', productGroupId: null, manufacturerId: null } })]);

      expect(cells(rows(element)[0])[4]).toBe('New itemSED-I010');
    });

    it('says a line has no item yet when it has none', () => {
      const { element } = render([line({ itemId: null, itemCode: null, itemName: null, suppliers: null })]);

      expect(cells(rows(element)[0])[4]).toBe('No item yet');
    });
  });

  describe('an item that is asked for without an ID', () => {
    it('is shown as a new item whose ID is given when the RFQ is saved', () => {
      const { element } = render([line({ itemId: null, itemCode: null, itemName: null, suppliers: null, newItem: { code: '', name: 'Gasket', productGroupId: null, manufacturerId: null } })]);

      expect(cells(rows(element)[0])[4]).toBe('New itemID given when saved');
    });
  });

  describe('making new items for the lines that have none', () => {
    const withoutItem = (overrides: Partial<RfqLineRow> = {}) => line({ itemId: null, itemCode: null, itemName: null, suppliers: null, ...overrides });

    it('asks for one for each line that has none, named as the line is, with the ID left for the server to give', () => {
      const { element, changed } = render([line({ description: 'Hex bolt' }), withoutItem({ id: 2, description: '  Gasket   80 mm\n   spiral wound  ' }), withoutItem({ id: null, description: 'x'.repeat(250) })]);

      buttonByName(element, 'Make new items for the lines without one').click();

      const made = changed.mock.lastCall?.[0] as RfqLineRow[];
      expect(made[0]).toEqual(line({ description: 'Hex bolt' }));
      expect(made[1].newItem).toEqual({ code: '', name: 'Gasket 80 mm spiral wound', productGroupId: null, manufacturerId: null });
      expect(made[2].newItem).toEqual({ code: '', name: 'x'.repeat(200), productGroupId: null, manufacturerId: null });
      // The lines are otherwise as they were: they name no item, because they ask for one.
      expect(made[1]).toMatchObject({ id: 2, itemId: null, quantity: 12.5, unitId: 2 });
    });

    it('leaves a line that asked for an item as it asked, and one that has an item alone', () => {
      const asked = withoutItem({ id: 2, newItem: { code: 'SED-I010', name: 'Gasket', productGroupId: 7, manufacturerId: 6 } });
      const { element, changed } = render([line(), asked, withoutItem({ id: 3 })]);

      buttonByName(element, 'Make new items for the lines without one').click();

      const made = changed.mock.lastCall?.[0] as RfqLineRow[];
      expect(made[0]).toEqual(line());
      expect(made[1]).toBe(asked);
      expect(made[2].newItem?.code).toBe('');
    });

    it('is offered only while some line has no item, and no more once they all have or have asked for one', () => {
      const none = render([line(), line({ id: 2 })]);
      const some = render([line(), withoutItem({ id: 2 })]);
      const asked = render([line(), withoutItem({ id: 2, newItem: { code: '', name: 'Gasket', productGroupId: null, manufacturerId: null } })]);

      expect(() => buttonByName(none.element, 'Make new items for the lines without one')).toThrow();
      expect(buttonByName(some.element, 'Make new items for the lines without one')).toBeTruthy();
      expect(() => buttonByName(asked.element, 'Make new items for the lines without one')).toThrow();
    });

    it('is not offered to a person who may not make items: the dialog does not offer them either', () => {
      allowed = (code) => code !== MAKE_ITEMS_PERMISSION;
      const { element } = render([withoutItem()]);

      expect(() => buttonByName(element, 'Make new items for the lines without one')).toThrow();
      expect(buttonByName(element, 'Add line')).toBeTruthy();
    });

    it('is not offered when the lines are only being looked at', () => {
      const { element } = render([withoutItem()], false);

      expect(() => buttonByName(element, 'Make new items for the lines without one')).toThrow();
    });

    it('leaves the window of such a line as it is: it asks for an ID, which it proposes when the box is ticked', async () => {
      const blank = withoutItem({ id: 3, newItem: { code: '', name: 'Seal', productGroupId: null, manufacturerId: null } });
      const { element } = render([withoutItem({ id: 2, newItem: { code: 'SED-I010', name: 'Gasket', productGroupId: null, manufacturerId: null } }), blank]);

      buttonByName(element, 'Edit, Line 2').click();
      await dialogIsOpen();

      expect(fieldByLabel(dialog(), 'Item ID').value).toBe('');
      expect(fieldByLabel(dialog(), 'Item name').value).toBe('Seal');
    });
  });

  describe('adding the missing items in the Item window', () => {
    const withoutItem = (overrides: Partial<RfqLineRow> = {}) => line({ itemId: null, itemCode: null, itemName: null, suppliers: null, ...overrides });
    const NAME = 'Add the missing items';

    it('asks for the windows when it is pressed, and changes no line itself', () => {
      const { element, changed, requested } = render([line(), withoutItem({ id: 2 })], true, { can: true });

      buttonByName(element, NAME).click();

      expect(requested).toHaveBeenCalledTimes(1);
      expect(changed).not.toHaveBeenCalled();
    });

    it('is offered only while some line has no item, and not for lines that have one or have asked for one', () => {
      const none = render([line(), line({ id: 2 })], true, { can: true });
      const some = render([line(), withoutItem({ id: 2 })], true, { can: true });
      const asked = render([line(), withoutItem({ id: 2, newItem: { code: '', name: 'Gasket', productGroupId: null, manufacturerId: null } })], true, { can: true });

      expect(() => buttonByName(none.element, NAME)).toThrow();
      expect(buttonByName(some.element, NAME)).toBeTruthy();
      expect(() => buttonByName(asked.element, NAME)).toThrow();
    });

    it('is offered next to the other two, and before them', () => {
      const { element } = render([withoutItem()], true, { can: true });

      // By the name each has for a person who cannot see it: "Add line" is a button that says "Add".
      expect([...element.querySelectorAll('.actions button')].map((button) => button.getAttribute('aria-label') ?? textOf(button))).toEqual([NAME, 'Make new items for the lines without one', 'Add line']);
    });

    it('is offered only where the window that holds the lines says the Item window can be opened', () => {
      const { element } = render([withoutItem()]);

      expect(() => buttonByName(element, NAME)).toThrow();
      // The older way is what is left, as it was.
      expect(buttonByName(element, 'Make new items for the lines without one')).toBeTruthy();
    });

    it('is not offered when the lines are only being looked at', () => {
      const { element } = render([withoutItem()], false, { can: true });

      expect(() => buttonByName(element, NAME)).toThrow();
    });

    it('waits while the windows are being gone through, as the buttons that would change the lines do, and cannot be pressed again', () => {
      const { element, requested } = render([withoutItem()], true, { can: true, adding: true });

      expect(buttonByName(element, NAME).getAttribute('aria-busy')).toBe('true');
      expect(buttonByName(element, 'Make new items for the lines without one').disabled).toBe(true);
      expect(buttonByName(element, 'Add line').disabled).toBe(true);

      buttonByName(element, NAME).click();
      expect(requested).not.toHaveBeenCalled();
    });

    it('has no accessibility violations', async () => {
      const { element } = render([line(), withoutItem({ id: 2 })], true, { can: true });

      await expectNoAxeViolations(element);
    });
  });

  describe('the suppliers of a line', () => {
    const suppliersOf = (element: HTMLElement) => [...rows(element)[0].querySelectorAll('td')].at(-2) as HTMLElement;

    it('shows them by their IDs and names, in the order they come', () => {
      const { element } = render([line()]);

      expect([...suppliersOf(element).querySelectorAll('li')].map((chip) => textOf(chip))).toEqual(['SED-S003 · Example Supplies LLC', 'SED-S008 · Sample Trading FZE']);
    });

    it('says where they were found, to the eye and to a screen reader', () => {
      for (const [basis, words] of [
        ['item', 'Suppliers named on the item'],
        ['manufacturer', 'Suppliers found through the manufacturer'],
        ['manufacturer_self', 'The manufacturer itself'],
        ['document', "The supplier named in the customer's document"],
        ['several', 'Suppliers found through the manufacturer, the item or the document'],
      ] as const) {
        const { element } = render([line({ suppliers: { basis, suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] } })]);

        expect(suppliersOf(element).querySelector('ul')?.getAttribute('aria-label'), basis).toBe(words);
      }
    });

    it('never shows how to reach a supplier, its e-mail or its phone, whatever the answer carries', () => {
      const answer = {
        basis: 'item',
        suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', email: 'sales@example-supplies.test', phone: '02 555 0100' }],
      } as unknown as SupplierResolution;
      const { element } = render([line({ suppliers: answer })]);

      expect(textOf(element)).toContain('SED-S003');
      for (const hidden of ['sales@example-supplies.test', '02 555 0100']) {
        expect(textOf(element)).not.toContain(hidden);
        expect(element.innerHTML).not.toContain(hidden);
      }
    });

    it('says that none was found for an item that has none, in quieter words', () => {
      const { element } = render([line({ suppliers: { basis: null, suppliers: [] } })]);

      expect(textOf(suppliersOf(element))).toBe('No supplier found');
      expect(suppliersOf(element).querySelector('.muted')).not.toBeNull();
    });

    it('shows a dash for a line with no item, and for one whose suppliers could not be looked at', () => {
      const { element } = render([line({ itemId: null, itemCode: null, itemName: null, suppliers: null }), line({ id: 2, suppliers: null })]);

      for (const row of rows(element)) {
        const cell = [...row.querySelectorAll('td')].at(-2) as HTMLElement;
        expect(cell.querySelector('[aria-hidden="true"]')?.textContent).toBe('—');
        expect(cell.querySelectorAll('li').length).toBe(0);
      }
    });
  });

  describe('changing the lines', () => {
    it('removes a line from the list that is sent, and the ones after it count from where it was', () => {
      const lines = [line({ description: 'First' }), line({ id: 2, description: 'Second' }), line({ id: 3, description: 'Third' })];
      const { fixture, element, changed } = render(lines);

      buttonByName(element, 'Delete, Line 2').click();

      expect(changed).toHaveBeenCalledOnce();
      const remaining = changed.mock.lastCall?.[0] as RfqLineRow[];
      expect(remaining.map((each) => each.description)).toEqual(['First', 'Third']);

      fixture.componentRef.setInput('lines', remaining);
      fixture.detectChanges();
      expect(rows(element).map((row) => cells(row)[0] + cells(row)[3])).toEqual(['1First', '2Third']);
    });

    it('moves a line up and down, by its menu', async () => {
      const lines = [line({ description: 'First' }), line({ id: 2, description: 'Second' }), line({ id: 3, description: 'Third' })];
      const { element, changed } = render(lines);

      buttonByName(element, 'More actions, Line 2').click();
      await vi.waitFor(() => expect(menuItems().map((item) => textOf(item))).toEqual(['Move up', 'Move down']));
      menuItems()[0].click();

      expect((changed.mock.lastCall?.[0] as RfqLineRow[]).map((each) => each.description)).toEqual(['Second', 'First', 'Third']);
    });

    it('moves a line down', async () => {
      const lines = [line({ description: 'First' }), line({ id: 2, description: 'Second' })];
      const { element, changed } = render(lines);

      buttonByName(element, 'More actions, Line 1').click();
      await vi.waitFor(() => expect(menuItems().map((item) => textOf(item))).toEqual(['Move down']));
      menuItems()[0].click();

      expect((changed.mock.lastCall?.[0] as RfqLineRow[]).map((each) => each.description)).toEqual(['Second', 'First']);
    });

    it('cannot move the first line up or the last line down, and a lone line cannot move at all', async () => {
      const { element } = render([line({ description: 'First' }), line({ id: 2, description: 'Second' })]);

      buttonByName(element, 'More actions, Line 2').click();
      await vi.waitFor(() => expect(menuItems().map((item) => textOf(item))).toEqual(['Move up']));

      const alone = render([line()]);
      expect(() => buttonByName(alone.element, 'More actions, Line 1')).toThrow();
    });

    it('adds a line from the small window, at the end', async () => {
      const { element, changed } = render([line()]);

      buttonByName(element, 'Add line').click();
      await dialogIsOpen();
      typeInto(fieldByLabel(dialog(), 'Description'), 'Gasket 80 mm');
      typeInto(fieldByLabel(dialog(), 'Quantity'), '4');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalled());
      const next = changed.mock.lastCall?.[0] as RfqLineRow[];
      expect(next).toHaveLength(2);
      expect(next[1]).toMatchObject({ id: null, description: 'Gasket 80 mm', quantity: 4, itemId: null, newItem: null });
      expect(next[0]).toEqual(line());
    });

    it('changes a line in the same window, filled in with what it has, and keeps its place and its id', async () => {
      const { element, changed } = render([line({ description: 'First' }), line({ id: 2, description: 'Second', quantity: 3 })]);

      buttonByName(element, 'Edit, Line 2').click();
      await dialogIsOpen();
      expect(fieldByLabel(dialog(), 'Description').value).toBe('Second');
      expect(fieldByLabel(dialog(), 'Quantity').value).toBe('3');
      typeInto(fieldByLabel(dialog(), 'Quantity'), '5');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalled());
      const next = changed.mock.lastCall?.[0] as RfqLineRow[];
      expect(next.map((each) => [each.id, each.description, each.quantity])).toEqual([
        [1, 'First', 12.5],
        [2, 'Second', 5],
      ]);
    });

    it('changes nothing when the window is cancelled', async () => {
      const { element, changed } = render([line()]);

      buttonByName(element, 'Edit, Line 1').click();
      await dialogIsOpen();
      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      expect(changed).not.toHaveBeenCalled();
    });

    // Five hundred rows are drawn: under the load of a whole run that takes more than the default five seconds of a test.
    it('offers no more than the lines an RFQ can have', () => {
      const lines = Array.from({ length: MAX_LINES }, (_, index) => line({ id: index + 1, description: `Line ${index + 1}` }));
      const { element } = render(lines);

      const add = buttonByName(element, 'Add line');
      expect(add.disabled || add.getAttribute('aria-disabled') === 'true').toBe(true);
    }, 30_000);
  });

  it('offers nothing to change when it is only being looked at', () => {
    const { element } = render([line()], false);

    expect(textOf(element)).toContain('Hex bolt M8 x 40');
    expect(textOf(element)).toContain('SED-S003');
    expect(element.querySelectorAll('button')).toHaveLength(0);
    expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).not.toContain('Actions');
  });

  it('has no accessibility violations', async () => {
    const { element } = render([
      line(),
      line({ id: 2, itemId: null, itemCode: null, itemName: null, suppliers: null, newItem: { code: 'SED-I010', name: 'Gasket', productGroupId: null, manufacturerId: null } }),
      line({ id: 3, suppliers: { basis: null, suppliers: [] } }),
    ]);

    await expectNoAxeViolations(element);
  });
});
