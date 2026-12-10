import { DEFAULT_UI_TEXT } from '../../ui-text';
import { NO_RANGE, isReversed, normalizeRange, presetIsActive, rangeErrors, rangePresets, sameRange, type DateRange, type RangePresetId } from './date-range';

describe('date ranges', () => {
  describe('normalizeRange', () => {
    it('keeps the days of a range, and takes what is not a day for no day', () => {
      expect(normalizeRange({ from: '2026-12-01', to: '2026-12-31' })).toEqual({ from: '2026-12-01', to: '2026-12-31' });
      expect(normalizeRange({ from: '2026-02-30', to: 'soon' })).toEqual(NO_RANGE);
      expect(normalizeRange({ from: '2026-12-01' })).toEqual({ from: '2026-12-01', to: null });
    });

    it.each([null, undefined, 'x', 5, []])('takes %s for no range', (value) => {
      expect(normalizeRange(value)).toEqual(NO_RANGE);
    });
  });

  describe('sameRange', () => {
    it('is a range with the same two ends', () => {
      expect(sameRange({ from: '2026-12-01', to: null }, { from: '2026-12-01', to: null })).toBe(true);
      expect(sameRange({ from: '2026-12-01', to: null }, { from: '2026-12-01', to: '2026-12-02' })).toBe(false);
      expect(sameRange(NO_RANGE, { from: null, to: null })).toBe(true);
    });
  });

  describe('the quick choices', () => {
    const presets = (today: string) => Object.fromEntries(rangePresets(today, DEFAULT_UI_TEXT).map((preset) => [preset.id, preset.range])) as Record<RangePresetId, DateRange>;

    it('are Today, the last 7 days, the last 30 days and this month, in that order, in the words of the library', () => {
      expect(rangePresets('2026-12-10', DEFAULT_UI_TEXT).map((preset) => [preset.id, preset.label])).toEqual([
        ['today', 'Today'],
        ['last7', 'Last 7 days'],
        ['last30', 'Last 30 days'],
        ['month', 'This month'],
      ]);
    });

    it('count today as one of the days: the last 7 days are 7, and the last 30 are 30', () => {
      expect(presets('2026-12-10')).toEqual({
        today: { from: '2026-12-10', to: '2026-12-10' },
        last7: { from: '2026-12-04', to: '2026-12-10' },
        last30: { from: '2026-11-11', to: '2026-12-10' },
        month: { from: '2026-12-01', to: '2026-12-10' },
      });
    });

    it('cross the end of a month and of a year', () => {
      expect(presets('2027-01-03')).toMatchObject({ last7: { from: '2026-12-28', to: '2027-01-03' }, month: { from: '2027-01-01', to: '2027-01-03' } });
    });

    it('know the days of February, in a leap year and in one that is not', () => {
      expect(presets('2028-03-01').last7).toEqual({ from: '2028-02-24', to: '2028-03-01' });
      expect(presets('2026-03-01').last7).toEqual({ from: '2026-02-23', to: '2026-03-01' });
    });

    it('make this month the first of the month when today is the first', () => {
      expect(presets('2026-12-01').month).toEqual({ from: '2026-12-01', to: '2026-12-01' });
    });

    it('know when a range is the one of a choice', () => {
      const [today, last7] = rangePresets('2026-12-10', DEFAULT_UI_TEXT);

      expect(presetIsActive(today, { from: '2026-12-10', to: '2026-12-10' })).toBe(true);
      expect(presetIsActive(today, { from: '2026-12-10', to: '2026-12-11' })).toBe(false);
      expect(presetIsActive(last7, NO_RANGE)).toBe(false);
    });
  });

  describe('what is wrong with a range', () => {
    it('is nothing for an empty range, an open one, a day alone and a range of one day', () => {
      const none = { from: false, to: false };

      expect(rangeErrors(null, none)).toBeNull();
      expect(rangeErrors({ from: null, to: null }, none)).toBeNull();
      expect(rangeErrors({ from: '2026-12-01', to: null }, none)).toBeNull();
      expect(rangeErrors({ from: null, to: '2026-12-31' }, none)).toBeNull();
      expect(rangeErrors({ from: '2026-12-10', to: '2026-12-10' }, none)).toBeNull();
      expect(rangeErrors({ from: '2026-12-01', to: '2026-12-31' }, none)).toBeNull();
    });

    it('is `dateOrder` when the first day is after the last', () => {
      expect(rangeErrors({ from: '2026-12-31', to: '2026-12-01' }, { from: false, to: false })).toEqual({ dateOrder: true });
      expect(isReversed({ from: '2026-12-31', to: '2026-12-01' })).toBe(true);
      expect(isReversed({ from: '2026-12-01', to: '2026-12-01' })).toBe(false);
      expect(isReversed({ from: '2026-12-01', to: null })).toBe(false);
    });

    it('is `date` when a day was half typed, whatever the range holds', () => {
      expect(rangeErrors({ from: null, to: null }, { from: true, to: false })).toEqual({ date: true });
      expect(rangeErrors({ from: '2026-12-01', to: null }, { from: false, to: true })).toEqual({ date: true });
    });

    it('is `date` when what a form holds is not a day, which is nothing a field could have given it', () => {
      expect(rangeErrors({ from: 'March', to: null }, { from: false, to: false })).toEqual({ date: true });
      expect(rangeErrors({ from: '2026-02-30', to: '2026-03-01' }, { from: false, to: false })).toEqual({ date: true });
    });

    it('says `date` and not `dateOrder` when it cannot tell the order, because a day cannot be read', () => {
      expect(rangeErrors({ from: '2026-12-31', to: 'nope' }, { from: false, to: false })).toEqual({ date: true });
    });
  });
});
