import { timeZoneOptions } from './time-zones';

describe('time zones', () => {
  it('offers UTC first and then the IANA zones, each once', () => {
    const options = timeZoneOptions();

    expect(options[0]).toEqual({ value: 'UTC', label: 'UTC' });
    expect(new Set(options.map((option) => option.value)).size).toBe(options.length);
    expect(options.some((option) => option.value === 'Asia/Dubai')).toBe(true);
  });

  it('writes a zone with spaces for the underscores, and keeps the id as the value', () => {
    const zone = timeZoneOptions().find((option) => option.value === 'America/New_York');

    expect(zone?.label).toBe('America/New York');
  });
});
