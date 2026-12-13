import { CODE_COOLDOWN_SECONDS, CODE_DIGITS, isCode, secondsUntilNewCode } from './mail-code';

describe('isCode', () => {
  it('is six digits, with nothing else but spaces round them', () => {
    expect(CODE_DIGITS).toBe(6);
    expect(isCode('123456')).toBe(true);
    expect(isCode(' 004512 ')).toBe(true);
  });

  it.each(['', '12345', '1234567', '12 3456', 'abcdef', '12345a', '١٢٣٤٥٦'])('is not %j', (value) => {
    expect(isCode(value)).toBe(false);
  });
});

describe('secondsUntilNewCode', () => {
  const SENT = '2026-12-13T08:00:00+00:00';
  const at = (seconds: number) => new Date(SENT).getTime() + seconds * 1000;

  it('is a minute at the moment the code was sent, and counts down', () => {
    expect(CODE_COOLDOWN_SECONDS).toBe(60);
    expect(secondsUntilNewCode(SENT, at(0))).toBe(60);
    expect(secondsUntilNewCode(SENT, at(18))).toBe(42);
    expect(secondsUntilNewCode(SENT, at(59))).toBe(1);
  });

  it('rounds up, so it never says 0 while the server would still refuse', () => {
    expect(secondsUntilNewCode(SENT, at(59.2))).toBe(1);
    expect(secondsUntilNewCode(SENT, at(0.1))).toBe(60);
  });

  it('is 0 once the minute has passed, and when no code was sent', () => {
    expect(secondsUntilNewCode(SENT, at(60))).toBe(0);
    expect(secondsUntilNewCode(SENT, at(3600))).toBe(0);
    expect(secondsUntilNewCode(null, at(0))).toBe(0);
  });

  it('is 0 for a moment that is not one', () => {
    expect(secondsUntilNewCode('soon', at(0))).toBe(0);
  });

  it('reads the fraction of a second the server writes', () => {
    expect(secondsUntilNewCode('2026-12-13T08:00:00.1234567+00:00', new Date('2026-12-13T08:00:30.200+00:00').getTime())).toBe(30);
  });
});
