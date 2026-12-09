import { signal } from '@angular/core';
import { normalizeText } from './text';

/** What the navigation needs to know about each row. */
export interface NavigableItem {
  readonly label: string;
  readonly disabled?: boolean;
}

/** A pause this long ends the word being typed: "n", "e" and "w" typed within it are "new". */
export const TYPEAHEAD_PAUSE_MS = 600;

/** How far Page Up and Page Down go. */
const PAGE = 10;

/**
 * The keyboard behaviour of a vertical list of rows, shared by the select's list and the menu: which row is active, the arrow keys,
 * Home and End, Page Up and Page Down, and typing to jump to a row. Rows that are disabled are never active. It holds an index, not
 * the rows, so it works whether the rows really take focus (a menu) or only look as if they do (`aria-activedescendant`, the select).
 *
 * It is plain TypeScript with one signal, so a template can read `activeIndex` and the unit tests need no component.
 */
export class ListNavigation {
  private readonly current = signal(-1);
  /** The index of the active row, or -1 when there is none. */
  readonly activeIndex = this.current.asReadonly();

  private readonly items: () => readonly NavigableItem[];
  private readonly wrap: boolean;
  private buffer = '';
  private timer: ReturnType<typeof setTimeout> | undefined;

  /** `items` is read each time, so the rows may change under it. `wrap` makes the arrows go round the ends (a menu does, a select does not). */
  constructor(items: () => readonly NavigableItem[], options: { readonly wrap?: boolean } = {}) {
    this.items = items;
    this.wrap = options.wrap ?? false;
  }

  /** Whether row `index` exists and can be chosen. */
  isEnabled(index: number): boolean {
    const item = this.items()[index];
    return item !== undefined && item.disabled !== true;
  }

  /** Makes row `index` the active one, if it can be chosen. Returns whether it is now active. */
  set(index: number): boolean {
    if (!this.isEnabled(index)) {
      return false;
    }
    this.current.set(index);
    return true;
  }

  /** No row is active. */
  clear(): void {
    this.current.set(-1);
    this.resetTypeahead();
  }

  first(): boolean {
    return this.set(this.find(0, 1));
  }

  last(): boolean {
    return this.set(this.find(this.items().length - 1, -1));
  }

  /** The next (1) or previous (-1) row that can be chosen. With none active, down goes to the first row and up to the last. */
  move(step: 1 | -1): boolean {
    const count = this.items().length;
    const from = this.current();
    if (count === 0) {
      return false;
    }
    if (from < 0) {
      return step === 1 ? this.first() : this.last();
    }

    if (this.wrap) {
      for (let offset = 1; offset < count; offset++) {
        const index = (((from + step * offset) % count) + count) % count;
        if (this.isEnabled(index)) {
          return this.set(index);
        }
      }
      return false;
    }

    const index = this.find(from + step, step);
    return index >= 0 && this.set(index);
  }

  /** A page down (1) or up (-1): ten rows on, or as far as the list goes. */
  page(step: 1 | -1): boolean {
    const count = this.items().length;
    if (count === 0) {
      return false;
    }

    const target = Math.min(Math.max(Math.max(this.current(), 0) + step * PAGE, 0), count - 1);
    // Land on the row asked for, or the nearest one before it that can be chosen; if the rest of the page is disabled, the next one.
    const index = this.find(target, step === 1 ? -1 : 1);
    return this.set(index >= 0 ? index : this.find(target, step));
  }

  /**
   * Moves by what a key means in a vertical list: the arrows, Home and End (unless `homeEnd` is off, as in a search box where they move
   * the caret), Page Up and Page Down. Returns whether it was one of those, so that the caller can stop the browser scrolling the page with it.
   * A key pressed with Ctrl, Alt or Meta is somebody else's.
   */
  handleKey(event: KeyboardEvent, options: { readonly homeEnd?: boolean } = {}): boolean {
    if (event.ctrlKey || event.altKey || event.metaKey) {
      return false;
    }

    switch (event.key) {
      case 'ArrowDown':
        this.move(1);
        break;
      case 'ArrowUp':
        this.move(-1);
        break;
      case 'PageDown':
        this.page(1);
        break;
      case 'PageUp':
        this.page(-1);
        break;
      case 'Home':
        if (options.homeEnd === false) {
          return false;
        }
        this.first();
        break;
      case 'End':
        if (options.homeEnd === false) {
          return false;
        }
        this.last();
        break;
      default:
        return false;
    }

    this.resetTypeahead();
    return true;
  }

  /**
   * Typing: moves to the next row whose label starts with what has been typed in the last moment, ignoring capitals and accents.
   * One letter, or the same letter repeated, goes round the rows that start with it. Returns whether a row was found.
   */
  typeahead(character: string): boolean {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.resetTypeahead(), TYPEAHEAD_PAUSE_MS);
    this.buffer += normalizeText(character);

    const items = this.items();
    const count = items.length;
    if (count === 0 || this.buffer === '') {
      return false;
    }

    const repeated = [...this.buffer].every((letter) => letter === this.buffer[0]);
    const needle = repeated ? this.buffer[0] : this.buffer;
    // A single letter goes on from the row after the active one; a longer word may stay on the row it is on while it narrows down.
    const start = repeated ? this.current() + 1 : Math.max(this.current(), 0);

    for (let offset = 0; offset < count; offset++) {
      const index = (start + offset) % count;
      if (this.isEnabled(index) && normalizeText(items[index].label).trimStart().startsWith(needle)) {
        return this.set(index);
      }
    }
    return false;
  }

  resetTypeahead(): void {
    clearTimeout(this.timer);
    this.timer = undefined;
    this.buffer = '';
  }

  /** Whether a word is being typed right now (a space is then part of it, not a key that chooses). */
  get typing(): boolean {
    return this.buffer !== '';
  }

  destroy(): void {
    this.resetTypeahead();
  }

  /** The first row that can be chosen at or after `from`, walking by `step`; -1 when there is none. */
  private find(from: number, step: 1 | -1): number {
    const count = this.items().length;
    for (let index = from; index >= 0 && index < count; index += step) {
      if (this.isEnabled(index)) {
        return index;
      }
    }
    return -1;
  }
}
