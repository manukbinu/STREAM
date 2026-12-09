import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ModalService } from '@erp/ui';
import { vi } from 'vitest';
import { AuthService } from './auth-service';
import { SessionRouter } from './session-router';
import { Subject } from 'rxjs';
import type { AuthEvent } from './auth-models';

@Component({ template: '' })
class Page {}

describe('SessionRouter', () => {
  const events = new Subject<AuthEvent>();
  const closeAll = vi.fn();

  beforeEach(() => {
    closeAll.mockClear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'login', component: Page },
          { path: 'change-password', component: Page },
          { path: 'administration/companies', component: Page },
          { path: '', component: Page },
        ]),
        { provide: AuthService, useValue: { events } },
        { provide: ModalService, useValue: { closeAll } },
      ],
    });
    TestBed.inject(SessionRouter);
  });

  const url = () => TestBed.inject(Router).url;

  it('takes the person back to what they were doing after signing in again, when the session ended under them', async () => {
    await RouterTestingHarness.create('/administration/companies?view=3');

    events.next({ type: 'signed-out', reason: 'expired' });
    await vi.waitFor(() => expect(url()).toBe('/login?returnUrl=%2Fadministration%2Fcompanies%3Fview%3D3'));

    await vi.waitFor(() => expect(closeAll).toHaveBeenCalledOnce());
  });

  it('does not, when the person chose to leave', async () => {
    await RouterTestingHarness.create('/administration/companies');

    events.next({ type: 'signed-out', reason: 'user' });

    await vi.waitFor(() => expect(url()).toBe('/login'));
  });

  it('asks for the new password when one becomes required, and remembers where the person was', async () => {
    await RouterTestingHarness.create('/administration/companies');

    events.next({ type: 'password-change-required' });

    await vi.waitFor(() => expect(url()).toBe('/change-password?returnUrl=%2Fadministration%2Fcompanies'));
  });

  it('does nothing when somebody signs in', async () => {
    await RouterTestingHarness.create('/administration/companies');

    events.next({ type: 'signed-in', user: { id: 1, username: 'a', displayName: 'A', email: null, mustChangePassword: false } });

    expect(url()).toBe('/administration/companies');
  });
});
