import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AUTH_CHANNEL, AuthService } from '@erp/core';
import { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { problem, sessionResponse, silentChannel } from '../../../../testing/core';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { LoginPage } from './login';

@Component({ template: 'home' })
class Landing {}

class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

describe('LoginPage', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'login', component: LoginPage },
          { path: 'settings/theme', component: Landing },
          { path: '', component: Landing },
        ]),
        { provide: AUTH_CHANNEL, useValue: silentChannel() },
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
      ],
    });
  });

  afterEach(() => {
    const http = TestBed.inject(HttpTestingController);
    http.match('/api/v1/public/branding');
    http.verify();
    document.documentElement.removeAttribute('data-theme');
  });

  async function open(url = '/login') {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, LoginPage);
    harness.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    return { harness, element: harness.routeNativeElement as HTMLElement, http, auth: TestBed.inject(AuthService), router: TestBed.inject(Router) };
  }

  async function fillAndSubmit(element: HTMLElement, harness: RouterTestingHarness, password = 'a long password') {
    typeInto(fieldByLabel(element, 'Username or email'), 'ada');
    typeInto(fieldByLabel(element, 'Password'), password);
    harness.detectChanges();
    buttonByName(element, 'Sign in').click();
    harness.detectChanges();
  }

  it('asks for a username or email and a password, and offers to remember the person', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Sign in');
    expect(fieldByLabel(element, 'Username or email').getAttribute('autocomplete')).toBe('username');
    expect(fieldByLabel(element, 'Password').getAttribute('autocomplete')).toBe('current-password');
    expect(fieldByLabel(element, 'Remember me').type).toBe('checkbox');
    expect(buttonByName(element, 'Sign in')).toBeTruthy();
  });

  it('puts the cursor in the first field', async () => {
    const { element } = await open();
    await vi.waitFor(() => expect(document.activeElement).toBe(fieldByLabel(element, 'Username or email')));
  });

  it('says what is missing, and signs nobody in, when the form is sent empty', async () => {
    const { harness, element, http } = await open();

    buttonByName(element, 'Sign in').click();
    harness.detectChanges();

    expect(textOf(element)).toContain('Username or email is required');
    expect(textOf(element)).toContain('Password is required');
    http.expectNone('/api/v1/auth/login');
  });

  it('signs in with what was typed, and goes to the page the person was heading for', async () => {
    const { harness, element, http, auth, router } = await open('/login?returnUrl=%2Fsettings%2Ftheme');
    fieldByLabel(element, 'Remember me').click();

    await fillAndSubmit(element, harness);
    const request = http.expectOne('/api/v1/auth/login');
    expect(request.request.body).toEqual({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: true });
    request.flush(sessionResponse());

    await vi.waitFor(() => expect(router.url).toBe('/settings/theme'));
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('goes home when there was no page in mind, and ignores a return address that leaves the site', async () => {
    const { harness, element, http, router } = await open('/login?returnUrl=%2F%2Fevil.example');

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(sessionResponse());

    await vi.waitFor(() => expect(router.url).toBe('/'));
  });

  it('tells the person the sign-in did not work, keeps what they typed as a username, and empties the password', async () => {
    const { harness, element, http, router } = await open();

    await fillAndSubmit(element, harness, 'wrong password');
    http.expectOne('/api/v1/auth/login').flush(problem(401, 'auth.invalid_credentials', 'The username or password is incorrect.'), { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(textOf(element)).toContain('The username or password is incorrect.'));
    harness.detectChanges();

    expect(fieldByLabel(element, 'Username or email').value).toBe('ada');
    expect(fieldByLabel(element, 'Password').value).toBe('');
    expect(document.activeElement).toBe(fieldByLabel(element, 'Password'));
    expect(router.url).toBe('/login');
    expect(element.querySelector('[role="alert"]')).not.toBeNull();
  });

  it('says how long to wait when there have been too many attempts', async () => {
    const { harness, element, http } = await open();

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(problem(429, 'rate_limited', 'Too many attempts.'), { status: 429, statusText: 'Too Many Requests', headers: { 'Retry-After': '30' } });

    await vi.waitFor(() => expect(textOf(element)).toContain('Try again in 30 seconds'));
  });

  it('says so, with a reference to quote, when the server is the one that failed', async () => {
    const { harness, element, http } = await open();

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(problem(503, 'service_unavailable', 'The service is unavailable.', { correlationId: 'abc123' }), { status: 503, statusText: 'Unavailable' });

    await vi.waitFor(() => expect(textOf(element)).toContain('Reference: abc123'));
  });

  it('shows why the person is here when their session ended, and lets them dismiss it', async () => {
    const { harness, element, http, auth } = await open();
    const started = auth.signIn({ usernameOrEmail: 'ada', password: 'x', rememberMe: false });
    http.expectOne('/api/v1/auth/login').flush(sessionResponse());
    await started;
    const signingOut = auth.signOut();
    http.expectOne('/api/v1/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await signingOut;
    expect(auth.notice()?.message).toBe('You have been signed out.');
    harness.detectChanges();

    expect(textOf(element)).toContain('You have been signed out.');

    buttonByName(element, 'Dismiss').click();
    harness.detectChanges();

    expect(textOf(element)).not.toContain('You have been signed out.');
  });

  it('switches the theme from the corner of the page, without signing in', async () => {
    const { harness, element } = await open();
    const theme = TestBed.inject(ThemeService);

    buttonByName(element, 'Dark').click();
    harness.detectChanges();

    expect(theme.mode()).toBe('dark');
  });

  it('is named after the application until there is a company', async () => {
    const { element, http } = await open();
    http.expectOne('/api/v1/public/branding').flush({ applicationName: 'Company ERP', companyName: null, logoUrl: null, backgroundUrl: null });

    await vi.waitFor(() => expect(textOf(element)).toContain('Company ERP'));
  });

  it('has nothing an accessibility check can fault, empty, with errors showing, and after a failed sign-in', async () => {
    const { harness, element, http } = await open();
    await expectNoAxeViolations(element);

    buttonByName(element, 'Sign in').click();
    harness.detectChanges();
    await expectNoAxeViolations(element);

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(problem(401, 'auth.invalid_credentials', 'The username or password is incorrect.'), { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(textOf(element)).toContain('incorrect'));
    harness.detectChanges();
    await expectNoAxeViolations(element);
  });
});
