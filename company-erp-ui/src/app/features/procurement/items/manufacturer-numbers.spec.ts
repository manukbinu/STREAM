import { TestBed } from '@angular/core/testing';
import { ManufacturerSearch, type ManufacturerChoice } from '@erp/core';
import type { LookupOption } from '@erp/ui';
import { Subject, of, throwError, type Observable } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf, typeInto } from '../../../../testing/dom';
import { chooseManufacturer, fieldNamed, manufacturerOfLine, numberOfLine, readLines, wordsUnder } from '../../../../testing/item-lines';
import { MANUFACTURER_NUMBERS, MAX_MANUFACTURERS_PER_ITEM, type ItemManufacturer, type ManufacturerNumberValues } from './item-models';
import { lineValue, manufacturerLinesFrom, type ManufacturerLineValue } from './manufacturer-lines';
import { ManufacturerNumbers } from './manufacturer-numbers';

const ACME: ManufacturerChoice = { id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' };
const BOLT: ManufacturerChoice = { id: 7, code: null, name: 'Bolt & Co', countryCode: null };
const NORTHWIND: ManufacturerChoice = { id: 8, code: '29010999', name: 'Northwind Valves', countryCode: 'US' };
const MAKERS = [ACME, BOLT, NORTHWIND];

const labelOf = (maker: ManufacturerChoice): string => (maker.code ? `${maker.code} · ${maker.name}` : maker.name);
const optionOf = (maker: ManufacturerChoice): LookupOption<number> => ({ value: maker.id, label: labelOf(maker) });

/** The numbers of a line, none given. */
const NO_NUMBERS = Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, ''])) as ManufacturerNumberValues<string>;

/** The numbers of one line of an item, each of its own kind and line, so that a number that lands in another cell is seen: "modelNumber of line 2". */
const numbersOfLine = (line: number): ManufacturerNumberValues<string> =>
  Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, `${key} of line ${line}`])) as ManufacturerNumberValues<string>;

/** The numbers of a manufacturer of an item as the server says them: the ones given, and none for the others. */
const sentNumbers = (given: Partial<ManufacturerNumberValues>): ManufacturerNumberValues => Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, given[key] ?? null])) as ManufacturerNumberValues;

/** What the cells of a line say for these numbers, in the order of the columns. */
const cellsOf = (numbers: ManufacturerNumberValues<string>): string[] => MANUFACTURER_NUMBERS.map(({ key }) => numbers[key]);

/** The manufacturers an item has, as the server writes them with it: each with the label it is named by and the numbers it gives the item. */
const HELD: readonly ItemManufacturer[] = [
  { id: 6, name: labelOf(ACME), ...sentNumbers({ partNumber: 'AF-100', modelNumber: 'M-7' }) },
  { id: 7, name: labelOf(BOLT), ...sentNumbers({}) },
];
const VALUES: readonly ManufacturerLineValue[] = [lineValue(6, { partNumber: 'AF-100', modelNumber: 'M-7' }), lineValue(7)];

describe('ManufacturerNumbers', () => {
  const lookupSearch = vi.fn<(term: string) => Observable<readonly LookupOption<number>[]>>();
  const lookupResolve = vi.fn<(id: number) => Observable<LookupOption<number> | null>>();

  beforeEach(() => {
    lookupSearch.mockReset().mockImplementation((term) => of(MAKERS.filter((maker) => labelOf(maker).toLowerCase().includes(term.toLowerCase())).map(optionOf)));
    lookupResolve.mockReset().mockImplementation((id) => of(MAKERS.filter((maker) => maker.id === id).map(optionOf)[0] ?? null));
    TestBed.configureTestingModule({ providers: [{ provide: ManufacturerSearch, useValue: { lookupSearch, lookupResolve } }] });
  });

  function render(values: readonly ManufacturerLineValue[] = [], known: readonly ItemManufacturer[] = HELD, editable = true) {
    const lines = manufacturerLinesFrom(values);
    const fixture = TestBed.createComponent(ManufacturerNumbers);
    fixture.componentRef.setInput('lines', lines);
    fixture.componentRef.setInput('known', known);
    fixture.componentRef.setInput('editable', editable);
    fixture.detectChanges();
    return { fixture, lines, element: fixture.nativeElement as HTMLElement };
  }

  /** The tests below change what the table holds: what it draws follows once the change has been seen. */
  const seen = async (fixture: { detectChanges(): void }) => {
    fixture.detectChanges();
    await vi.waitFor(() => fixture.detectChanges());
  };

  const headings = (element: HTMLElement) => [...element.querySelectorAll('thead th')].map((heading) => textOf(heading));

  describe('what it shows', () => {
    it('says what the table is for while there are no lines, and offers Add line', () => {
      const { element } = render();

      expect(textOf(element)).toContain('No manufacturers yet');
      expect(textOf(element)).toContain('The manufacturers this item may come from, each with the numbers it gives the item.');
      expect(buttonByName(element, 'Add line')).toBeTruthy();
    });

    it('has these columns, in this order, and a last one for taking a line away', () => {
      const { element } = render(VALUES);

      // The words are written out once, here, so that calling a column something else is seen: everything else follows MANUFACTURER_NUMBERS.
      expect(headings(element)).toEqual(['Sl. no.', 'Manufacturer', 'Part number', 'Model number', 'Serial number', 'Drawing number', 'Position number', 'Tag number', 'Assembly number', 'Actions']);
      expect(element.querySelector('table')?.getAttribute('aria-label')).toBe('Manufacturer part numbers');
    });

    it('has a column for each of the numbers of a manufacturer, in the order of the list that says them, called what it calls them', () => {
      const { element } = render(VALUES);

      expect(headings(element)).toEqual(['Sl. no.', 'Manufacturer', ...MANUFACTURER_NUMBERS.map(({ label }) => label), 'Actions']);
    });

    it('numbers the lines from 1, in the order they are held', async () => {
      const { fixture, element } = render([...VALUES, lineValue(8)]);
      await seen(fixture);

      expect(readLines(element).map((line) => line.number)).toEqual(['1', '2', '3']);
    });

    it('puts the manufacturer of a line in its Manufacturer cell, named as the server named it, and each of its numbers in the cell of its own column', async () => {
      const known: readonly ItemManufacturer[] = [
        { id: 6, name: labelOf(ACME), ...sentNumbers(numbersOfLine(1)) },
        { id: 8, name: labelOf(NORTHWIND), ...sentNumbers({ tagNumber: 'TG-9' }) },
      ];
      const { fixture, element } = render(known.map((maker) => lineValue(maker.id, maker)), known);
      await seen(fixture);

      await vi.waitFor(() =>
        expect(readLines(element)).toEqual([
          { number: '1', manufacturer: '29010420 · Acme Fasteners', numbers: cellsOf(numbersOfLine(1)) },
          { number: '2', manufacturer: '29010999 · Northwind Valves', numbers: cellsOf({ ...NO_NUMBERS, tagNumber: 'TG-9' }) },
        ]),
      );
    });

    it('names every cell for a screen reader by what it holds and the line it is on', () => {
      const { element } = render(VALUES);

      expect(manufacturerOfLine(element, 2).getAttribute('role')).toBe('combobox');
      for (const { label } of MANUFACTURER_NUMBERS) {
        expect(numberOfLine(element, label, 2)).toBeTruthy();
      }
      expect(numberOfLine(element, 'Model number', 1).value).toBe('M-7');
      expect(buttonByName(element, 'Remove line 1')).toBeTruthy();
      expect(buttonByName(element, 'Remove line 2')).toBeTruthy();
    });

    it('asks the server nothing to name the manufacturers the item has: it was told their labels with the item', async () => {
      const { fixture, element } = render(VALUES);
      await seen(fixture);
      await vi.waitFor(() => expect(manufacturerOfLine(element, 2).value).toBe('Bolt & Co'));

      expect(lookupResolve).not.toHaveBeenCalled();
      expect(lookupSearch).not.toHaveBeenCalled();
    });

    it('asks the server, once, for the name of a manufacturer the item was not told the label of, and shows it as soon as it is answered', async () => {
      const answer = new Subject<LookupOption<number> | null>();
      lookupResolve.mockReturnValue(answer);
      const { fixture, element } = render([lineValue(8, { partNumber: 'NV-3' })], []);
      await seen(fixture);

      expect(lookupResolve).toHaveBeenCalledExactlyOnceWith(8);
      // Not its bare id while it is being named.
      expect(manufacturerOfLine(element, 1).value).toBe('');
      expect(manufacturerOfLine(element, 1).getAttribute('aria-busy')).toBe('true');

      answer.next(optionOf(NORTHWIND));
      answer.complete();

      await vi.waitFor(() => expect(manufacturerOfLine(element, 1).value).toBe('29010999 · Northwind Valves'));
    });

    it('shows the id of a manufacturer the server cannot name, so that the line can still be seen and taken away', async () => {
      lookupResolve.mockReturnValue(throwError(() => new Error('down')));
      const { fixture, element } = render([lineValue(8)], []);
      await seen(fixture);

      await vi.waitFor(() => expect(manufacturerOfLine(element, 1).value).toBe('8'));
    });
  });

  describe('adding lines', () => {
    it('adds an empty line at the end, and puts the focus in its Manufacturer cell', async () => {
      const { fixture, lines, element } = render(VALUES);
      await seen(fixture);

      buttonByName(element, 'Add line').click();
      await seen(fixture);

      expect(lines.length).toBe(3);
      await vi.waitFor(() => expect(document.activeElement).toBe(manufacturerOfLine(element, 3)));
      expect(readLines(element)[2]).toEqual({ number: '3', manufacturer: '', numbers: cellsOf(NO_NUMBERS) });
    });

    it('adds as many lines as the person likes, each named for the line it is', async () => {
      const { fixture, lines, element } = render();

      for (let added = 1; added <= 4; added++) {
        buttonByName(element, 'Add line').click();
        await seen(fixture);
        await vi.waitFor(() => expect(document.activeElement).toBe(manufacturerOfLine(element, added)));
      }

      expect(lines.length).toBe(4);
      expect(readLines(element).map((line) => line.number)).toEqual(['1', '2', '3', '4']);
      expect(numberOfLine(element, 'Assembly number', 4)).toBeTruthy();
    });

    it('counts adding a line as a change, so that closing the window asks first', async () => {
      const { fixture, lines, element } = render(VALUES);
      expect(lines.dirty).toBe(false);

      buttonByName(element, 'Add line').click();
      await seen(fixture);

      expect(lines.dirty).toBe(true);
    });

    it('starts a window that has no line with the empty state, and takes it away once there is one', async () => {
      const { fixture, element } = render();

      buttonByName(element, 'Add line').click();
      await seen(fixture);

      expect(textOf(element)).not.toContain('No manufacturers yet');
      expect(readLines(element)).toHaveLength(1);
    });

    it('does not offer another line when the item has as many manufacturers as there can be', async () => {
      const many = Array.from({ length: MAX_MANUFACTURERS_PER_ITEM }, (_, index) => lineValue(1000 + index));
      const { fixture, lines, element } = render(many, many.map((line) => ({ id: line.manufacturerId as number, name: `Maker ${line.manufacturerId}`, ...sentNumbers({}) })));
      await seen(fixture);

      expect(textOf(element)).toContain(`An item has at most ${MAX_MANUFACTURERS_PER_ITEM} manufacturers.`);
      expect(buttonByName(element, 'Add line').disabled).toBe(true);
      buttonByName(element, 'Add line').click();
      expect(lines.length).toBe(MAX_MANUFACTURERS_PER_ITEM);

      buttonByName(element, `Remove line ${MAX_MANUFACTURERS_PER_ITEM}`).click();
      await seen(fixture);
      expect(buttonByName(element, 'Add line').disabled).toBe(false);
      expect(textOf(element)).not.toContain('manufacturers.');
    }, 60_000);
  });

  describe('choosing a manufacturer and typing its numbers', () => {
    it('searches the server as the person types, and offers what it finds by ID and name', async () => {
      const { fixture, element } = render([lineValue(null)], []);
      await seen(fixture);
      expect(lookupSearch).not.toHaveBeenCalled();

      typeInto(manufacturerOfLine(element, 1), 'acme');

      await vi.waitFor(() => expect(lookupSearch).toHaveBeenCalledWith('acme'), { timeout: 3000 });
      await vi.waitFor(() => expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['29010420 · Acme Fasteners']));
    });

    it('puts what is chosen into the line, and each number into the key of the cell it was typed in, and nowhere else', async () => {
      const { fixture, lines, element } = render(VALUES);
      await seen(fixture);

      await chooseManufacturer(element, 2, 'north', 'Northwind Valves');
      for (const { key, label } of MANUFACTURER_NUMBERS) {
        typeInto(numberOfLine(element, label, 2), `${key} typed`);
      }

      await vi.waitFor(() =>
        expect(lines.getRawValue()).toEqual([
          { ...lineValue(6, { partNumber: 'AF-100', modelNumber: 'M-7' }) },
          { ...lineValue(8, Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, `${key} typed`]))) },
        ]),
      );
      await vi.waitFor(() =>
        expect(readLines(element)[1]).toEqual({ number: '2', manufacturer: '29010999 · Northwind Valves', numbers: MANUFACTURER_NUMBERS.map(({ key }) => `${key} typed`) }),
      );
    });

    it('counts a change in a cell as a change, so that closing the window asks first', async () => {
      const { fixture, lines, element } = render(VALUES);
      await seen(fixture);
      expect(lines.dirty).toBe(false);

      typeInto(numberOfLine(element, 'Tag number', 1), 'TG-1');

      expect(lines.dirty).toBe(true);
    });

    it.each(MANUFACTURER_NUMBERS.map(({ key, label, max }) => ({ key, label, max })))(
      'does not take a $label longer than $max characters, and says so by the line it is on',
      async ({ label, max }) => {
        const { fixture, lines, element } = render(VALUES);
        await seen(fixture);

        typeInto(numberOfLine(element, label, 2), 'P'.repeat(max + 1));
        lines.markAllAsTouched();
        await seen(fixture);

        expect(lines.valid).toBe(false);
        await vi.waitFor(() => expect(wordsUnder(numberOfLine(element, label, 2))).toContain(`${label} of line 2 must be at most ${max} characters.`));
        expect(numberOfLine(element, label, 2).getAttribute('aria-invalid')).toBe('true');
        expect(numberOfLine(element, label, 1).getAttribute('aria-invalid')).toBeNull();
      },
    );
  });

  describe('the rules of a line', () => {
    it('marks the second line when it has the manufacturer of an earlier one, and says which line has it', async () => {
      const { fixture, lines, element } = render(VALUES);
      await seen(fixture);

      await chooseManufacturer(element, 2, 'acme', 'Acme Fasteners');

      await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 2))).toContain('This manufacturer is already on line 1.'));
      expect(manufacturerOfLine(element, 2).getAttribute('aria-invalid')).toBe('true');
      expect(manufacturerOfLine(element, 1).getAttribute('aria-invalid')).toBeNull();
      expect(lines.valid).toBe(false);
    });

    it('takes the mark away from a line whose twin is taken away', async () => {
      const { fixture, lines, element } = render([...VALUES, lineValue(6)]);
      await seen(fixture);
      lines.markAllAsTouched();
      await seen(fixture);
      await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 3))).toContain('This manufacturer is already on line 1.'));

      buttonByName(element, 'Remove line 1').click();
      await seen(fixture);

      await vi.waitFor(() => expect(manufacturerOfLine(element, 2).getAttribute('aria-invalid')).toBeNull());
      expect(wordsUnder(manufacturerOfLine(element, 2))).not.toContain('already');
      expect(lines.valid).toBe(true);
    });

    it('says the new place of the earlier line when the lines before it are taken away', async () => {
      const { fixture, lines, element } = render([lineValue(8), ...VALUES, lineValue(7)]);
      await seen(fixture);
      lines.markAllAsTouched();
      await seen(fixture);
      await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 4))).toContain('This manufacturer is already on line 3.'));

      buttonByName(element, 'Remove line 1').click();
      await seen(fixture);

      await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 3))).toContain('This manufacturer is already on line 2.'));
    });

    it.each(MANUFACTURER_NUMBERS.map(({ key, label }) => ({ key, label })))(
      'marks a line that has a $label and no manufacturer, as soon as the person has been to its manufacturer, and not when the manufacturer is chosen',
      async ({ label }) => {
        const { fixture, lines, element } = render();
        buttonByName(element, 'Add line').click();
        await seen(fixture);
        await vi.waitFor(() => expect(document.activeElement).toBe(manufacturerOfLine(element, 1)));

        // The person leaves the Manufacturer cell without choosing, and types the number.
        numberOfLine(element, label, 1).focus();
        typeInto(numberOfLine(element, label, 1), 'X-100');
        await seen(fixture);

        await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 1))).toContain('Choose the manufacturer.'));
        expect(manufacturerOfLine(element, 1).getAttribute('aria-invalid')).toBe('true');
        expect(lines.valid).toBe(false);

        await chooseManufacturer(element, 1, 'bolt', 'Bolt & Co');
        await vi.waitFor(() => expect(manufacturerOfLine(element, 1).getAttribute('aria-invalid')).toBeNull());
        expect(lines.valid).toBe(true);
      },
    );

    it('takes the mark away when the number is emptied again, and a number made of spaces is no number', async () => {
      const { fixture, lines, element } = render([lineValue(null, { serialNumber: 'S-9' })]);
      await seen(fixture);
      lines.markAllAsTouched();
      await seen(fixture);
      await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 1))).toContain('Choose the manufacturer.'));

      typeInto(numberOfLine(element, 'Serial number', 1), '   ');

      await vi.waitFor(() => expect(manufacturerOfLine(element, 1).getAttribute('aria-invalid')).toBeNull());
      expect(lines.valid).toBe(true);
    });

    it('does not mark a line that has nothing in it, or only a manufacturer', async () => {
      const { fixture, lines, element } = render([lineValue(null), lineValue(8)]);
      await seen(fixture);

      lines.markAllAsTouched();
      await seen(fixture);

      expect(lines.valid).toBe(true);
      expect(element.querySelector('[aria-invalid="true"]')).toBeNull();
    });
  });

  describe('taking a line away', () => {
    it('takes the line away, numbers the ones after it again, and puts the focus on the line that took its place', async () => {
      const { fixture, lines, element } = render([...VALUES, lineValue(8, { partNumber: 'NV-3' })]);
      await seen(fixture);

      buttonByName(element, 'Remove line 2').click();
      await seen(fixture);

      expect(lines.getRawValue()).toEqual([lineValue(6, { partNumber: 'AF-100', modelNumber: 'M-7' }), lineValue(8, { partNumber: 'NV-3' })]);
      expect(readLines(element).map((line) => line.number)).toEqual(['1', '2']);
      await vi.waitFor(() => expect(manufacturerOfLine(element, 2).value).toBe('29010999 · Northwind Valves'));
      await vi.waitFor(() => expect(document.activeElement).toBe(manufacturerOfLine(element, 2)));
      expect(lines.dirty).toBe(true);
    });

    it('puts the focus on the line before when it was the last that was taken away', async () => {
      const { fixture, element } = render(VALUES);
      await seen(fixture);

      buttonByName(element, 'Remove line 2').click();
      await seen(fixture);

      await vi.waitFor(() => expect(document.activeElement).toBe(manufacturerOfLine(element, 1)));
    });

    it('puts the focus on Add line when there is no line left, and says the table is empty', async () => {
      const { fixture, lines, element } = render([lineValue(6, { partNumber: 'AF-100' })]);
      await seen(fixture);

      buttonByName(element, 'Remove line 1').click();
      await seen(fixture);

      expect(lines.length).toBe(0);
      expect(textOf(element)).toContain('No manufacturers yet');
      await vi.waitFor(() => expect(document.activeElement).toBe(buttonByName(element, 'Add line')));
    });
  });

  describe('only looked at', () => {
    it('is the words alone, in the same columns: no search, no field, no Add line, no way to take a line away', async () => {
      const { fixture, element } = render(VALUES, HELD, false);
      await seen(fixture);

      expect(readLines(element)).toEqual([
        { number: '1', manufacturer: '29010420 · Acme Fasteners', numbers: cellsOf({ ...NO_NUMBERS, partNumber: 'AF-100', modelNumber: 'M-7' }) },
        { number: '2', manufacturer: 'Bolt & Co', numbers: cellsOf(NO_NUMBERS) },
      ]);
      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('button')).toBeNull();
      expect(textOf(element)).not.toContain('Add line');
      expect(headings(element)).toEqual(['Sl. no.', 'Manufacturer', ...MANUFACTURER_NUMBERS.map(({ label }) => label)]);
      expect(lookupSearch).not.toHaveBeenCalled();
      expect(lookupResolve).not.toHaveBeenCalled();
    });

    it('says an empty number as the table of the customers says an empty cell: with nothing', async () => {
      const { fixture, element } = render([lineValue(6, { partNumber: 'AF-100' })], HELD, false);
      await seen(fixture);

      const cells = [...element.querySelectorAll('tbody tr')[0].querySelectorAll('th, td')].map((cell) => textOf(cell));
      expect(cells).toEqual(['1', '29010420 · Acme Fasteners', 'AF-100', '', '', '', '', '', '']);
    });

    it('says that there is no manufacturer, without offering one', () => {
      const { element } = render([], [], false);

      expect(textOf(element)).toContain('No manufacturers yet');
      expect(element.querySelector('button')).toBeNull();
    });
  });

  describe('an item with a hundred and eighty manufacturers', () => {
    const MANY = 180;
    const many = Array.from({ length: MANY }, (_, index) => lineValue(100 + index, { partNumber: `PN-${index + 1}`, tagNumber: `TG-${index + 1}` }));
    const held = many.map((line, index): ItemManufacturer => ({ id: line.manufacturerId as number, name: `${29010001 + index} · Maker ${String(index + 1).padStart(3, '0')}`, ...sentNumbers(line) }));

    it('draws every line, named as the server named it, and asks the server for no name', async () => {
      const { fixture, element } = render(many, held);
      await seen(fixture);

      const lines = readLines(element);
      expect(lines).toHaveLength(MANY);
      expect(lines[0]).toEqual({ number: '1', manufacturer: held[0].name, numbers: cellsOf({ ...NO_NUMBERS, partNumber: 'PN-1', tagNumber: 'TG-1' }) });
      expect(lines[MANY - 1]).toEqual({ number: String(MANY), manufacturer: held[MANY - 1].name, numbers: cellsOf({ ...NO_NUMBERS, partNumber: `PN-${MANY}`, tagNumber: `TG-${MANY}` }) });
      expect(lookupResolve).not.toHaveBeenCalled();
      expect(lookupSearch).not.toHaveBeenCalled();
    }, 60_000);

    it('does not draw the other lines again when a cell is typed into, a line is added, or one is taken away', async () => {
      const { fixture, lines, element } = render(many, held);
      await seen(fixture);
      const rows = [...element.querySelectorAll('tbody tr')];
      expect(rows).toHaveLength(MANY);

      typeInto(numberOfLine(element, 'Model number', 90), 'CHANGED');
      buttonByName(element, 'Add line').click();
      await seen(fixture);
      const afterAdding = [...element.querySelectorAll('tbody tr')];
      buttonByName(element, 'Remove line 1').click();
      await seen(fixture);
      const afterRemoving = [...element.querySelectorAll('tbody tr')];

      // The rows are the same rows: the one that was added is a new element, and the one that was taken away is gone, and every other element is the one that was there before.
      expect(afterAdding).toHaveLength(MANY + 1);
      expect(afterAdding.slice(0, MANY).every((row, position) => row === rows[position])).toBe(true);
      expect(afterRemoving).toHaveLength(MANY);
      expect(afterRemoving.slice(0, MANY - 1).every((row, position) => row === rows[position + 1])).toBe(true);
      expect(lines.length).toBe(MANY);
    }, 60_000);

    it('lets a line in the middle be changed, one in front taken away, and one added at the end, as it does with a few', async () => {
      const { fixture, lines, element } = render(many, held);
      await seen(fixture);

      typeInto(numberOfLine(element, 'Model number', 90), 'CHANGED');
      buttonByName(element, 'Remove line 1').click();
      await seen(fixture);
      buttonByName(element, 'Add line').click();
      await seen(fixture);

      expect(lines.length).toBe(MANY);
      expect(lines.at(88).getRawValue()).toEqual(lineValue(189, { partNumber: 'PN-90', tagNumber: 'TG-90', modelNumber: 'CHANGED' }));
      expect(lines.at(0).getRawValue()).toEqual(lineValue(101, { partNumber: 'PN-2', tagNumber: 'TG-2' }));
      expect(readLines(element)[MANY - 1]).toEqual({ number: String(MANY), manufacturer: '', numbers: cellsOf(NO_NUMBERS) });
      await vi.waitFor(() => expect(document.activeElement).toBe(manufacturerOfLine(element, MANY)));
    }, 60_000);
  });

  describe('accessibility', () => {
    it('has no violations with several lines to change, one of them marked', async () => {
      const { fixture, lines, element } = render([...VALUES, lineValue(6), lineValue(null, { tagNumber: 'LOOSE' })]);
      await seen(fixture);
      lines.markAllAsTouched();
      await seen(fixture);
      await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(element, 3))).toContain('already on line 1'));

      await expectNoAxeViolations(element);
    });

    it('has no violations when it is only looked at', async () => {
      const { fixture, element } = render(VALUES, HELD, false);
      await seen(fixture);

      await expectNoAxeViolations(element);
    });

    it('has no violations while it is empty, to change or to look at', async () => {
      const editing = render();
      await expectNoAxeViolations(editing.element);

      const looking = render([], [], false);
      await expectNoAxeViolations(looking.element);
    });

    it('has no violations while the list of manufacturers is open', async () => {
      const { fixture, element } = render(VALUES);
      await seen(fixture);

      typeInto(manufacturerOfLine(element, 2), 'a');
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0), { timeout: 3000 });

      await expectNoAxeViolations(element);
      await expectNoAxeViolations(document.querySelector('.cdk-overlay-container') as Element);
      expect(fieldNamed(element, 'Manufacturer of line 2').getAttribute('aria-expanded')).toBe('true');
    });
  });
});
