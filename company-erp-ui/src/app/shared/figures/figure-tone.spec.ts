import { sharePercent } from './figure-tone';

describe('sharePercent', () => {
  it.each([
    [0, 0, '0%'],
    [0, 10, '0%'],
    [5, 0, '0%'],
    [10, 10, '100%'],
    [12, 10, '100%'],
    [1184, 1331, '89%'],
    [1, 1331, '<1%'],
    [1330, 1331, '>99%'],
    [1, 2, '50%'],
  ])('says %i of %i as %s: never nothing for something, never all for less than all', (part, whole, words) => {
    expect(sharePercent(part, whole)).toBe(words);
  });
});
