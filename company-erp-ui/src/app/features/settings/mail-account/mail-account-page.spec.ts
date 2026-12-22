import { TestBed } from '@angular/core/testing';
import { ApiError, MailAccountApi, mailFailureText, type MailAccount } from '@erp/core';
import { NotificationService } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { MailAccountPage } from './mail-account-page';

const ADDRESS = 'ada@example.test';

const account = (overrides: Partial<MailAccount> = {}): MailAccount => ({
  mode: 'smtp',
  organizationMode: 'smtp',
  address: ADDRESS,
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
  suggestedAddress: ADDRESS,
  suggestedName: 'Ada Lovelace',
  version: 3,
  ...overrides,
});

/** Nothing saved yet, on a system that sends through a mail server. */
const FRESH = account({ address: null, senderName: null, hasPassword: false, canSend: false, problem: 'You have not set up your own mail yet. Open Settings, Mail and enter your address.', version: null });

const unconfirmed = (overrides: Partial<MailAccount> = {}): MailAccount =>
  account({ mode: 'microsoft365', organizationMode: 'microsoft365', needsPassword: false, needsConfirmation: true, isConfirmed: false, hasPassword: false, canSend: false, problem: 'Your mail address has not been confirmed yet.', ...overrides });

const refusal = (status: number, code: string, message = 'The server says so.', fieldErrors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, fieldErrors));

describe('MailAccountPage', () => {
  const get = vi.fn<MailAccountApi['get']>();
  const save = vi.fn<MailAccountApi['save']>();
  const sendCode = vi.fn<MailAccountApi['sendCode']>();
  const confirm = vi.fn<MailAccountApi['confirm']>();
  const sendTest = vi.fn<MailAccountApi['sendTest']>();

  beforeEach(() => {
    get.mockReset().mockReturnValue(of(account()));
    save.mockReset().mockImplementation((input) => of(account({ address: input.address, version: (input.version ?? 0) + 1 })));
    sendCode.mockReset().mockReturnValue(of(undefined));
    confirm.mockReset().mockImplementation(() => of(account({ isConfirmed: true, canSend: true, problem: null })));
    sendTest.mockReset().mockReturnValue(of(undefined));
    TestBed.configureTestingModule({ providers: [{ provide: MailAccountApi, useValue: { get, save, sendCode, confirm, sendTest } }] });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function open(loaded: MailAccount = account()) {
    get.mockReturnValue(of(loaded));
    const fixture = TestBed.createComponent(MailAccountPage);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element, page: fixture.componentInstance };
  }

  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  /** What always stands first on the page: enquiries go out from the company's mailbox and not from here (docs/adr/0066). */
  const STANDING_NOTE = 'Enquiries to suppliers do not use this account';
  const alertElements = (element: HTMLElement) => [...element.querySelectorAll('erp-alert')].filter((alert) => !textOf(alert).startsWith(STANDING_NOTE));
  /** What the page says about this account: its status first. */
  const alerts = (element: HTMLElement) => alertElements(element).map((alert) => textOf(alert));
  /** The tone of the status at the top of the page. */
  const tone = (element: HTMLElement) => alertElements(element)[0]?.querySelector('.alert')?.getAttribute('data-tone');
  const press = async (element: HTMLElement, name: string) => {
    buttonByName(element, name).click();
    await settle();
  };
  const type = async (element: HTMLElement, label: string, value: string) => {
    typeInto(fieldByLabel(element, label), value);
    await settle();
  };

  afterEach(() => {
    document.body.innerHTML = '';
  });

  describe('the page', () => {
    it('is the page of the person\'s own mail configuration, which says that mail in their name goes out from their own address, and that enquiries do not', async () => {
      const { element } = await open();

      expect(headingText(element)).toBe('Mail configuration');
      expect(textOf(element)).toContain('every person has their own');
      expect(textOf(element)).toContain('Sending');
      expect(textOf(element)).toContain('Mail in your name goes out from your own address');
      // Nobody has to set this up for what suppliers are sent.
      expect(textOf(element)).toContain(STANDING_NOTE);
      expect(textOf(element)).toContain('Enquiries and revisions go out from the company\'s mailbox');
    });

    it('says it is loading, and says why it could not load, with a way to try again', async () => {
      get.mockReturnValue(throwError(() => new ApiError(500, 'server_error', 'Something went wrong on our side.')));
      const fixture = TestBed.createComponent(MailAccountPage);
      document.body.append(fixture.nativeElement);
      fixture.detectChanges();
      await settle();
      const element = fixture.nativeElement as HTMLElement;

      expect(textOf(element)).toContain('Your mail settings could not be loaded');
      expect(textOf(element)).toContain('Something went wrong on our side.');

      get.mockReturnValue(of(account()));
      await press(element, 'Try again');
      expect(textOf(element)).toContain('Email address');
    });

    it('shows what is saved in the fields', async () => {
      const { element } = await open(account({ senderName: 'Ada L.' }));

      expect(fieldByLabel(element, 'Email address').value).toBe(ADDRESS);
      expect(fieldByLabel(element, 'Sender name').value).toBe('Ada L.');
    });
  });

  describe('the status', () => {
    it('says that mail can be sent as the person', async () => {
      const { element } = await open();

      expect(alerts(element)[0]).toContain('Mail can be sent as you.');
      expect(tone(element)).toBe('success');
    });

    it('says what stops mail, in the server\'s words to act on, when it cannot be sent', async () => {
      const { element } = await open(account({ canSend: false, problem: 'Enter the password of your mailbox in Settings, Mail.', hasPassword: false }));

      expect(alerts(element)[0]).toContain('Enter the password of your mailbox in Settings, Mail.');
      expect(tone(element)).toBe('warning');
      expect(element.querySelector('erp-alert [role="alert"]')).not.toBeNull();
    });

    it('says that the administrator has not set up sending, when nothing is set up', async () => {
      const { element } = await open(account({ mode: 'none', organizationMode: 'none', needsPassword: false, canSend: false, problem: 'The system has no mail service set up.' }));

      expect(alerts(element)[0]).toContain('Your administrator has not set up email sending yet.');
      expect(alerts(element)[0]).not.toContain('The system has no mail service set up.');
      expect(tone(element)).toBe('info');
    });

    it('says that a test machine keeps its mail in a folder', async () => {
      const { element } = await open(account({ mode: 'pickup', organizationMode: 'pickup', needsPassword: false }));

      expect(alerts(element)[0]).toContain('Mail can be sent as you.');
      expect(alerts(element)[0]).toContain('keeps what it would send in a folder');
    });
  });

  describe('the fields', () => {
    it('starts from the address the person signs in with when nothing is saved, and lets them save it as it is', async () => {
      const { element, page } = await open(FRESH);

      expect(fieldByLabel(element, 'Email address').value).toBe(ADDRESS);
      expect(page.hasUnsavedChanges()).toBe(false);
      expect(buttonByName(element, 'Save').disabled).toBe(false);
      expect(textOf(element)).toContain('Nothing is saved yet.');

      await press(element, 'Save');

      expect(save).toHaveBeenCalledWith({ address: ADDRESS, senderName: null, username: null, password: null, version: null, ownServer: false, host: null, port: 587, useTls: true });
    });

    it('says the name the sender gets when none is given', async () => {
      const { element } = await open(account({ senderName: null }));

      expect(fieldByLabel(element, 'Sender name').placeholder).toBe('Ada Lovelace');
      expect(textOf(element)).toContain('Leave it empty to use Ada Lovelace.');
    });

    it('asks for the mailbox user name and the password where the system sends through a mail server', async () => {
      const { element } = await open();

      expect(textOf(element)).toContain('Mailbox user name');
      expect(textOf(element)).toContain('Leave empty if it is the same as your address.');
      expect(fieldByLabel(element, 'Password').type).toBe('password');
      expect(fieldByLabel(element, 'Password').autocomplete).toBe('new-password');
    });

    it('says a password is saved, and never shows it', async () => {
      const { element } = await open(account({ hasPassword: true }));

      expect(textOf(element)).toContain('A password is saved. Leave this empty to keep it.');
      expect(fieldByLabel(element, 'Password').value).toBe('');
    });

    it('says how a password is asked for when none is saved', async () => {
      const { element } = await open(account({ hasPassword: false, canSend: false, problem: 'Enter the password of your mailbox in Settings, Mail.' }));

      expect(textOf(element)).toContain('The password of your mailbox.');
      expect(textOf(element)).not.toContain('A password is saved.');
    });

    it.each([
      ['microsoft365', unconfirmed()],
      ['pickup', account({ mode: 'pickup', organizationMode: 'pickup', needsPassword: false })],
      ['none', account({ mode: 'none', organizationMode: 'none', needsPassword: false, canSend: false })],
    ])('does not ask for a user name or a password where the system sends by %s', async (_mode, loaded) => {
      const { element } = await open(loaded);

      expect(textOf(element)).not.toContain('Mailbox user name');
      expect([...element.querySelectorAll('label')].some((label) => textOf(label).startsWith('Password'))).toBe(false);
    });
  });

  describe('a mail server of their own', () => {
    const own = (overrides: Partial<MailAccount> = {}) =>
      account({ mode: 'own', ownServer: true, host: 'smtp.example.test', port: 587, useTls: true, username: 'ada@example.test', hasPassword: true, ...overrides });

    /** Chooses a way to send, as a person does: by its name. */
    const chooseWay = async (element: HTMLElement, name: string) => {
      const radio = [...element.querySelectorAll('label.choice')].find((choice) => textOf(choice).startsWith(name))?.querySelector<HTMLInputElement>('input');
      expect(radio, name).toBeTruthy();
      radio?.click();
      await settle();
    };
    const hasField = (element: HTMLElement, label: string) => [...element.querySelectorAll('label')].some((each) => textOf(each).startsWith(label));

    it('offers the company\'s way, described as the company sends, and a mail server of their own', async () => {
      const { element } = await open(account({ mode: 'microsoft365', organizationMode: 'microsoft365', needsPassword: false }));

      const text = textOf(element);
      expect(text).toContain('Send with');
      expect(text).toContain("The company's mail");
      expect(text).toContain("The company's Microsoft 365. You prove that the address is yours with a code that is emailed to it.");
      expect(text).toContain('My own mail server');
      expect(text).toContain('It needs nothing from an administrator.');
    });

    it.each([
      ['smtp', "The company's mail server. You give the user name and password of your mailbox there."],
      ['pickup', 'This is a test machine: mail is kept in a folder, and not sent.'],
      ['none', 'Not set up yet. An administrator can set it up in Administration, Mail Configuration.'],
    ] as const)('says what the company\'s way is where the company sends by %s', async (mode, words) => {
      const { element } = await open(account({ mode, organizationMode: mode, needsPassword: mode === 'smtp' }));

      expect(textOf(element)).toContain(words);
    });

    it('asks for the mailbox of the company\'s mail server by the company\'s way, and for a server of their own only when they choose one', async () => {
      const { element } = await open();
      expect(textOf(element)).toContain('Your mailbox');
      expect(hasField(element, 'Server')).toBe(false);

      await chooseWay(element, 'My own mail server');

      expect(textOf(element)).not.toContain('Your mailbox');
      expect(textOf(element)).toContain('Mail server');
      for (const label of ['Server', 'Port', 'User name', 'Password', 'Use a secure connection (TLS)']) {
        expect(hasField(element, label), label).toBe(true);
      }
      expect(fieldByLabel(element, 'Port').value).toBe('587');
      expect(fieldByLabel(element, 'Server').getAttribute('aria-describedby')).toBeTruthy();
    });

    it('is a change they have not saved yet, and goes back with Discard changes', async () => {
      const { element, page } = await open();

      await chooseWay(element, 'My own mail server');
      expect(page.hasUnsavedChanges()).toBe(true);
      expect(textOf(element)).toContain('You have changes that are not saved yet.');

      await press(element, 'Discard changes');

      expect(page.hasUnsavedChanges()).toBe(false);
      expect(textOf(element)).toContain('Your mailbox');
    });

    it('sends nothing while the server or the port of their own is missing or is not a port, and says so beside the field', async () => {
      const { element } = await open();
      await chooseWay(element, 'My own mail server');
      await type(element, 'Port', 'mail');

      await press(element, 'Save');

      expect(save).not.toHaveBeenCalled();
      expect(fieldByLabel(element, 'Server').getAttribute('aria-invalid')).toBe('true');
      expect(fieldByLabel(element, 'Port').getAttribute('aria-invalid')).toBe('true');
      expect(textOf(element)).toContain('The port is a number from 1 to 65535.');
    });

    it('asks nothing about a server of their own while they use the company\'s way', async () => {
      const { element } = await open(own());
      await chooseWay(element, "The company's mail");
      await type(element, 'Mailbox user name', '');

      await press(element, 'Save');

      expect(save).toHaveBeenCalledOnce();
    });

    it('sends the server of their own with what was typed, and the connection secure', async () => {
      const { element } = await open();
      await chooseWay(element, 'My own mail server');
      await type(element, 'Server', ' SMTP.Gmail.com ');
      await type(element, 'Port', '2525');
      await type(element, 'User name', 'ada.l');
      await type(element, 'Password', 'an app password');

      await press(element, 'Save');

      expect(save).toHaveBeenCalledWith({
        address: ADDRESS,
        senderName: 'Ada Lovelace',
        username: 'ada.l',
        password: 'an app password',
        version: 3,
        ownServer: true,
        host: 'SMTP.Gmail.com',
        port: 2525,
        useTls: true,
      });
    });

    it('shows what the server holds for a person who has a server of their own, and never the password', async () => {
      const { element } = await open(own());

      expect(fieldByLabel(element, 'Server').value).toBe('smtp.example.test');
      expect(fieldByLabel(element, 'Port').value).toBe('587');
      expect(fieldByLabel(element, 'User name').value).toBe('ada@example.test');
      expect(fieldByLabel(element, 'Password').value).toBe('');
      expect(textOf(element)).toContain('A password is saved. Leave this empty to keep it, as long as the server, the port and the user name stay the same.');
      expect(textOf(element)).toContain('Mail can be sent as you, through your own mail server.');
      expect(textOf(element)).not.toContain('Your mailbox');
    });

    it('says how a password is asked for when none is saved for the server of their own', async () => {
      const { element } = await open(own({ hasPassword: false, canSend: false, problem: 'Enter the password of your mailbox in Settings, Mail.' }));

      expect(textOf(element)).toContain('The password of your mailbox there. For Gmail, an app password.');
      expect(textOf(element)).not.toContain('A password is saved.');
    });

    it('keeps what was named while they use the company\'s way again, and says that they do not use it', async () => {
      const { element } = await open(own());

      await chooseWay(element, "The company's mail");
      await press(element, 'Save');

      expect(save).toHaveBeenCalledWith(expect.objectContaining({ ownServer: false, host: 'smtp.example.test', port: 587, useTls: true }));
    });

    it('says beside each field what the server refused about the server of their own', async () => {
      save.mockReturnValue(
        refusal(400, 'validation_failed', 'Nothing was saved.', {
          host: ['That is not a mail server on the public internet, so it cannot be used.'],
          port: ['Mail servers take mail from a person on port 25, 587, 2525. Use one of them.'],
          useTls: ['A mail server of your own must use a secure connection.'],
          password: ['Enter the password of your mailbox.'],
        }),
      );
      const { element } = await open(own());
      await type(element, 'Server', 'localhost');

      await press(element, 'Save');

      for (const words of [
        'not a mail server on the public internet',
        'Mail servers take mail from a person on port 25, 587, 2525.',
        'must use a secure connection',
        'Enter the password of your mailbox.',
      ]) {
        expect(textOf(element), words).toContain(words);
      }
      expect(toasts()).toEqual([]);
    });

    it('has no accessibility violations with a server of their own shown', async () => {
      const { element } = await open(own());

      await expectNoAxeViolations(element);
    });
  });

  describe('saving', () => {
    it('sends what was typed, with the version it was read at, and keeps the saved password when none is typed', async () => {
      const { element } = await open(account({ username: 'ada' }));

      await type(element, 'Email address', ' ada.l@example.test ');
      await type(element, 'Sender name', 'Ada L.');
      await type(element, 'Mailbox user name', '');
      await press(element, 'Save');

      expect(save).toHaveBeenCalledWith({ address: 'ada.l@example.test', senderName: 'Ada L.', username: null, password: null, version: 3, ownServer: false, host: null, port: 587, useTls: true });
    });

    it('sends a new password when one is typed', async () => {
      const { element } = await open();

      await type(element, 'Password', 'correct horse');
      await press(element, 'Save');

      expect(save).toHaveBeenCalledWith(expect.objectContaining({ password: 'correct horse', version: 3 }));
    });

    it('says it was saved, shows what the server holds, and forgets the password that was typed', async () => {
      const { element, page } = await open();
      await type(element, 'Password', 'correct horse');

      await press(element, 'Save');

      expect(toasts()).toEqual(['Your mail settings are saved.']);
      expect(fieldByLabel(element, 'Password').value).toBe('');
      expect(page.hasUnsavedChanges()).toBe(false);
      expect(textOf(element)).toContain('Everything you see here is saved.');
    });

    it('uses the version of the last save for the next', async () => {
      const { element } = await open();

      await type(element, 'Sender name', 'A');
      await press(element, 'Save');
      await type(element, 'Sender name', 'AB');
      await press(element, 'Save');

      expect(save.mock.calls.map(([input]) => input.version)).toEqual([3, 4]);
    });

    it('has nothing to save until something changes, once something is saved', async () => {
      const { element } = await open();

      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(buttonByName(element, 'Discard changes').disabled).toBe(true);

      await type(element, 'Sender name', 'Someone');

      expect(buttonByName(element, 'Save').disabled).toBe(false);
      expect(buttonByName(element, 'Discard changes').disabled).toBe(false);
      expect(textOf(element)).toContain('You have changes that are not saved yet.');
    });

    it('says what is wrong beside the address, and sends nothing, when it is left empty or is not one', async () => {
      const { element } = await open();

      await type(element, 'Email address', '');
      await press(element, 'Save');
      expect(textOf(element)).toContain('Email address is required.');

      await type(element, 'Email address', 'not an address');
      await press(element, 'Save');
      expect(textOf(element)).toContain('Enter a valid email address.');
      expect(save).not.toHaveBeenCalled();
    });

    it('goes back to what is saved when the changes are discarded', async () => {
      const { element, page } = await open();
      await type(element, 'Sender name', 'Someone else');
      expect(page.hasUnsavedChanges()).toBe(true);

      await press(element, 'Discard changes');

      expect(fieldByLabel(element, 'Sender name').value).toBe('Ada Lovelace');
      expect(page.hasUnsavedChanges()).toBe(false);
    });

    it('places what the server says beside its field, and the rest in an alert', async () => {
      save.mockReturnValue(refusal(400, 'validation', 'Check the form.', { Address: ['Enter an email address, such as name@company.com.'], Unknown: ['Something else is wrong.'] }));
      const { element } = await open();
      await type(element, 'Sender name', 'X');

      await press(element, 'Save');

      expect(textOf(element)).toContain('Enter an email address, such as name@company.com.');
      expect(alerts(element).join(' ')).toContain('Something else is wrong.');
    });

    it('says why in words when the server refuses for another reason, and keeps what was typed', async () => {
      save.mockReturnValue(refusal(500, 'server_error', 'Something went wrong on our side.'));
      const { element, page } = await open();
      await type(element, 'Sender name', 'X');

      await press(element, 'Save');

      expect(alerts(element).join(' ')).toContain('Your mail settings were not saved');
      expect(alerts(element).join(' ')).toContain('Something went wrong on our side.');
      expect(fieldByLabel(element, 'Sender name').value).toBe('X');
      expect(page.hasUnsavedChanges()).toBe(true);
    });

    it('shows what is saved now, and says so, when it was changed in another window', async () => {
      save.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed by someone else.'));
      const { element } = await open();
      await type(element, 'Sender name', 'X');
      get.mockReturnValue(of(account({ senderName: 'Saved elsewhere', version: 8 })));

      await press(element, 'Save');

      expect(fieldByLabel(element, 'Sender name').value).toBe('Saved elsewhere');
      expect(alerts(element).join(' ')).toContain('Your mail settings were changed in another window.');
      await type(element, 'Sender name', 'Y');
      await press(element, 'Save');
      expect(save).toHaveBeenLastCalledWith(expect.objectContaining({ version: 8 }));
    });
  });

  describe('confirming the address', () => {
    it('asks for it where the address has to be proved and has not been', async () => {
      const { element } = await open(unconfirmed());

      expect(textOf(element)).toContain('Confirm your address');
      expect(textOf(element)).toContain(`A code of 6 digits will be emailed to ${ADDRESS}.`);
      expect(buttonByName(element, 'Send me a code').disabled).toBe(false);
    });

    it.each([
      ['it is confirmed already', unconfirmed({ isConfirmed: true, canSend: true, problem: null })],
      ['no address is saved', unconfirmed({ address: null, version: null })],
      ['the system does not ask for a proof', account()],
    ])('does not ask for it when %s', async (_why, loaded) => {
      const { element } = await open(loaded);

      expect(textOf(element)).not.toContain('Confirm your address');
    });

    it('asks for a code, tells the person it was sent, and makes them wait a minute before another', async () => {
      vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
      vi.setSystemTime(new Date('2026-12-13T08:00:10+00:00'));
      const { element } = await open(unconfirmed());
      get.mockReturnValue(of(unconfirmed({ codeSentAt: '2026-12-13T08:00:10+00:00', codeExpiresAt: '2026-12-13T08:15:10+00:00', version: 4 })));

      await press(element, 'Send me a code');

      expect(sendCode).toHaveBeenCalledTimes(1);
      expect(toasts()).toEqual([`A code was sent to ${ADDRESS}.`]);
      expect(buttonByName(element, 'Send me a code').disabled).toBe(true);
      expect(textOf(element)).toContain('You can ask for another code in 60 seconds.');
      expect(textOf(element)).toContain(`A code was sent to ${ADDRESS} at`);
      expect(textOf(element)).toContain('It works until');

      vi.advanceTimersByTime(18_000);
      await settle();
      expect(textOf(element)).toContain('You can ask for another code in 42 seconds.');

      vi.advanceTimersByTime(42_000);
      await settle();
      expect(buttonByName(element, 'Send me a code').disabled).toBe(false);
      expect(textOf(element)).not.toContain('You can ask for another code');
    });

    it('says "1 second" in the singular', async () => {
      vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
      vi.setSystemTime(new Date('2026-12-13T08:00:59+00:00'));
      const { element } = await open(unconfirmed({ codeSentAt: '2026-12-13T08:00:00+00:00', codeExpiresAt: '2026-12-13T08:15:00+00:00' }));

      expect(textOf(element)).toContain('You can ask for another code in 1 second.');
    });

    it('uses the version the code left the account at, so that the next save is not out of date', async () => {
      const { element } = await open(unconfirmed());
      get.mockReturnValue(of(unconfirmed({ codeSentAt: '2020-01-01T00:00:00+00:00', codeExpiresAt: '2020-01-01T00:15:00+00:00', version: 4 })));
      await press(element, 'Send me a code');

      await type(element, 'Sender name', 'Z');
      await press(element, 'Save');

      expect(save).toHaveBeenCalledWith(expect.objectContaining({ version: 4 }));
    });

    it('will not ask for a code for an address that is not saved yet, and says so', async () => {
      const { element } = await open(unconfirmed());

      await type(element, 'Email address', 'other@example.test');

      expect(buttonByName(element, 'Send me a code').disabled).toBe(true);
      expect(buttonByName(element, 'Confirm').disabled).toBe(true);
      expect(textOf(element)).toContain('Save your new address first');
    });

    it('says why in words, and looks again at the account, when the server says a code was sent a moment ago', async () => {
      sendCode.mockReturnValue(refusal(422, 'mail.code_too_soon', 'A code was sent a moment ago. Wait a minute before asking for another.'));
      const { element } = await open(unconfirmed());
      get.mockClear();

      await press(element, 'Send me a code');

      expect(alerts(element).join(' ')).toContain('A code was sent a moment ago. Wait a minute before asking for another.');
      expect(get).toHaveBeenCalledTimes(1);
    });

    it('confirms with the digits that were typed, says so, and the card goes away', async () => {
      const { element } = await open(unconfirmed({ codeSentAt: '2020-01-01T00:00:00+00:00', codeExpiresAt: '2099-01-01T00:00:00+00:00' }));
      await type(element, 'Code', ' 123456 ');

      await press(element, 'Confirm');

      expect(confirm).toHaveBeenCalledWith('123456');
      expect(toasts()).toEqual(['Your address is confirmed.']);
      expect(textOf(element)).not.toContain('Confirm your address');
      expect(alerts(element)[0]).toContain('Mail can be sent as you.');
    });

    it('says the code is six digits, and sends nothing, when it is not', async () => {
      const { element } = await open(unconfirmed());
      await type(element, 'Code', '12345');

      await press(element, 'Confirm');

      expect(confirm).not.toHaveBeenCalled();
      expect(textOf(element)).toContain('The code is 6 digits.');
    });

    it.each([
      ['mail.code_wrong', 'That code is not right. Check it and try again.'],
      ['mail.code_expired', 'That code has run out. Ask for a new one.'],
      ['mail.code_missing', 'No code has been sent to you. Ask for one first.'],
      ['mail.code_tries', 'Too many wrong codes. Ask for a new one.'],
    ])('says %s beside the code', async (code, words) => {
      confirm.mockReturnValue(refusal(422, code, 'The server says so.'));
      const { element } = await open(unconfirmed());
      await type(element, 'Code', '123456');

      await press(element, 'Confirm');

      const field = element.querySelector('form.confirm erp-text-input') as HTMLElement;
      expect(textOf(field)).toContain(words);
      expect(textOf(element)).not.toContain('The server says so.');
    });

    it.each([
      ['mail.already_confirmed', 'Your address is already confirmed.'],
      ['mail.confirmation_not_needed', 'Your mail does not need to be confirmed.'],
    ])('says %s in an alert, and looks at the account again, which shows it is done', async (code, words) => {
      confirm.mockReturnValue(refusal(422, code, 'The server says so.'));
      const { element } = await open(unconfirmed());
      await type(element, 'Code', '123456');
      get.mockClear();
      get.mockReturnValue(of(unconfirmed({ isConfirmed: true, canSend: true, problem: null })));

      await press(element, 'Confirm');

      expect(get).toHaveBeenCalledTimes(1);
      // The account is as it is now: nothing is left to confirm, so the card with the words is gone, and the status is the good news.
      expect(textOf(element)).not.toContain('Confirm your address');
      expect(alerts(element)[0]).toContain('Mail can be sent as you.');
      expect(words).toBe(mailFailureText(new ApiError(422, code, 'x')));
    });
  });

  describe('the test email', () => {
    it('is offered where mail can be sent, and sends from the saved account to the person\'s own address', async () => {
      const { element } = await open();

      expect(textOf(element)).toContain('Send a test email');
      await press(element, 'Send a test email');

      expect(sendTest).toHaveBeenCalledTimes(1);
      expect(alerts(element).join(' ')).toContain(`A test email was sent to ${ADDRESS}.`);
    });

    it('is not offered where mail cannot be sent', async () => {
      const { element } = await open(account({ canSend: false, problem: 'Something is missing.' }));

      expect(textOf(element)).not.toContain('Send a test email');
    });

    it('waits until what was typed is saved, because the test uses what is saved', async () => {
      const { element } = await open();

      await type(element, 'Sender name', 'Someone');

      expect(buttonByName(element, 'Send a test email').disabled).toBe(true);
      expect(textOf(element)).toContain('Save your changes first');
    });

    it('says what the mail service said when it failed', async () => {
      sendTest.mockReturnValue(refusal(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'));
      const { element } = await open();

      await press(element, 'Send a test email');

      expect(alerts(element).join(' ')).toContain('The email could not be sent. The mailbox is full.');
      expect(toasts()).toEqual([]);
    });

    it('says the mail is not ready, in words, and looks at the account again', async () => {
      sendTest.mockReturnValue(refusal(422, 'mail.sender_not_configured', 'x'));
      const { element } = await open();
      get.mockClear();

      await press(element, 'Send a test email');

      expect(alerts(element).join(' ')).toContain('Your own mail is not ready.');
      expect(get).toHaveBeenCalledTimes(1);
    });

    it('is working while it waits for the mail service', async () => {
      const answer = new Subject<void>();
      sendTest.mockReturnValue(answer);
      const { element } = await open();

      buttonByName(element, 'Send a test email').click();
      await settle();
      expect(buttonByName(element, 'Send a test email').getAttribute('aria-busy')).toBe('true');
      // A second press while it waits sends nothing more.
      buttonByName(element, 'Send a test email').click();
      expect(sendTest).toHaveBeenCalledTimes(1);

      answer.next();
      answer.complete();
      await settle();
      expect(alerts(element).join(' ')).toContain('A test email was sent');
    });
  });

  describe('for everybody', () => {
    it('has nothing an accessibility check can fault: a server mail, an address to confirm, nothing set up, and a failure', async () => {
      for (const loaded of [account(), unconfirmed(), account({ mode: 'none', organizationMode: 'none', needsPassword: false, canSend: false }), FRESH]) {
        TestBed.resetTestingModule();
        TestBed.configureTestingModule({ providers: [{ provide: MailAccountApi, useValue: { get, save, sendCode, confirm, sendTest } }] });
        const { element, fixture } = await open(loaded);
        await expectNoAxeViolations(element);
        fixture.destroy();
      }
    });

    it('has nothing an accessibility check can fault while it shows what went wrong', async () => {
      save.mockReturnValue(refusal(500, 'server_error', 'Something went wrong on our side.'));
      const { element } = await open();
      await type(element, 'Sender name', 'X');
      await press(element, 'Save');

      await expectNoAxeViolations(element);
    });
  });
});
