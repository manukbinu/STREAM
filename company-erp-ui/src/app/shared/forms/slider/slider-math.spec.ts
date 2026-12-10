import { afterKey, pageOf, placesOf, positions, ratio, scaleOf, snap } from './slider-math';

describe('slider maths', () => {
  describe('scaleOf', () => {
    it('is the scale it was given', () => {
      expect(scaleOf(0, 10, 2)).toEqual({ min: 0, max: 10, step: 2 });
    });

    it('is a scale that makes sense whatever it was given: ends the right way round, a step that is a positive number', () => {
      expect(scaleOf(5, 1, 1)).toEqual({ min: 5, max: 5, step: 1 });
      expect(scaleOf(0, 10, 0)).toEqual({ min: 0, max: 10, step: 1 });
      expect(scaleOf(0, 10, -3)).toEqual({ min: 0, max: 10, step: 1 });
      expect(scaleOf(Number.NaN, Number.NaN, Number.NaN)).toEqual({ min: 0, max: 100, step: 1 });
    });
  });

  describe('placesOf', () => {
    it.each([
      [1, 0],
      [10, 0],
      [0.5, 1],
      [0.25, 2],
      [0.05, 2],
      [1e-7, 7],
    ])('a step of %s has %s places', (step, places) => {
      expect(placesOf(step)).toBe(places);
    });
  });

  describe('snap', () => {
    const scale = scaleOf(0, 10, 2);

    it('puts a value on its nearest step', () => {
      expect(snap(3.2, scale)).toBe(4);
      expect(snap(2.9, scale)).toBe(2);
      expect(snap(4, scale)).toBe(4);
    });

    it('keeps it within the ends', () => {
      expect(snap(-5, scale)).toBe(0);
      expect(snap(99, scale)).toBe(10);
    });

    it('stops at the last step before the end when the end is not on a step, as the browser\'s own field does', () => {
      expect(snap(10, scaleOf(0, 10, 3))).toBe(9);
      expect(snap(9, scaleOf(0, 10, 3))).toBe(9);
      expect(snap(11, scaleOf(0, 10, 3))).toBe(9);
      expect(afterKey('End', 0, scaleOf(0, 10, 3), 1)).toBe(9);
    });

    it('counts steps from the start, not from zero', () => {
      expect(snap(7, scaleOf(5, 20, 5))).toBe(5);
      expect(snap(8, scaleOf(5, 20, 5))).toBe(10);
    });

    it('is not fooled by floating point: three steps of a tenth are 0.3', () => {
      const tenths = scaleOf(0, 1, 0.1);

      expect(snap(0.1 + 0.2, tenths)).toBe(0.3);
      expect(snap(0.7000000000000001, tenths)).toBe(0.7);
      expect(snap(0.05 * 3, scaleOf(0, 1, 0.05))).toBe(0.15);
    });
  });

  describe('positions and ratio', () => {
    it('counts the places a value can be, ends included', () => {
      expect(positions(scaleOf(0, 2, 1))).toBe(3);
      expect(positions(scaleOf(0, 100, 5))).toBe(21);
      expect(positions(scaleOf(0, 1, 0.1))).toBe(11);
      expect(positions(scaleOf(0, 10, 3))).toBe(4);
    });

    it('says where a value is along the scale, 0 to 1', () => {
      expect(ratio(0, scaleOf(0, 10, 1))).toBe(0);
      expect(ratio(5, scaleOf(0, 10, 1))).toBe(0.5);
      expect(ratio(10, scaleOf(0, 10, 1))).toBe(1);
      expect(ratio(15, scaleOf(10, 20, 1))).toBe(0.5);
      expect(ratio(50, scaleOf(0, 10, 1))).toBe(1);
      expect(ratio(3, scaleOf(3, 3, 1))).toBe(0);
    });
  });

  describe('pageOf', () => {
    it('is a tenth of the way, in whole steps, and never less than a step', () => {
      expect(pageOf(scaleOf(0, 100, 1))).toBe(10);
      expect(pageOf(scaleOf(0, 100, 5))).toBe(10);
      expect(pageOf(scaleOf(0, 2, 1))).toBe(1);
      expect(pageOf(scaleOf(0, 1, 0.05))).toBe(0.1);
    });
  });

  describe('afterKey', () => {
    const scale = scaleOf(0, 100, 5);

    it.each([
      ['ArrowRight', 50, 55],
      ['ArrowUp', 50, 55],
      ['ArrowLeft', 50, 45],
      ['ArrowDown', 50, 45],
      ['PageUp', 50, 60],
      ['PageDown', 50, 40],
      ['Home', 50, 0],
      ['End', 50, 100],
    ])('%s from %s goes to %s', (key, from, to) => {
      expect(afterKey(key, from, scale, 1)).toBe(to);
    });

    it('goes the other way with Left and Right in a language read from right to left, and not with Up and Down', () => {
      expect(afterKey('ArrowRight', 50, scale, -1)).toBe(45);
      expect(afterKey('ArrowLeft', 50, scale, -1)).toBe(55);
      expect(afterKey('ArrowUp', 50, scale, -1)).toBe(55);
      expect(afterKey('ArrowDown', 50, scale, -1)).toBe(45);
    });

    it('stops at the ends', () => {
      expect(afterKey('ArrowRight', 100, scale, 1)).toBe(100);
      expect(afterKey('ArrowLeft', 0, scale, 1)).toBe(0);
      expect(afterKey('PageUp', 95, scale, 1)).toBe(100);
      expect(afterKey('PageDown', 5, scale, 1)).toBe(0);
    });

    it('does nothing for a key it has no use for', () => {
      expect(afterKey('a', 50, scale, 1)).toBeNull();
      expect(afterKey('Enter', 50, scale, 1)).toBeNull();
      expect(afterKey('Tab', 50, scale, 1)).toBeNull();
    });
  });
});
