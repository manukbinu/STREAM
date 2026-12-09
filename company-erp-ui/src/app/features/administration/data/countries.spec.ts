import { COUNTRY_CODES, countryName, countryOptions } from './countries';

describe('countries', () => {
  it('lists the 249 officially assigned codes, once each, in capitals', () => {
    expect(COUNTRY_CODES).toHaveLength(249);
    expect(new Set(COUNTRY_CODES).size).toBe(249);
    expect(COUNTRY_CODES.every((code) => /^[A-Z]{2}$/.test(code))).toBe(true);
  });

  it('names them, sorted by name, with the code as the second line', () => {
    const options = countryOptions('en');

    expect(options).toHaveLength(249);
    expect(options.find((option) => option.value === 'AE')).toEqual({ value: 'AE', label: 'United Arab Emirates', description: 'AE' });
    expect(options.map((option) => option.label)).toEqual([...options.map((option) => option.label)].sort((a, b) => a.localeCompare(b, 'en')));
  });

  it('gives the name of one country, whatever the case of the code, and nothing for no code', () => {
    expect(countryName('de')).toBe('Germany');
    expect(countryName('NG')).toBe('Nigeria');
    expect(countryName(null)).toBe('');
    expect(countryName('')).toBe('');
  });
});
