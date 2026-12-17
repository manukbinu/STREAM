/**
 * The hue of a mark of a chart, by what it is for and never by a colour's name.
 *
 * `primary`, `accent` and `secondary` tell kinds apart (a category, a list): they are the three hues a person may choose in Settings, in the one order in
 * which neighbours can be told apart by everybody (blue, teal, violet with the built-in colours: checked for the common kinds of colour blindness, in
 * light and dark). Use them in that order, and never put `secondary` beside `primary`: with the built-in colours a person who does not see red and green
 * apart cannot tell those two from each other. `neutral` is for what is left over ("Other"), `muted` for what is missing (the part of a whole that is
 * not filled). The four status tones are for marks that stand for a status, and only for those: a mark in the colour of "approved" says approved.
 *
 * The colour is never the only signal: every mark is named, with its figure, in words beside it.
 */
export type FigureTone = 'primary' | 'accent' | 'secondary' | 'neutral' | 'muted' | 'success' | 'warning' | 'danger' | 'info';

/**
 * A part of a whole as a percentage a person can trust: whole numbers, but never "0%" for something that is there nor "100%" for something that is not
 * all of it (`<1%`, `>99%`). Nothing of nothing is 0%.
 */
export function sharePercent(part: number, whole: number): string {
  if (!(whole > 0) || !(part > 0)) {
    return '0%';
  }
  if (part >= whole) {
    return '100%';
  }

  const percent = (part / whole) * 100;
  return percent < 1 ? '<1%' : percent > 99 ? '>99%' : `${Math.round(percent)}%`;
}
