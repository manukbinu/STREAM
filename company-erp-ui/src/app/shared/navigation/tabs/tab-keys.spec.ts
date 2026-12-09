import { tabMove } from './tab-keys';

describe('tabMove', () => {
  it('moves along a horizontal row with the horizontal arrows, and swaps them right to left', () => {
    expect(tabMove('ArrowRight', 'horizontal', false)).toBe('next');
    expect(tabMove('ArrowLeft', 'horizontal', false)).toBe('previous');
    expect(tabMove('ArrowRight', 'horizontal', true)).toBe('previous');
    expect(tabMove('ArrowLeft', 'horizontal', true)).toBe('next');
  });

  it('moves along a vertical column with the vertical arrows, in either direction of writing', () => {
    for (const rtl of [false, true]) {
      expect(tabMove('ArrowDown', 'vertical', rtl)).toBe('next');
      expect(tabMove('ArrowUp', 'vertical', rtl)).toBe('previous');
    }
  });

  it('leaves the arrows across the row to whoever they belong to', () => {
    expect(tabMove('ArrowDown', 'horizontal', false)).toBeNull();
    expect(tabMove('ArrowUp', 'horizontal', false)).toBeNull();
    expect(tabMove('ArrowRight', 'vertical', false)).toBeNull();
    expect(tabMove('ArrowLeft', 'vertical', false)).toBeNull();
  });

  it('goes to the first and the last with Home and End, either way up', () => {
    for (const orientation of ['horizontal', 'vertical'] as const) {
      expect(tabMove('Home', orientation, false)).toBe('first');
      expect(tabMove('End', orientation, false)).toBe('last');
    }
  });

  it('has no use for any other key', () => {
    for (const key of ['Tab', 'Enter', ' ', 'a', 'PageDown', 'Escape']) {
      expect(tabMove(key, 'horizontal', false)).toBeNull();
    }
  });
});
