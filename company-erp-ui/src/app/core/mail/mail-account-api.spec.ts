import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { MAIL_SETTINGS_ROUTE, MailAccountApi, type MailAccount } from './mail-account-api';

const URL = '/api/v1/me/mail-account';

const ACCOUNT: MailAccount = {
  mode: 'smtp',
  organizationMode: 'smtp',
  address: 'ada@example.test',
  senderName: 'Ada Lovelace',
  username: null,
  ownServer: false,
  host: null,
  port: 587,
  useTls: true,
  hasPassword: true,
  needsPassword: true,
  needsConfirmation: false,
  isConfirmed: false,
  canSend: true,
  problem: null,
  codeSentAt: null,
  codeExpiresAt: null,
  suggestedAddress: 'ada@example.test',
  suggestedName: 'Ada Lovelace',
  version: 3,
};

describe('MailAccountApi', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const api = () => TestBed.inject(MailAccountApi);

  it('is a screen of Settings, at /settings/mail', () => {
    expect(MAIL_SETTINGS_ROUTE).toBe('/settings/mail');
  });

  it('reads the person\'s own account', () => {
    let held: MailAccount | undefined;
    api().get().subscribe((account) => (held = account));

    const request = http().expectOne(URL);
    expect(request.request.method).toBe('GET');
    request.flush(ACCOUNT);
    expect(held).toEqual(ACCOUNT);
  });

  it('saves what the person gave, with the version it was read at, and answers with the account', () => {
    let held: MailAccount | undefined;
    api()
      .save({ address: 'ada@example.test', senderName: null, username: 'ada', password: 'secret', version: 3, ownServer: false, host: null, port: 587, useTls: true })
      .subscribe((account) => (held = account));

    const request = http().expectOne(URL);
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ address: 'ada@example.test', senderName: null, username: 'ada', password: 'secret', version: 3, ownServer: false, host: null, port: 587, useTls: true });
    request.flush(ACCOUNT);
    expect(held).toEqual(ACCOUNT);
  });

  it('saves for the first time with no version', () => {
    api().save({ address: 'ada@example.test', senderName: null, username: null, password: null, version: null, ownServer: false, host: null, port: 587, useTls: true }).subscribe();

    expect(http().expectOne(URL).request.body).toMatchObject({ version: null });
  });

  it('asks for a code with nothing in the body', () => {
    api().sendCode().subscribe();

    const request = http().expectOne(`${URL}/code`);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toBeNull();
    request.flush(null, { status: 204, statusText: 'No Content' });
  });

  it('confirms with the code, and answers with the account', () => {
    let held: MailAccount | undefined;
    api().confirm('123456').subscribe((account) => (held = account));

    const request = http().expectOne(`${URL}/confirm`);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ code: '123456' });
    request.flush({ ...ACCOUNT, isConfirmed: true });
    expect(held?.isConfirmed).toBe(true);
  });

  it('asks for a test email with nothing in the body', () => {
    api().sendTest().subscribe();

    const request = http().expectOne(`${URL}/test`);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toBeNull();
    request.flush(null, { status: 204, statusText: 'No Content' });
  });
});
