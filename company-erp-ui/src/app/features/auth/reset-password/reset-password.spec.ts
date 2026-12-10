import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AUTH_CHANNEL } from '@erp/core';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { problem, silentChannel } from '../../../../testing/core';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { ResetPasswordPage } from './reset-password';

@Component({ template: 'elsewhere' })
class Landing {}

describe('ResetPasswordPage', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'reset-password', component: ResetPasswordPage },
          { path: 'forgot-password', component: Landing },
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
    await harness.navigateByUrl(url, ResetPasswordPage);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement, http: TestBed.inject(HttpTestingController), router: TestBed.inject(Router) };
  }

  function fill(element: HTMLElement, password: string, confirmation = password) {
    typeInto(fieldByLabel(element, 'New password'), password);
    typeInto(fieldByLabel(element, 'Confirm new password'), confirmation);
    buttonByName(element, 'Change password').click();
  }

  it('sends the token of the link with the new password, then goes to sign in', async () => {
    const { element, http, router } = await open('/reset-password#token=abc123');
    await expectNoAxeViolations(element);

    fill(element, 'a brand new password');

    const sent = http.expectOne('/api/v1/auth/reset-password');
    expect(sent.request.body).toEqual({ token: 'abc123', newPassword: 'a brand new password' });
    sent.flush(null, { status: 204, statusText: 'No Content' });

    await vi.waitFor(() => expect(router.url).toBe('/login'));
  });

  it('does not send two passwords that differ', async () => {
    const { harness, element, http } = await open('/reset-password#token=abc123');

    fill(element, 'a brand new password', 'something else entirely');
    harness.detectChanges();

    http.expectNone('/api/v1/auth/reset-password');
  });

  it('offers a new link when there is no token', async () => {
    const { element, router } = await open('/reset-password');

    expect(textOf(element)).toContain('This reset link has expired or has already been used.');
    buttonByName(element, 'Send me a new link').click();

    await vi.waitFor(() => expect(router.url).toBe('/forgot-password'));
  });

  it('offers a new link when the server says this one no longer works', async () => {
    const { harness, element, http } = await open('/reset-password#token=spent');

    fill(element, 'a brand new password');
    http
      .expectOne('/api/v1/auth/reset-password')
      .flush(problem(400, 'auth.reset_link_invalid', 'This reset link has expired.'), { status: 400, statusText: 'Bad Request' });

    await vi.waitFor(() => {
      harness.detectChanges();
      expect(textOf(element)).toContain('This reset link has expired or has already been used.');
    });
  });
});
