import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { BrandingService, DEFAULT_BRANDING, DEFAULT_FAVICON, EMPTY_LOGIN_PAGE, readLoginPage } from './branding-service';

describe('BrandingService', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  function create() {
    const service = TestBed.inject(BrandingService);
    TestBed.tick();
    return { service, http: TestBed.inject(HttpTestingController) };
  }

  const answer = async (body: Record<string, unknown> | null) => {
    const { service, http } = create();
    http.expectOne('/api/v1/public/branding').flush(body);
    await Promise.resolve();
    TestBed.tick();
    return service;
  };

  it('shows the application\'s own name and look until the server has answered', () => {
    const { service, http } = create();
    http.expectOne('/api/v1/public/branding');

    expect(service.branding()).toEqual(DEFAULT_BRANDING);
    expect(service.displayName()).toBe('Company ERP');
    expect(service.loginPage()).toEqual(EMPTY_LOGIN_PAGE);
  });

  it('shows what the server says, the company\'s name first', async () => {
    const service = await answer({ applicationName: 'Company ERP', companyName: 'Northwind Traders', logoUrl: null, backgroundUrl: null, loginPage: {} });

    expect(service.applicationName()).toBe('Company ERP');
    expect(service.displayName()).toBe('Northwind Traders');
  });

  it('shows what the organization chose for the sign-in page', async () => {
    const service = await answer({
      applicationName: 'Company ERP',
      companyName: 'Northwind Traders',
      logoUrl: '/api/v1/public/media/7',
      backgroundUrl: '/api/v1/public/media/8',
      loginPage: {
        headline: 'Welcome to Northwind',
        message: 'Authorised staff only.\nAsk IT for access.',
        accentColor: '#0D9488',
        backgroundColor: '#0f2a22',
        logoUrl: '/api/v1/public/media/7',
        backgroundUrl: '/api/v1/public/media/8',
      },
    });

    expect(service.loginPage()).toEqual({
      headline: 'Welcome to Northwind',
      message: 'Authorised staff only.\nAsk IT for access.',
      accentColor: '#0d9488',
      backgroundColor: '#0f2a22',
      logoUrl: '/api/v1/public/media/7',
      backgroundUrl: '/api/v1/public/media/8',
    });
  });

  it('is the application\'s own look for what the organization did not say', async () => {
    const service = await answer({ applicationName: 'Company ERP', companyName: null, loginPage: { headline: null, message: null, accentColor: null, backgroundColor: null, logoUrl: null, backgroundUrl: null } });

    expect(service.branding()).toEqual(DEFAULT_BRANDING);
  });

  it('is the application\'s own look when an older server says nothing of the sign-in page', async () => {
    const service = await answer({ applicationName: 'Company ERP', companyName: 'Northwind Traders', logoUrl: '/api/v1/public/media/7', backgroundUrl: null });

    expect(service.loginPage()).toEqual(EMPTY_LOGIN_PAGE);
    expect(service.displayName()).toBe('Northwind Traders');
  });

  it('keeps the defaults when the server cannot be reached', async () => {
    const { service, http } = create();

    http.expectOne('/api/v1/public/branding').flush(null, { status: 502, statusText: 'Bad Gateway' });
    await Promise.resolve();
    TestBed.tick();

    expect(service.branding()).toEqual(DEFAULT_BRANDING);
  });

  it('asks the server again when it is told the sign-in page has changed, and shows the new answer', async () => {
    const service = await answer({ applicationName: 'Company ERP', companyName: 'Northwind Traders', loginPage: { headline: 'Welcome' } });
    expect(service.loginPage().headline).toBe('Welcome');

    service.reload();
    TestBed.tick();
    TestBed.inject(HttpTestingController).expectOne('/api/v1/public/branding').flush({ applicationName: 'Company ERP', companyName: 'Northwind Traders', loginPage: { headline: 'Welcome back' } });
    await Promise.resolve();
    TestBed.tick();

    expect(service.loginPage().headline).toBe('Welcome back');
  });

  const favicon = () => document.head.querySelector('link[rel="icon"]');

  it('uses the uploaded logo as the tab icon', async () => {
    await answer({ loginPage: { logoUrl: '/api/v1/public/media/7' } });

    expect(favicon()?.getAttribute('href')).toBe('/api/v1/public/media/7');
    expect(favicon()?.hasAttribute('type')).toBe(false);
  });

  it('uses the default tab icon while no logo is uploaded', async () => {
    await answer({ loginPage: { logoUrl: null } });

    expect(favicon()?.getAttribute('href')).toBe(DEFAULT_FAVICON);
    expect(favicon()?.getAttribute('type')).toBe('image/svg+xml');
  });

  it('goes back to the default tab icon when the logo is removed', async () => {
    const service = await answer({ loginPage: { logoUrl: '/api/v1/public/media/7' } });

    service.reload();
    TestBed.tick();
    TestBed.inject(HttpTestingController).expectOne('/api/v1/public/branding').flush({ loginPage: { logoUrl: null } });
    await Promise.resolve();
    TestBed.tick();

    expect(favicon()?.getAttribute('href')).toBe(DEFAULT_FAVICON);
    expect(document.head.querySelectorAll('link[rel="icon"]')).toHaveLength(1);
  });

  it('keeps the defaults when the answer is nothing at all', async () => {
    const service = await answer(null);

    expect(service.branding()).toEqual(DEFAULT_BRANDING);
  });
});

describe('readLoginPage', () => {
  it('keeps a colour only if it is one, in lower case', () => {
    expect(readLoginPage({ accentColor: '#ABCDEF', backgroundColor: 'red' })).toMatchObject({ accentColor: '#abcdef', backgroundColor: null });
    expect(readLoginPage({ accentColor: '#abc', backgroundColor: 'url(javascript:alert(1))' })).toMatchObject({ accentColor: null, backgroundColor: null });
    expect(readLoginPage({ accentColor: 7 })).toMatchObject({ accentColor: null });
  });

  it('keeps a picture only if it is on this server', () => {
    expect(readLoginPage({ logoUrl: '/api/v1/public/media/1' })).toMatchObject({ logoUrl: '/api/v1/public/media/1' });
    expect(readLoginPage({ logoUrl: 'https://elsewhere.example/logo.png', backgroundUrl: '//elsewhere.example/b.png' })).toMatchObject({ logoUrl: null, backgroundUrl: null });
    expect(readLoginPage({ logoUrl: 'javascript:alert(1)', backgroundUrl: 'data:image/png;base64,AAAA' })).toMatchObject({ logoUrl: null, backgroundUrl: null });
  });

  it('keeps words only if there are some', () => {
    expect(readLoginPage({ headline: '  ', message: '' })).toMatchObject({ headline: null, message: null });
    expect(readLoginPage({ headline: 'Hello', message: 3 })).toMatchObject({ headline: 'Hello', message: null });
  });

  it('is empty for what is not an object', () => {
    expect(readLoginPage(null)).toEqual(EMPTY_LOGIN_PAGE);
    expect(readLoginPage('x')).toEqual(EMPTY_LOGIN_PAGE);
    expect(readLoginPage(undefined)).toEqual(EMPTY_LOGIN_PAGE);
  });
});
