import { Pipe, type PipeTransform } from '@angular/core';

// A letter is more than a code point: "é" can be one or two, and an emoji several. Where the browser can cut text into the units a
// person sees (every current one can), initials are cut that way.
const segmenter = typeof Intl !== 'undefined' && 'Segmenter' in Intl ? new Intl.Segmenter(undefined, { granularity: 'grapheme' }) : null;

const units = (text: string): string[] => (segmenter ? Array.from(segmenter.segment(text), (part) => part.segment) : Array.from(text));

const IS_LETTER_OR_DIGIT = /^[\p{L}\p{N}]/u;

/** The units of a word that count as letters: punctuation, symbols and emoji do not. */
const letters = (word: string): string[] => units(word).filter((unit) => IS_LETTER_OR_DIGIT.test(unit));

/**
 * The letters that stand for a name, as in an avatar: at most two, in capitals.
 *
 *  - two or more words: the first letter of the first and of the last (`Ada Lovelace` is `AL`, `Ada Augusta King` is `AK`);
 *  - one word: its first two letters (`Admin` is `AD`; one letter is `X`);
 *  - nothing that is a letter (empty, blank, `-`): `?`.
 *
 * Extra spaces, punctuation and symbols are ignored, and letters of any script count (`Émile Zola` is `ÉZ`, `山田 太郎` is `山太`).
 */
export function initials(name: string | null | undefined): string {
  const words = (name ?? '')
    .split(/\s+/u)
    .map(letters)
    .filter((word) => word.length > 0);

  if (words.length === 0) {
    return '?';
  }

  const picked = words.length === 1 ? words[0].slice(0, 2) : [words[0][0], words[words.length - 1][0]];
  // Capitalising can make a letter two (`ß` is `SS`); the result is still at most two.
  return units(picked.join('').toLocaleUpperCase()).slice(0, 2).join('');
}

/** `{{ 'Ada Lovelace' | erpInitials }}` is `AL`. See `initials`. */
@Pipe({ name: 'erpInitials' })
export class InitialsPipe implements PipeTransform {
  transform(name: string | null | undefined): string {
    return initials(name);
  }
}
