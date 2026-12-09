/**
 * How many chips of a row are shown when the rest are summed up as "+N more".
 *
 * `widths` are the chips' own widths, in order, `room` is the width of the row, `gap` is the space between two neighbours and `more` is
 * the width the "+N more" mark takes. When every chip fits, they all are shown and there is no mark. When they do not, the mark takes its
 * place at the end, and as many chips as leave it room are shown. One chip is always shown (the row clips it if it must), so that the
 * control is never only a number.
 *
 * It is a function of numbers, so that it is the same in the browser and in a test, which has no layout to measure.
 */
export function chipsThatFit(widths: readonly number[], room: number, gap: number, more: number): number {
  const all = widths.reduce((sum, width, index) => sum + width + (index === 0 ? 0 : gap), 0);
  if (all <= room) {
    return widths.length;
  }

  // The mark is the last thing in the row, so every chip that is shown has a gap after it, before the next chip or the mark.
  let used = more;
  let count = 0;
  for (const width of widths) {
    if (used + gap + width > room) {
      break;
    }
    used += gap + width;
    count++;
  }
  return Math.max(count, 1);
}
