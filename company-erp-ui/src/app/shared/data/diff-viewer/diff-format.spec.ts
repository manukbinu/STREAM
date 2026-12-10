import { DEFAULT_UI_TEXT } from '../../ui-text';
import { describeLeaf, humanize, propertyName, truncateText, typeName, valueLabel } from './diff-format';

const words = DEFAULT_UI_TEXT;
const entry = (path: string, segments: (string | number)[] = path.split('.').map((part) => (/^\d+$/.test(part) ? Number(part) : part))) => ({ path, segments });

describe('humanize', () => {
  it.each([
    ['displayName', 'Display name'],
    ['DisplayName', 'Display name'],
    ['display_name', 'Display name'],
    ['display-name', 'Display name'],
    ['isActive', 'Is active'],
    ['createdAt', 'Created at'],
    ['name', 'Name'],
    ['VATNumber', 'VAT number'],
    ['taxId2', 'Tax id2'],
    ['addressLine1', 'Address line1'],
  ])('writes %s as %s', (name, expected) => {
    expect(humanize(name)).toBe(expected);
  });

  it('gives back what it cannot make words of', () => {
    expect(humanize('')).toBe('');
    expect(humanize('___')).toBe('___');
  });
});

describe('propertyName', () => {
  it('uses the name the screen gives for the path', () => {
    expect(propertyName(entry('displayName'), { properties: { displayName: 'Full name' } }, words)).toBe('Full name');
    expect(propertyName(entry('address.city'), { properties: { 'address.city': 'Town' } }, words)).toBe('Town');
  });

  it('makes the name of a property readable, and the name of a nested one the readable steps joined by an arrow', () => {
    expect(propertyName(entry('displayName'), null, words)).toBe('Display name');
    expect(propertyName(entry('address.postalCode'), undefined, words)).toBe('Address › Postal code');
  });

  it('uses the name the screen gives for a step of the path, too', () => {
    expect(propertyName(entry('address.postalCode'), { properties: { address: 'Where' } }, words)).toBe('Where › Postal code');
  });

  it('counts a position in a list from 1, as a person does', () => {
    expect(propertyName(entry('lines.0.quantity'), null, words)).toBe('Lines › Item 1 › Quantity');
    expect(propertyName(entry('roleIds.2'), null, words)).toBe('Role ids › Item 3');
  });

  it('drops the "id" of a property whose value is shown in words, and only then', () => {
    expect(propertyName(entry('roleId'), null, words, true)).toBe('Role');
    expect(propertyName(entry('roleId'), null, words, false)).toBe('Role id');
    expect(propertyName(entry('id'), null, words, true)).toBe('Id');
  });
});

describe('valueLabel', () => {
  const labels = { values: { roleId: { '3': 'Viewer', '5': 'Accountant' }, roleIds: { '3': 'Viewer' } } };

  it('is the words the screen has for the value of the property, by the value as text', () => {
    expect(valueLabel(entry('roleId'), { type: 'number', value: 5 }, labels)).toBe('Accountant');
    expect(valueLabel(entry('roleId'), { type: 'text', value: '3' }, labels)).toBe('Viewer');
  });

  it('is the words for the list when the value is in a list, whichever place it has in it', () => {
    expect(valueLabel(entry('roleIds.1'), { type: 'number', value: 3 }, labels)).toBe('Viewer');
  });

  it('is nothing for a value the screen has no words for, for nothing at all, and when there are no labels', () => {
    expect(valueLabel(entry('roleId'), { type: 'number', value: 9 }, labels)).toBeUndefined();
    expect(valueLabel(entry('roleId'), { type: 'null', value: null }, labels)).toBeUndefined();
    expect(valueLabel(entry('roleId'), null, labels)).toBeUndefined();
    expect(valueLabel(entry('roleId'), { type: 'number', value: 5 }, null)).toBeUndefined();
    expect(valueLabel(entry('companyId'), { type: 'number', value: 5 }, labels)).toBeUndefined();
  });
});

describe('describeLeaf', () => {
  it('says nothing, an empty text, an empty list and an empty object in words, as something there is none of', () => {
    expect(describeLeaf({ type: 'null', value: null }, words)).toEqual({ text: 'empty', kind: 'empty' });
    expect(describeLeaf({ type: 'text', value: '' }, words)).toEqual({ text: 'empty text', kind: 'empty' });
    expect(describeLeaf({ type: 'list', value: null }, words)).toEqual({ text: 'empty list', kind: 'empty' });
    expect(describeLeaf({ type: 'object', value: null }, words)).toEqual({ text: 'empty object', kind: 'empty' });
  });

  it('says yes and no for a boolean', () => {
    expect(describeLeaf({ type: 'boolean', value: true }, words)).toEqual({ text: 'Yes', kind: 'boolean' });
    expect(describeLeaf({ type: 'boolean', value: false }, words)).toEqual({ text: 'No', kind: 'boolean' });
  });

  it('writes a number as it is, with no separators that would make an id read as an amount', () => {
    expect(describeLeaf({ type: 'number', value: 12345 }, words)).toEqual({ text: '12345', kind: 'number' });
    expect(describeLeaf({ type: 'number', value: 0 }, words)).toEqual({ text: '0', kind: 'number' });
    expect(describeLeaf({ type: 'number', value: -1.5 }, words)).toEqual({ text: '-1.5', kind: 'number' });
  });

  it('writes a day that is written as one the way people write dates', () => {
    expect(describeLeaf({ type: 'text', value: '2026-12-31' }, words)).toEqual({ text: '31 Dec 2026', kind: 'date' });
  });

  it('writes a moment in the person\'s own time, and keeps the same moment in UTC and its ISO text for whoever wants them', () => {
    const shown = describeLeaf({ type: 'text', value: '2026-12-09T08:04:08Z' }, words);

    expect(shown.kind).toBe('instant');
    expect(shown.text).toMatch(/^\d{1,2} \w{3} 2026, \d{2}:\d{2}:\d{2}$/);
    expect(shown.instant).toEqual({ iso: '2026-12-09T08:04:08.000Z', utc: '9 Dec 2026, 08:04:08 UTC' });
  });

  it('shows text that merely looks like a date as it is, and text with line breaks whole', () => {
    expect(describeLeaf({ type: 'text', value: '2026-13-45' }, words)).toEqual({ text: '2026-13-45', kind: 'text' });
    expect(describeLeaf({ type: 'text', value: 'one\ntwo' }, words)).toEqual({ text: 'one\ntwo', kind: 'text' });
  });

  it('shows the words the screen has for a value, with the value they stand for', () => {
    expect(describeLeaf({ type: 'number', value: 5 }, words, 'Accountant')).toEqual({ text: 'Accountant', kind: 'text', raw: '5' });
  });
});

describe('typeName', () => {
  it('says what kind of value a leaf is', () => {
    expect(typeName({ type: 'number', value: 5 }, words)).toBe('number');
    expect(typeName({ type: 'text', value: '5' }, words)).toBe('text');
    expect(typeName({ type: 'boolean', value: true }, words)).toBe('yes or no');
    expect(typeName({ type: 'list', value: null }, words)).toBe('list');
    expect(typeName({ type: 'object', value: null }, words)).toBe('object');
  });
});

describe('truncateText', () => {
  const limits = { maxLength: 40, maxLines: 3 };

  it('leaves a short text alone', () => {
    expect(truncateText('A short note.', limits)).toEqual({ text: 'A short note.', cut: false });
  });

  it('leaves a text that is exactly as long as it may be alone', () => {
    const text = 'x'.repeat(40);

    expect(truncateText(text, limits)).toEqual({ text, cut: false });
  });

  it('cuts a long text at a word, with an ellipsis, and says it was cut', () => {
    const shown = truncateText('The quick brown fox jumps over the lazy dog and keeps running far away', limits);

    expect(shown.cut).toBe(true);
    expect(shown.text).toBe('The quick brown fox jumps over the lazy…');
  });

  it('cuts a word that has no space to cut at where it has to be', () => {
    const shown = truncateText('x'.repeat(100), limits);

    expect(shown).toEqual({ text: `${'x'.repeat(40)}…`, cut: true });
  });

  it('cuts a text of many short lines to the lines that are allowed', () => {
    const shown = truncateText('one\ntwo\nthree\nfour\nfive', limits);

    expect(shown).toEqual({ text: 'one\ntwo\nthree…', cut: true });
  });

  it('is not cut by lines for a text with exactly as many as are allowed', () => {
    expect(truncateText('one\ntwo\nthree', limits)).toEqual({ text: 'one\ntwo\nthree', cut: false });
  });
});
