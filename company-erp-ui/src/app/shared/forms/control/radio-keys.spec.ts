import { radioMove, radioTarget } from './radio-keys';

describe('radio keys', () => {
  describe('radioMove', () => {
    it.each([
      ['ArrowDown', 'next'],
      ['ArrowRight', 'next'],
      ['ArrowUp', 'previous'],
      ['ArrowLeft', 'previous'],
      ['Home', 'first'],
      ['End', 'last'],
    ] as const)('%s asks for %s', (key, move) => {
      expect(radioMove(key, false)).toBe(move);
    });

    it('swaps the horizontal arrows in a language written right to left, and only those', () => {
      expect(radioMove('ArrowRight', true)).toBe('previous');
      expect(radioMove('ArrowLeft', true)).toBe('next');
      expect(radioMove('ArrowDown', true)).toBe('next');
      expect(radioMove('ArrowUp', true)).toBe('previous');
    });

    it('leaves every other key alone', () => {
      expect(['Tab', 'Enter', ' ', 'a', 'Escape'].map((key) => radioMove(key, false))).toEqual([null, null, null, null, null]);
    });
  });

  describe('radioTarget', () => {
    const all = [true, true, true];

    it('moves one, and goes round the ends', () => {
      expect(radioTarget(all, 0, 'next')).toBe(1);
      expect(radioTarget(all, 2, 'next')).toBe(0);
      expect(radioTarget(all, 0, 'previous')).toBe(2);
    });

    it('passes over what cannot be chosen', () => {
      expect(radioTarget([true, false, true], 0, 'next')).toBe(2);
      expect(radioTarget([true, false, true], 2, 'previous')).toBe(0);
      expect(radioTarget([false, true, true], 0, 'first')).toBe(1);
      expect(radioTarget([true, true, false], 0, 'last')).toBe(1);
    });

    it('comes back to where it started when that is all there is', () => {
      expect(radioTarget([false, true, false], 1, 'next')).toBe(1);
    });

    it('goes nowhere when nothing can be chosen', () => {
      expect([radioTarget([false, false], 0, 'next'), radioTarget([false, false], 0, 'first'), radioTarget([], 0, 'last')]).toEqual([null, null, null]);
    });
  });
});
