import { isAnonymousUrl, isApiUrl, isContextFreeUrl, isCookieAuthUrl } from './api-paths';

describe('api paths', () => {
  it('recognises the application API, and nothing else', () => {
    expect(isApiUrl('/api/v1/me')).toBe(true);
    expect(isApiUrl('/api/v1/administration/companies?page=2')).toBe(true);
    expect(isApiUrl('https://localhost:7100/api/v1/me')).toBe(true);
    expect(isApiUrl('/assets/logo.svg')).toBe(false);
    expect(isApiUrl('https://example.test/api/v1/me?x=/api/v1/')).toBe(true);
    expect(isApiUrl('/apiary/v1/x')).toBe(false);
    expect(isApiUrl('https://example.test/other')).toBe(false);
  });

  it('knows the three calls that use the refresh cookie', () => {
    for (const path of ['login', 'refresh', 'logout']) {
      expect(isCookieAuthUrl(`/api/v1/auth/${path}`)).toBe(true);
    }
    expect(isCookieAuthUrl('/api/v1/auth/change-password')).toBe(false);
    expect(isCookieAuthUrl('/api/v1/auth/login/extra')).toBe(false);
  });

  it('knows the calls open to everyone', () => {
    expect(isAnonymousUrl('/api/v1/auth/login')).toBe(true);
    expect(isAnonymousUrl('/api/v1/public/branding')).toBe(true);
    expect(isAnonymousUrl('/api/v1/me')).toBe(false);
    expect(isAnonymousUrl('/api/v1/auth/change-password')).toBe(false);
  });

  it('knows the calls that carry no working context', () => {
    for (const url of ['/api/v1/auth/change-password', '/api/v1/me', '/api/v1/me/permissions', '/api/v1/public/branding', '/api/v1/settings/preferences']) {
      expect(isContextFreeUrl(url), url).toBe(true);
    }
    for (const url of ['/api/v1/administration/companies', '/api/v1/settings/organization-defaults', '/api/v1/system/status']) {
      expect(isContextFreeUrl(url), url).toBe(false);
    }
  });
});
