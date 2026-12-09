import { returnQuery, safeReturnUrl } from './return-url';

describe('safeReturnUrl', () => {
  it.each(['/', '/administration/companies', '/administration/companies?view=3', '/settings/theme#top'])('accepts the page %s', (url) => {
    expect(safeReturnUrl(url)).toBe(url);
  });

  it.each([
    ['null', null],
    ['undefined', undefined],
    ['a number', 7],
    ['an empty string', ''],
    ['another site', 'https://evil.example/'],
    ['a protocol-relative URL', '//evil.example'],
    ['a backslash trick', '/\\evil.example'],
    ['a script', 'javascript:alert(1)'],
    ['a relative path', 'administration'],
    ['a control character', '/a\nb'],
    ['a backslash', '/a\\b'],
    ['the sign-in page', '/login'],
    ['the sign-in page with a query', '/login?returnUrl=%2F'],
    ['the password page', '/change-password'],
    ['something very long', `/${'a'.repeat(2000)}`],
  ])('refuses %s', (_name, url) => {
    expect(safeReturnUrl(url)).toBeNull();
  });
});

describe('returnQuery', () => {
  it('carries a page the person can return to', () => {
    expect(returnQuery('/administration/users?view=2')).toEqual({ returnUrl: '/administration/users?view=2' });
  });

  it('carries nothing for the home page, or for anything unsafe', () => {
    expect(returnQuery('/')).toEqual({});
    expect(returnQuery('//evil.example')).toEqual({});
    expect(returnQuery('/login')).toEqual({});
  });
});
