import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AUTH_CHANNEL, AuthService } from '@erp/core';
import { NotificationService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { problem, sessionResponse, silentChannel } from '../../../../testing/core';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { ChangePasswordPage } from './change-password';

@Component({ template: 'home' })
class Landing {}

describe('ChangePasswordPage', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'change-password', component: ChangePasswordPage },
          { path: 'settings/theme', component: Landing },
          { path: '', component: Landing },
        ]),
        { provide: AUTH_CHANNEL, useValue: silentChannel() },
      ],
    });
  });

  afterEach(() => {
    const http = TestBed.inject(HttpTestingController);
    http.match('/api/v1/public/branding');
    http.verify();
  });

  async function open(options: { forced: boolean; url?: string }) {
    const http = TestBed.inject(HttpTestingController);
    const auth = TestBed.inject(AuthService);
    const signedIn = auth.signIn({ usernameOrEmail: 'ada', password: 'old password', rememberMe: false });
    http.expectOne('/api/v1/auth/login').flush(sessionResponse({ user: { mustChangePassword: options.forced } }));
    await signedIn;

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(options.url ?? '/change-password', ChangePasswordPage);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement, http, auth, router: TestBed.inject(Router) };
  }

  function fill(element: HTMLElement, values: { current?: string; next?: string; confirm?: string }) {
    typeInto(fieldByLabel(element, 'Current password'), values.current ?? 'old password');
    typeInto(fieldByLabel(element, 'New password'), values.next ?? 'a brand new password');
    typeInto(fieldByLabel(element, 'Confirm new password'), values.confirm ?? values.next ?? 'a brand new password');
  }

  it('says why the person has to be here when an administrator asked for it, and offers sign out rather than cancel', async () => {
    const { element } = await open({ forced: true });

    expect(textOf(element)).toContain('Choose a new password');
    expect(buttonByName(element, 'Sign out instead')).toBeTruthy();
    expect(() => buttonByName(element, 'Cancel')).toThrow();
  });

  it('is a plain change, with a way back, when the person came by choice', async () => {
    const { element } = await open({ forced: false });

    expect(headingText(element)).toBe('Change password');
    expect(buttonByName(element, 'Cancel')).toBeTruthy();
  });

  it('asks for all three fields before it asks the server anything', async () => {
    const { harness, element, http } = await open({ forced: true });

    buttonByName(element, 'Change password').click();
    harness.detectChanges();

    expect(textOf(element)).toContain('Current password is required');
    expect(textOf(element)).toContain('New password is required');
    http.expectNone('/api/v1/auth/change-password');
  });

  it('notices a confirmation that is not the same, and again when the new password is edited afterwards', async () => {
    const { harness, element } = await open({ forced: true });

    fill(element, { next: 'one password', confirm: 'another one' });
    fieldByLabel(element, 'Confirm new password').dispatchEvent(new Event('blur'));
    harness.detectChanges();
    expect(textOf(element)).toContain('do not match');

    typeInto(fieldByLabel(element, 'New password'), 'another one');
    harness.detectChanges();
    expect(textOf(element)).not.toContain('do not match');
  });

  it('changes the password, says so, and goes where the person was going', async () => {
    const { harness, element, http, auth, router } = await open({ forced: true, url: '/change-password?returnUrl=%2Fsettings%2Ftheme' });
    const notifications = TestBed.inject(NotificationService);

    fill(element, {});
    buttonByName(element, 'Change password').click();
    harness.detectChanges();
    const request = http.expectOne('/api/v1/auth/change-password');
    expect(request.request.body).toEqual({ currentPassword: 'old password', newPassword: 'a brand new password' });
    request.flush(null, { status: 204, statusText: 'No Content' });

    await vi.waitFor(() => expect(router.url).toBe('/settings/theme'));
    expect(auth.mustChangePassword()).toBe(false);
    expect(notifications.toasts().map((toast) => toast.message)).toEqual(['Your password was changed.']);
  });

  it('puts what the server said beside the field it is about', async () => {
    const { harness, element, http } = await open({ forced: true });

    fill(element, { next: 'short' });
    buttonByName(element, 'Change password').click();
    harness.detectChanges();
    http
      .expectOne('/api/v1/auth/change-password')
      .flush(problem(400, 'auth.password_unacceptable', 'The new password is not acceptable.', { errors: { newPassword: ['Use at least 10 characters.'] } }), {
        status: 400,
        statusText: 'Bad Request',
      });

    await vi.waitFor(() => expect(textOf(element)).toContain('Use at least 10 characters.'));
    harness.detectChanges();
    expect(fieldByLabel(element, 'New password').getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement).toBe(fieldByLabel(element, 'New password'));
  });

  it('says it above the form when no field can take it', async () => {
    const { harness, element, http } = await open({ forced: true });

    fill(element, {});
    buttonByName(element, 'Change password').click();
    harness.detectChanges();
    http.expectOne('/api/v1/auth/change-password').flush(problem(429, 'rate_limited', 'Too many attempts. Wait a moment and try again.'), { status: 429, statusText: 'Too Many Requests' });

    await vi.waitFor(() => expect(element.querySelector('[role="alert"]')?.textContent).toContain('Too many attempts'));
  });

  it('lets someone who was made to come here sign out instead', async () => {
    const { element, http, auth } = await open({ forced: true });

    buttonByName(element, 'Sign out instead').click();
    http.expectOne('/api/v1/auth/logout').flush(null, { status: 204, statusText: 'No Content' });

    await vi.waitFor(() => expect(auth.isAuthenticated()).toBe(false));
  });

  describe('on the organization\'s page', () => {
    const CHOSEN = {
      applicationName: 'Company ERP',
      companyName: 'Northwind Traders',
      loginPage: {
        headline: 'Welcome to Northwind',
        message: 'Authorised staff only.',
        accentColor: '#0d9488',
        backgroundColor: '#0f2a22',
        logoUrl: '/api/v1/public/media/7',
        backgroundUrl: '/api/v1/public/media/8',
      },
    };

    async function openBranded() {
      const opened = await open({ forced: true });
      opened.http.expectOne('/api/v1/public/branding').flush(CHOSEN);
      await vi.waitFor(() => {
        opened.harness.detectChanges();
        expect(opened.element.querySelector('.brand .logo')).not.toBeNull();
      });
      return opened;
    }

    it('is drawn on the same page as signing in: the picture, the colour and the logo, with no company named', async () => {
      const { element } = await openBranded();

      expect((element.querySelector('img.backdrop') as HTMLImageElement).getAttribute('src')).toBe('/api/v1/public/media/8');
      expect((element.querySelector('.brand .logo img') as HTMLImageElement).getAttribute('src')).toBe('/api/v1/public/media/7');
      expect((element.querySelector('erp-auth-frame main') as HTMLElement).hasAttribute('data-custom')).toBe(true);
      expect(element.querySelector('.brand .mark')).toBeNull();
      expect(textOf(element)).not.toContain('Northwind Traders');
    });

    it('keeps its own words, which are about this page and not about signing in', async () => {
      const { element } = await openBranded();

      expect(headingText(element)).toBe('Choose a new password');
      expect(textOf(element)).not.toContain('Welcome to Northwind');
      expect(textOf(element)).not.toContain('Authorised staff only.');
    });

    it('has nothing an accessibility check can fault, with a colour and a picture behind the card', async () => {
      const { element } = await openBranded();
      await expectNoAxeViolations(element);
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    const { harness, element } = await open({ forced: true });
    await expectNoAxeViolations(element);

    buttonByName(element, 'Change password').click();
    harness.detectChanges();
    await expectNoAxeViolations(element);
  });
});
