import { MANUFACTURER_NUMBERS, type ItemManufacturer, type ManufacturerNumberValues } from './item-models';
import {
  MANUFACTURER_NEEDED,
  MANUFACTURER_REPEATED,
  isEmptyLine,
  lineValue,
  linesOfManufacturers,
  manufacturerLine,
  manufacturerLinesFrom,
  placeManufacturerErrors,
  sentLines,
} from './manufacturer-lines';

/** The numbers of a manufacturer of an item as the server says them: the ones given, and none for the others. */
const sentNumbers = (given: Partial<ManufacturerNumberValues>): ManufacturerNumberValues => Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, given[key] ?? null])) as ManufacturerNumberValues;

const KEYS = MANUFACTURER_NUMBERS.map(({ key }) => key);

describe('MANUFACTURER_NUMBERS', () => {
  it('is the seven numbers a manufacturer gives an item, in the order of the columns, each at most a hundred characters', () => {
    // Written out once, so that a number added, renamed or reordered is seen: everything else follows the list.
    expect(MANUFACTURER_NUMBERS.map(({ key, label, max }) => [key, label, max])).toEqual([
      ['partNumber', 'Part number', 100],
      ['modelNumber', 'Model number', 100],
      ['serialNumber', 'Serial number', 100],
      ['drawingNumber', 'Drawing number', 100],
      ['positionNumber', 'Position number', 100],
      ['tagNumber', 'Tag number', 100],
      ['assemblyNumber', 'Assembly number', 100],
    ]);
  });
});

describe('lineValue', () => {
  it('has the manufacturer and each of the numbers, the ones that are not given as the empty text', () => {
    expect(lineValue(6, { partNumber: 'AF-100', tagNumber: null })).toEqual({
      manufacturerId: 6,
      partNumber: 'AF-100',
      modelNumber: '',
      serialNumber: '',
      drawingNumber: '',
      positionNumber: '',
      tagNumber: '',
      assemblyNumber: '',
    });
    expect(Object.keys(lineValue(null))).toEqual(['manufacturerId', ...KEYS]);
  });
});

describe('isEmptyLine', () => {
  it('is a line with no manufacturer and none of the numbers, the spaces round a number being nothing', () => {
    expect(isEmptyLine(lineValue(null))).toBe(true);
    expect(isEmptyLine(lineValue(null, Object.fromEntries(KEYS.map((key) => [key, '   '] as const))))).toBe(true);
  });

  it('is not one that has a manufacturer', () => {
    expect(isEmptyLine(lineValue(6))).toBe(false);
  });

  it.each(KEYS)('is not one that has a %s, though it has no manufacturer: only a line with all of them empty is empty', (key) => {
    expect(isEmptyLine(lineValue(null, { [key]: 'X-1' }))).toBe(false);
  });
});

describe('a line', () => {
  it('has a control for the manufacturer and one for each number, named as the server names them', () => {
    const line = manufacturerLine(lineValue(6, { modelNumber: 'M-7' }));

    expect(Object.keys(line.controls)).toEqual(['manufacturerId', ...KEYS]);
    expect(line.getRawValue()).toEqual(lineValue(6, { modelNumber: 'M-7' }));
  });

  it.each(MANUFACTURER_NUMBERS.map(({ key, max }) => ({ key, max })))('does not take a $key of more than $max characters, and takes one of exactly that many', ({ key, max }) => {
    const line = manufacturerLine(lineValue(6));

    line.controls[key].setValue('N'.repeat(max));
    expect(line.controls[key].valid).toBe(true);
    line.controls[key].setValue('N'.repeat(max + 1));
    expect(line.controls[key].errors).toMatchObject({ maxlength: { requiredLength: max, actualLength: max + 1 } });
    expect(line.valid).toBe(false);
  });

  it.each(KEYS)('needs a manufacturer once a %s is typed, as soon as it is typed, and not before', (key) => {
    const line = manufacturerLine();
    expect(line.valid).toBe(true);

    line.controls[key].setValue('X-1');
    expect(line.controls.manufacturerId.errors).toEqual({ [MANUFACTURER_NEEDED]: true });
    expect(line.valid).toBe(false);

    line.controls[key].setValue('   ');
    expect(line.controls.manufacturerId.errors).toBeNull();
    expect(line.valid).toBe(true);
  });

  it('is right from the start: a line made with a number and no manufacturer already needs one', () => {
    expect(manufacturerLine(lineValue(null, { serialNumber: 'S-9' })).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_NEEDED]: true });
  });

  it('no longer needs a manufacturer once one is chosen', () => {
    const line = manufacturerLine(lineValue(null, { tagNumber: 'TG-1' }));

    line.controls.manufacturerId.setValue(6);

    expect(line.valid).toBe(true);
  });
});

describe('the lines', () => {
  it('say that a manufacturer is already on an earlier line, and which, on the second line and not the first', () => {
    const lines = manufacturerLinesFrom([lineValue(6), lineValue(7), lineValue(6), lineValue(6)]);

    expect(lines.at(0).controls.manufacturerId.errors).toBeNull();
    expect(lines.at(1).controls.manufacturerId.errors).toBeNull();
    expect(lines.at(2).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 1 } });
    expect(lines.at(3).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 1 } });
    expect(lines.valid).toBe(false);
  });

  it('do not take two lines with no manufacturer for a manufacturer twice', () => {
    const lines = manufacturerLinesFrom([lineValue(null), lineValue(null), lineValue(6)]);

    expect(lines.valid).toBe(true);
  });

  it('say it of a line when its manufacturer is changed to one an earlier line has, and no longer when it is changed again', () => {
    const lines = manufacturerLinesFrom([lineValue(6), lineValue(7)]);

    lines.at(1).controls.manufacturerId.setValue(6);
    expect(lines.at(1).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 1 } });

    lines.at(1).controls.manufacturerId.setValue(8);
    expect(lines.at(1).controls.manufacturerId.errors).toBeNull();
    expect(lines.valid).toBe(true);
  });

  it('say it of the later line, not the earlier one, when the earlier one is the one that is changed to match', () => {
    const lines = manufacturerLinesFrom([lineValue(6), lineValue(7)]);

    lines.at(0).controls.manufacturerId.setValue(7);

    expect(lines.at(0).controls.manufacturerId.errors).toBeNull();
    expect(lines.at(1).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 1 } });
  });

  it('stop saying it of a line when the earlier line that had its manufacturer is taken away, or given another', () => {
    const lines = manufacturerLinesFrom([lineValue(6), lineValue(7), lineValue(6)]);
    expect(lines.at(2).controls.manufacturerId.errors).not.toBeNull();

    lines.at(0).controls.manufacturerId.setValue(9);
    expect(lines.at(2).controls.manufacturerId.errors).toBeNull();

    lines.at(0).controls.manufacturerId.setValue(6);
    expect(lines.at(2).controls.manufacturerId.errors).not.toBeNull();
    lines.removeAt(0);
    expect(lines.at(1).controls.manufacturerId.errors).toBeNull();
    expect(lines.valid).toBe(true);
  });

  it('say which line has the manufacturer by its new place when the lines before it are taken away or added', () => {
    const lines = manufacturerLinesFrom([lineValue(8), lineValue(6), lineValue(7), lineValue(7)]);
    expect(lines.at(3).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 3 } });

    lines.removeAt(0);
    expect(lines.at(2).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 2 } });

    lines.insert(0, manufacturerLine());
    expect(lines.at(3).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 3 } });
  });

  it('are right from the start: lines that hold a manufacturer twice are marked when they are made', () => {
    expect(manufacturerLinesFrom([lineValue(6), lineValue(6)]).at(1).controls.manufacturerId.errors).toEqual({ [MANUFACTURER_REPEATED]: { line: 1 } });
  });

  it('are made from the manufacturers of an item as the server names them, a line each, with the numbers it gives the item, and none as the empty text', () => {
    const held: readonly ItemManufacturer[] = [
      { id: 9, name: '29010111 · Alpha Bolts', ...sentNumbers({ partNumber: 'AB-1', assemblyNumber: 'AS-2' }) },
      { id: 6, name: '29010420 · Acme Fasteners', ...sentNumbers({}) },
    ];

    const lines = linesOfManufacturers(held);

    expect(lines.getRawValue()).toEqual([lineValue(9, { partNumber: 'AB-1', assemblyNumber: 'AS-2' }), lineValue(6)]);
    expect(lines.pristine).toBe(true);
  });
});

describe('sentLines', () => {
  it('sends each line with the manufacturer and every number, in the order of the lines, each number as the server takes it', () => {
    const sent = sentLines([lineValue(7, { partNumber: ' BC-9 ', modelNumber: 'M-1' }), lineValue(6, { assemblyNumber: 'AS-2 ', serialNumber: '   ' })]);

    expect(sent.inputs).toEqual([
      { manufacturerId: 7, ...sentNumbers({ partNumber: 'BC-9', modelNumber: 'M-1' }) },
      { manufacturerId: 6, ...sentNumbers({ assemblyNumber: 'AS-2' }) },
    ]);
    expect(sent.positions).toEqual([0, 1]);
  });

  it('sends each of the numbers under its own name, and nothing else of a line', () => {
    const sent = sentLines([lineValue(7, Object.fromEntries(KEYS.map((key) => [key, `${key} typed`] as const)))]);

    expect(Object.keys(sent.inputs[0])).toEqual(['manufacturerId', ...KEYS]);
    for (const key of KEYS) {
      expect(sent.inputs[0][key]).toBe(`${key} typed`);
    }
  });

  it('leaves out the lines that have nothing in them, and says where each line that is sent was', () => {
    const sent = sentLines([lineValue(null), lineValue(7), lineValue(null, { tagNumber: '   ' }), lineValue(6, { tagNumber: 'T-1' }), lineValue(null)]);

    expect(sent.inputs.map((line) => line.manufacturerId)).toEqual([7, 6]);
    expect(sent.positions).toEqual([1, 3]);
  });

  it('sends nothing for a table with no line, or none that is used', () => {
    expect(sentLines([])).toEqual({ inputs: [], positions: [] });
    expect(sentLines([lineValue(null), lineValue(null)])).toEqual({ inputs: [], positions: [] });
  });
});

describe('placeManufacturerErrors', () => {
  const refused = (fieldErrors: Record<string, readonly string[]>) => ({ ok: false as const, fieldErrors });

  it('leaves a result that worked, or that says nothing of fields, as it is', () => {
    const worked = { ok: true as const, value: 1 };
    const said = { ok: false as const, message: 'Failed.' };

    expect(placeManufacturerErrors(worked, [0])).toBe(worked);
    expect(placeManufacturerErrors(said, [0])).toBe(said);
  });

  it.each(['manufacturerId', ...KEYS])('puts what is said of the %s of a line sent on the row it was, which is not its place in what was sent', (field) => {
    // Rows 1 and 3 of the table were sent: the server's second line is the fourth row.
    expect(placeManufacturerErrors(refused({ [`manufacturers[1].${field}`]: ['Wrong.'] }), [1, 3])).toEqual(refused({ [`manufacturers[3].${field}`]: ['Wrong.'] }));
  });

  it('reads the ways the server writes a path, and writes the row the same way', () => {
    const placed = placeManufacturerErrors(refused({ 'Manufacturers[0].PartNumber': ['A.'], 'manufacturers.1.modelNumber': ['B.'], '$.manufacturers[1].tagNumber': ['C.'] }), [2, 4]);

    expect(placed).toEqual(refused({ 'manufacturers[2].PartNumber': ['A.'], 'manufacturers[4].modelNumber': ['B.'], '$.manufacturers[4].tagNumber': ['C.'] }));
  });

  it('takes a line named without a field for a word about its manufacturer', () => {
    expect(placeManufacturerErrors(refused({ 'manufacturers[0]': ['Not this one.'] }), [5])).toEqual(refused({ 'manufacturers[5].manufacturerId': ['Not this one.'] }));
  });

  it('keeps together what is said of one cell in two ways', () => {
    const placed = placeManufacturerErrors(refused({ 'manufacturers[0]': ['First.'], 'manufacturers[0].manufacturerId': ['Second.'] }), [2]);

    expect(placed).toEqual(refused({ 'manufacturers[2].manufacturerId': ['First.', 'Second.'] }));
  });

  it('leaves what it cannot place as the server named it: a line it was not sent, and fields that are not of a line', () => {
    expect(placeManufacturerErrors(refused({ 'manufacturers[7].partNumber': ['Beyond.'], name: ['Taken.'], 'customerCodes[0].materialNumber': ['Twice.'] }), [0, 1])).toEqual(
      refused({ 'manufacturers[7].partNumber': ['Beyond.'], name: ['Taken.'], 'customerCodes[0].materialNumber': ['Twice.'] }),
    );
  });

  it.each(['manufacturers', 'Manufacturers', '$.manufacturers'])('says what is said of the lines as a whole (%s) under one name, for the form to say above itself', (name) => {
    expect(placeManufacturerErrors(refused({ [name]: ['Some of these manufacturers cannot be chosen.'] }), [0])).toEqual(refused({ manufacturers: ['Some of these manufacturers cannot be chosen.'] }));
  });
});
