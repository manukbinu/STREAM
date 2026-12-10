import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AUTH_CHANNEL } from '@erp/core';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { silentChannel } from '../../../../testing/core';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { ForgotPasswordPage } from './forgot-password';

@Component({ template: 'elsewhere' })
class Landing {}

describe('ForgotPasswordPage', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'forgot-password', component: ForgotPasswordPage },
          { path: 'login', component: Landing },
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

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, ForgotPasswordPage);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement, http: TestBed.inject(HttpTestingController), router: TestBed.inject(Router) };
  }

  it('sends the name or address, and says the same thing whoever it belongs to', async () => {
    const { harness, element, http } = await open('/forgot-password');
    expect(headingText(element)).toBe('Forgot your password?');
    await expectNoAxeViolations(element);

    typeInto(fieldByLabel(element, 'Username or email'), 'ada@example.test');
    buttonByName(element, 'Send reset link').click();

    const sent = http.expectOne('/api/v1/auth/forgot-password');
    expect(sent.request.body).toEqual({ usernameOrEmail: 'ada@example.test' });
    sent.flush(null, { status: 204, statusText: 'No Content' });

    await vi.waitFor(() => {
      harness.detectChanges();
      expect(textOf(element)).toContain('If an account matches, a reset link is on its way');
    });
  });

  it('asks for something before sending anything', async () => {
    const { harness, element, http } = await open('/forgot-password');

    buttonByName(element, 'Send reset link').click();
    harness.detectChanges();

    http.expectNone('/api/v1/auth/forgot-password');
  });

  it('goes back to the sign-in page', async () => {
    const { element, router } = await open('/forgot-password');

    buttonByName(element, 'Back to sign in').click();

    await vi.waitFor(() => expect(router.url).toBe('/login'));
  });
});
