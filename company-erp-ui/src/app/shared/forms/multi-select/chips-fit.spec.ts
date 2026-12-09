import { chipsThatFit } from './chips-fit';

describe('chipsThatFit', () => {
  it('shows every chip when they all fit, with their gaps, and keeps no room for the mark', () => {
    expect(chipsThatFit([50, 50, 50], 160, 5, 40)).toBe(3); // 150 + 2 gaps of 5 = 160
    expect(chipsThatFit([], 100, 5, 40)).toBe(0);
    expect(chipsThatFit([80], 80, 5, 40)).toBe(1);
  });

  it('shows as many as leave room for the mark when they do not all fit', () => {
    // 4 chips of 50 need 215; with the mark (40) and a gap after each shown chip: 40 + 55 = 95, 150, 205 > 160 stops at 2.
    expect(chipsThatFit([50, 50, 50, 50], 160, 5, 40)).toBe(2);
    expect(chipsThatFit([50, 50, 50, 50], 205, 5, 40)).toBe(3);
  });

  it('counts the gap between the last shown chip and the mark', () => {
    // 2 chips (50 + 5 + 50 = 105) and the mark after a gap (5 + 40) need exactly 150.
    expect(chipsThatFit([50, 50, 50], 150, 5, 40)).toBe(2);
    expect(chipsThatFit([50, 50, 50], 149, 5, 40)).toBe(1);
  });

  it('stops at the first chip that does not fit, even when a later one is narrower', () => {
    expect(chipsThatFit([50, 120, 10], 130, 5, 40)).toBe(1);
  });

  it('always shows one chip, which the row clips, so that the control is never only a number', () => {
    expect(chipsThatFit([300, 300], 100, 5, 40)).toBe(1);
    expect(chipsThatFit([300, 300], 0, 5, 40)).toBe(1);
  });
});
