import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PERMISSION_CHECKER } from '@erp/ui';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { MailConfigurationPage } from './mail-configuration';

const URL = '/api/v1/administration/mail-configuration';

const SAVED = {
  isEnabled: true,
  method: 'smtp',
  senderAddress: 'no-reply@example.test',
  senderName: 'Example',
  host: 'smtp.example.test',
  port: 587,
  useTls: true,
  username: 'no-reply@example.test',
  hasPassword: true,
  tenantId: null,
  clientId: null,
  hasClientSecret: false,
  resetSubject: 'Reset your password',
  resetBody: 'Open {link}',
  defaultResetSubject: 'Reset your password',
  defaultResetBody: 'Hello {name}, open {link}',
  version: 3,
};

describe('MailConfigurationPage', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  async function open(canEdit = true) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: PERMISSION_CHECKER, useValue: { can: () => canEdit, canAny: () => canEdit } }],
    });
    const fixture = TestBed.createComponent(MailConfigurationPage);
    const http = TestBed.inject(HttpTestingController);
    http.expectOne(URL).flush(SAVED);
    const element = fixture.nativeElement as HTMLElement;
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(textOf(element)).toContain('Password reset message');
    });
    return { fixture, element, http };
  }

  it('shows what is saved, and never a password', async () => {
    const { element } = await open();

    expect(fieldByLabel(element, 'Server').value).toBe('smtp.example.test');
    expect(fieldByLabel(element, 'Password').value).toBe('');
    expect(textOf(element)).toContain('A password is saved. Leave empty to keep it.');
    expect(fieldByLabel(element, 'Message').value).toBe('Open {link}');
    await expectNoAxeViolations(element);
  });

  it('saves the changed message, sending no password so the saved one is kept', async () => {
    const { fixture, element, http } = await open();

    typeInto(fieldByLabel(element, 'Message'), 'Dear {name}, use {link}');
    fixture.detectChanges();
    buttonByName(element, 'Save').click();

    const sent = http.expectOne({ method: 'PUT', url: URL });
    expect(sent.request.body).toMatchObject({ resetBody: 'Dear {name}, use {link}', password: null, port: 587, version: 3 });
    sent.flush({ ...SAVED, resetBody: 'Dear {name}, use {link}', version: 4 });
  });

  it('sends a test email to the address given', async () => {
    const { fixture, element, http } = await open();

    typeInto(fieldByLabel(element, 'Send to'), 'ada@example.test');
    fixture.detectChanges();
    buttonByName(element, 'Send test email').click();

    const sent = http.expectOne(`${URL}/test`);
    expect(sent.request.body).toEqual({ to: 'ada@example.test' });
    sent.flush(null, { status: 204, statusText: 'No Content' });
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(textOf(element)).toContain('A test email was sent to ada@example.test');
    });
  });

  it('offers nothing to change to somebody who may only look', async () => {
    const { element } = await open(false);

    expect(textOf(element)).toContain('You may not change it.');
    expect(textOf(element)).not.toContain('Send test email');
  });
});
