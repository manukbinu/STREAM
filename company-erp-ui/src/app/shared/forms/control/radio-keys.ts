/** What a key asks of a group of radios, in the order of the group. */
export type RadioMove = 'next' | 'previous' | 'first' | 'last';

/**
 * The arrow keys, in both directions and both axes, and Home and End, as the WAI-ARIA radio group pattern has them. In a language
 * written right to left, the horizontal arrows swap: the next option is on the left. Any other key is not for the group.
 */
export function radioMove(key: string, rtl: boolean): RadioMove | null {
  switch (key) {
    case 'ArrowDown':
      return 'next';
    case 'ArrowUp':
      return 'previous';
    case 'ArrowRight':
      return rtl ? 'previous' : 'next';
    case 'ArrowLeft':
      return rtl ? 'next' : 'previous';
    case 'Home':
      return 'first';
    case 'End':
      return 'last';
    default:
      return null;
  }
}

/**
 * Where the key takes the focus: `usable[i]` says whether option `i` can be chosen. Moving goes round the ends, and passes over
 * what cannot be chosen. Returns `null` when nothing can be.
 */
export function radioTarget(usable: readonly boolean[], from: number, move: RadioMove): number | null {
  const count = usable.length;
  if (move === 'first') {
    const first = usable.indexOf(true);
    return first === -1 ? null : first;
  }
  if (move === 'last') {
    const last = usable.lastIndexOf(true);
    return last === -1 ? null : last;
  }

  const step = move === 'next' ? 1 : -1;
  for (let offset = 1; offset <= count; offset++) {
    const index = (((from + step * offset) % count) + count) % count;
    if (usable[index]) {
      return index;
    }
  }
  return null;
}
