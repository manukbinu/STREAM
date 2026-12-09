import { afterEach, beforeEach, vi } from 'vitest';
import { ListNavigation, TYPEAHEAD_PAUSE_MS, type NavigableItem } from './list-navigation';

const rows = (...labels: string[]): NavigableItem[] => labels.map((label) => ({ label }));
const press = (key: string, init: KeyboardEventInit = {}) => new KeyboardEvent('keydown', { key, ...init });

describe('ListNavigation', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  describe('the arrows', () => {
    it('has no active row to begin with', () => {
      expect(new ListNavigation(() => rows('a', 'b')).activeIndex()).toBe(-1);
    });

    it('goes to the first row on down and to the last on up when none is active', () => {
      const down = new ListNavigation(() => rows('a', 'b', 'c'));
      const up = new ListNavigation(() => rows('a', 'b', 'c'));

      down.move(1);
      up.move(-1);

      expect([down.activeIndex(), up.activeIndex()]).toEqual([0, 2]);
    });

    it('steps over rows that are disabled', () => {
      const nav = new ListNavigation(() => [{ label: 'a' }, { label: 'b', disabled: true }, { label: 'c' }]);
      nav.first();

      nav.move(1);
      expect(nav.activeIndex()).toBe(2);
      nav.move(-1);
      expect(nav.activeIndex()).toBe(0);
    });

    it('stops at the ends when it does not wrap', () => {
      const nav = new ListNavigation(() => rows('a', 'b'));
      nav.last();

      expect(nav.move(1)).toBe(false);
      expect(nav.activeIndex()).toBe(1);

      nav.first();
      expect(nav.move(-1)).toBe(false);
      expect(nav.activeIndex()).toBe(0);
    });

    it('goes round the ends when it wraps, and still skips what is disabled', () => {
      const nav = new ListNavigation(() => [{ label: 'a' }, { label: 'b' }, { label: 'c', disabled: true }], { wrap: true });
      nav.set(1);

      nav.move(1);
      expect(nav.activeIndex()).toBe(0);
      nav.move(-1);
      expect(nav.activeIndex()).toBe(1);
    });

    it('does nothing when there is nothing to move to', () => {
      expect(new ListNavigation(() => []).move(1)).toBe(false);
      expect(new ListNavigation(() => [{ label: 'a', disabled: true }]).move(1)).toBe(false);
    });

    it('goes to the first and last rows that can be chosen', () => {
      const nav = new ListNavigation(() => [{ label: 'a', disabled: true }, { label: 'b' }, { label: 'c' }, { label: 'd', disabled: true }]);

      nav.first();
      expect(nav.activeIndex()).toBe(1);
      nav.last();
      expect(nav.activeIndex()).toBe(2);
    });

    it('refuses to make a disabled or missing row active', () => {
      const nav = new ListNavigation(() => [{ label: 'a' }, { label: 'b', disabled: true }]);

      expect(nav.set(1)).toBe(false);
      expect(nav.set(5)).toBe(false);
      expect(nav.set(-1)).toBe(false);
      expect(nav.activeIndex()).toBe(-1);
      expect(nav.set(0)).toBe(true);
    });

    it('reads the rows each time, so they may change under it', () => {
      let current = rows('a', 'b', 'c');
      const nav = new ListNavigation(() => current);
      nav.last();
      expect(nav.activeIndex()).toBe(2);

      current = rows('a', 'b');
      expect(nav.isEnabled(nav.activeIndex())).toBe(false);
      nav.last();
      expect(nav.activeIndex()).toBe(1);
    });

    it('can be cleared', () => {
      const nav = new ListNavigation(() => rows('a'));
      nav.first();

      nav.clear();

      expect(nav.activeIndex()).toBe(-1);
    });
  });

  describe('pages', () => {
    const many = rows(...Array.from({ length: 30 }, (_, index) => `row ${index}`));

    it('goes ten rows on, and stops at the end of the list', () => {
      const nav = new ListNavigation(() => many);
      nav.first();

      nav.page(1);
      expect(nav.activeIndex()).toBe(10);
      nav.page(1);
      nav.page(1);
      nav.page(1);
      expect(nav.activeIndex()).toBe(29);
    });

    it('goes ten rows back, and stops at the start', () => {
      const nav = new ListNavigation(() => many);
      nav.set(25);

      nav.page(-1);
      expect(nav.activeIndex()).toBe(15);
      nav.page(-1);
      nav.page(-1);
      expect(nav.activeIndex()).toBe(0);
    });

    it('lands on a row that can be chosen', () => {
      const nav = new ListNavigation(() => many.map((row, index) => (index === 10 ? { ...row, disabled: true } : row)));
      nav.first();

      nav.page(1);

      expect(nav.activeIndex()).toBe(9);
    });
  });

  describe('keys', () => {
    const nav = () => {
      const navigation = new ListNavigation(() => rows('a', 'b', 'c'));
      navigation.set(1);
      return navigation;
    };

    it.each([
      ['ArrowDown', 2],
      ['ArrowUp', 0],
      ['Home', 0],
      ['End', 2],
      ['PageDown', 2],
      ['PageUp', 0],
    ])('%s is a navigation key and moves to row %i', (key, expected) => {
      const navigation = nav();

      expect(navigation.handleKey(press(key))).toBe(true);
      expect(navigation.activeIndex()).toBe(expected);
    });

    it('leaves Home and End alone when asked to (a search box uses them to move the caret)', () => {
      const navigation = nav();

      expect(navigation.handleKey(press('Home'), { homeEnd: false })).toBe(false);
      expect(navigation.handleKey(press('End'), { homeEnd: false })).toBe(false);
      expect(navigation.activeIndex()).toBe(1);
    });

    it('says an arrow was handled even at the end of the list, so that the page does not scroll with it', () => {
      const navigation = nav();
      navigation.last();

      expect(navigation.handleKey(press('ArrowDown'))).toBe(true);
      expect(navigation.activeIndex()).toBe(2);
    });

    it.each(['a', 'Enter', 'Tab', 'Escape', ' '])('does not handle %j', (key) => {
      expect(nav().handleKey(press(key))).toBe(false);
    });

    it.each([{ ctrlKey: true }, { altKey: true }, { metaKey: true }])('leaves %o to someone else', (modifier) => {
      const navigation = nav();

      expect(navigation.handleKey(press('ArrowDown', modifier))).toBe(false);
      expect(navigation.activeIndex()).toBe(1);
    });
  });

  describe('typing', () => {
    const countries = () => rows('Austria', 'Australia', 'France', 'Zürich', 'Ñandú', 'new york', 'New Delhi');

    it('goes to the first row that starts with what was typed, whatever the capitals and accents', () => {
      const nav = new ListNavigation(countries);

      expect(nav.typeahead('f')).toBe(true);
      expect(nav.activeIndex()).toBe(2);

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
      nav.typeahead('Z');
      expect(nav.activeIndex()).toBe(3);

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
      nav.typeahead('n');
      expect(nav.activeIndex()).toBe(4); // "Ñandú" starts with an n once the accent is ignored
    });

    it('narrows down as more is typed, staying on the row it is on while that still matches', () => {
      const nav = new ListNavigation(countries);

      nav.typeahead('a');
      expect(nav.activeIndex()).toBe(0); // Austria
      nav.typeahead('u');
      expect(nav.activeIndex()).toBe(0); // "au" still matches Austria
      nav.typeahead('s');
      nav.typeahead('t');
      nav.typeahead('r');
      nav.typeahead('a');
      expect(nav.activeIndex()).toBe(1); // "austra" is Australia
    });

    it('goes round the rows that start with the letter when the same letter is pressed again', () => {
      const nav = new ListNavigation(countries);

      nav.typeahead('a');
      expect(nav.activeIndex()).toBe(0);
      nav.typeahead('a');
      expect(nav.activeIndex()).toBe(1);
      nav.typeahead('a');
      expect(nav.activeIndex()).toBe(0);
    });

    it('starts a new word after a pause', () => {
      const nav = new ListNavigation(countries);
      nav.typeahead('f');
      expect(nav.typing).toBe(true);

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);

      expect(nav.typing).toBe(false);
      nav.typeahead('a');
      expect(nav.activeIndex()).toBe(0);
    });

    it('can type a word that has a space in it', () => {
      const nav = new ListNavigation(countries);

      'new d'.split('').forEach((letter) => nav.typeahead(letter));

      expect(nav.activeIndex()).toBe(6);
    });

    it('skips rows that are disabled and says when nothing matches', () => {
      const nav = new ListNavigation(() => [{ label: 'Alpha', disabled: true }, { label: 'Alpine' }, { label: 'Beta' }]);

      expect(nav.typeahead('a')).toBe(true);
      expect(nav.activeIndex()).toBe(1);

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
      expect(nav.typeahead('q')).toBe(false);
      expect(nav.activeIndex()).toBe(1);
    });

    it('does nothing for a list with nothing in it', () => {
      expect(new ListNavigation(() => []).typeahead('a')).toBe(false);
    });

    it('forgets what was typed when an arrow is pressed', () => {
      const nav = new ListNavigation(countries);
      nav.typeahead('f');

      nav.handleKey(press('ArrowDown'));

      expect(nav.typing).toBe(false);
    });

    it('stops its timer when it is destroyed', () => {
      const nav = new ListNavigation(countries);
      nav.typeahead('f');

      nav.destroy();

      expect(nav.typing).toBe(false);
      expect(vi.getTimerCount()).toBe(0);
    });
  });
});
