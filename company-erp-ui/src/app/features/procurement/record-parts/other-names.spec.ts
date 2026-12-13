import { FormControl } from '@angular/forms';
import { MAX_OTHER_NAMES, MAX_OTHER_NAME_LENGTH, namesFromText, otherNames, textFromNames } from './other-names';

describe('the other names of a unit of measure or a manufacturer', () => {
  describe('namesFromText', () => {
    it('takes a name from each line, without the spaces round it, and leaves the blank lines out', () => {
      expect(namesFromText('  Pcs \n\n  Piece  \r\n   \nEach')).toEqual(['Pcs', 'Piece', 'Each']);
    });

    it('keeps a name of several words as one name, with single spaces between them', () => {
      expect(namesFromText('Square   metre\nSq.\tm')).toEqual(['Square metre', 'Sq. m']);
    });

    it('is nothing when nothing is typed', () => {
      expect(namesFromText('')).toEqual([]);
      expect(namesFromText(' \n \n')).toEqual([]);
      expect(namesFromText(null)).toEqual([]);
      expect(namesFromText(undefined)).toEqual([]);
    });
  });

  describe('textFromNames', () => {
    it('puts each name on a line of its own, and nothing for none', () => {
      expect(textFromNames(['Kilo', 'Kgs'])).toBe('Kilo\nKgs');
      expect(textFromNames([])).toBe('');
      expect(textFromNames(null)).toBe('');
    });

    it('gives back what namesFromText takes', () => {
      expect(namesFromText(textFromNames(['Kilo', 'Kgs']))).toEqual(['Kilo', 'Kgs']);
    });
  });

  describe('otherNames', () => {
    const check = (text: string) => otherNames(new FormControl(text));

    it('accepts no names, and as many as the server holds a record to', () => {
      expect(check('')).toBeNull();
      expect(check(Array.from({ length: MAX_OTHER_NAMES }, (_, index) => `Name ${index}`).join('\n'))).toBeNull();
    });

    it('does not count blank lines', () => {
      expect(check(`${Array.from({ length: MAX_OTHER_NAMES }, (_, index) => `Name ${index}`).join('\n\n\n')}\n\n`)).toBeNull();
    });

    it('refuses one name more than that', () => {
      expect(check(Array.from({ length: MAX_OTHER_NAMES + 1 }, (_, index) => `Name ${index}`).join('\n'))).toEqual({
        otherNamesCount: { max: MAX_OTHER_NAMES, actual: MAX_OTHER_NAMES + 1 },
      });
    });

    it('accepts a name of the longest length, and refuses a longer one', () => {
      expect(check('x'.repeat(MAX_OTHER_NAME_LENGTH))).toBeNull();
      expect(check(`Short\n${'x'.repeat(MAX_OTHER_NAME_LENGTH + 1)}`)).toEqual({ otherNameLength: { max: MAX_OTHER_NAME_LENGTH } });
    });
  });
});
