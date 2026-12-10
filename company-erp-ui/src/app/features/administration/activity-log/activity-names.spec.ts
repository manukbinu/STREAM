import { periodText, placeText, recordText } from './activity-names';

describe('the names a screen gives the places an entry is about', () => {
  describe('a company or a branch', () => {
    it('is its name when the entry has one', () => {
      expect(placeText(1, 'Northwind Traders')).toBe('Northwind Traders');
    });

    it('is its number where the entry has an id and no name: the writer did not know it, and the number is at least something to go by', () => {
      expect(placeText(11, null)).toBe('#11');
      expect(placeText(11, undefined)).toBe('#11');
      expect(placeText(11, '   ')).toBe('#11');
    });

    it('is nothing when the entry is not about one, whatever name it carries', () => {
      expect(placeText(null, null)).toBeNull();
      expect(placeText(null, 'Northwind Traders')).toBeNull();
    });
  });

  describe('a financial period', () => {
    const known = new Map([[301, 'December 2026']]);

    it('is the name the entry carries, before any other', () => {
      expect(periodText({ financialPeriodId: 301, financialPeriodName: 'Dec 2026' }, known)).toBe('Dec 2026');
    });

    it('is the name the screen knows from the working context, when the entry carries none', () => {
      expect(periodText({ financialPeriodId: 301, financialPeriodName: null }, known)).toBe('December 2026');
    });

    it('is the name the metadata gave, between the two', () => {
      expect(periodText({ financialPeriodId: 301, financialPeriodName: null }, known, 'From the labels')).toBe('From the labels');
      expect(periodText({ financialPeriodId: 301, financialPeriodName: 'On the entry' }, known, 'From the labels')).toBe('On the entry');
    });

    it('is its number where nobody has the name', () => {
      expect(periodText({ financialPeriodId: 999, financialPeriodName: null }, known)).toBe('#999');
    });

    it('is nothing for an entry that is not about a period', () => {
      expect(periodText({ financialPeriodId: null, financialPeriodName: null }, known)).toBeNull();
      expect(periodText({ financialPeriodId: null, financialPeriodName: 'December 2026' }, known)).toBeNull();
    });
  });

  describe('a record', () => {
    it('is its kind, its name in quotation marks, and its number', () => {
      expect(recordText('Company', 'Northwind Traders', '1')).toBe('Company “Northwind Traders” #1');
    });

    it('leaves out what is not known: the name, or the number', () => {
      expect(recordText('Company', null, '1')).toBe('Company #1');
      expect(recordText('Company', 'Northwind Traders', null)).toBe('Company “Northwind Traders”');
      expect(recordText('Company', null, '')).toBe('Company');
    });
  });
});
