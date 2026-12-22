import { quotationLine } from '../../../../testing/quotation';
import { addedRow, askedOf, asksForSomething, differencesOf, revisionLinesOf, rowsOf, type AskedItem } from './revision-rows';

const added: AskedItem = {
  itemId: 77,
  itemCode: 'ITM-077',
  description: 'Gasket',
  specification: null,
  manufacturerName: null,
  partNumber: null,
  quantity: 4,
  unitId: null,
  unitCode: null,
  requiredDate: null,
};

describe('the items of a revision', () => {
  it('start as everything the version before asked for, asked as before', () => {
    const rows = rowsOf([quotationLine(1), quotationLine(4)]);

    expect(rows.map((row) => [row.key, row.leftOut, differencesOf(row)])).toEqual([
      [1, false, []],
      [4, false, []],
    ]);
  });

  it('say what is asked differently, in the words the supplier\'s sheet has for it', () => {
    const before = quotationLine(1, { requiredDate: '2027-01-12', specification: 'Old', manufacturerName: null });
    const now: AskedItem = {
      ...askedOf(before),
      quantity: 15,
      unitId: 8,
      unitCode: 'SET',
      requiredDate: null,
      description: 'Pump, larger',
      specification: 'New',
      manufacturerName: 'Example Works',
      partNumber: 'P-9',
    };

    expect(differencesOf({ key: 1, before, now, leftOut: false })).toEqual([
      'Quantity was 10',
      'Unit was EA',
      'Needed by was 12 Jan 2027',
      'Description changed',
      'Specification changed',
      'Manufacturer was not said',
      'Part number was P-1',
    ]);
  });

  it('say that one is left out, and that one is new', () => {
    const [row] = rowsOf([quotationLine(1)]);

    expect(differencesOf({ ...row, leftOut: true })).toEqual(['Left out']);
    expect(differencesOf(addedRow([row], added))).toEqual(['New item']);
  });

  it('give every added item a key of its own', () => {
    const rows = rowsOf([quotationLine(1)]);
    const first = addedRow(rows, added);
    const second = addedRow([...rows, first], added);

    expect(new Set([...rows, first, second].map((row) => row.key)).size).toBe(3);
  });

  it('are sent without the ones that are left out, an old one by its number and an added one by the company\'s item', () => {
    const [one, two] = rowsOf([quotationLine(1), quotationLine(2)]);
    const rows = [{ ...one, leftOut: true }, two, addedRow([one, two], added)];

    expect(asksForSomething(rows)).toBe(true);
    expect(revisionLinesOf(rows)).toEqual([
      expect.objectContaining({ number: 2, itemId: null, description: 'Pump 2', quantity: 20, unitId: 7 }),
      expect.objectContaining({ number: null, itemId: 77, description: 'Gasket', quantity: 4, unitId: null }),
    ]);
  });

  it('ask for nothing when every one of them is left out', () => {
    expect(asksForSomething(rowsOf([quotationLine(1)]).map((row) => ({ ...row, leftOut: true })))).toBe(false);
    expect(asksForSomething([])).toBe(false);
  });
});
