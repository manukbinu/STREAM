import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { NotificationService } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { ReplyMailboxState } from './reply-mailbox';
import { RfqSettingsApi, type ReplyMailbox } from './rfq-settings-api';

const READ: ReplyMailbox = {
  isEnabled: true,
  address: 'quotes@example.test',
  isReading: false,
  lastReadAt: '2026-12-14T08:15:00Z',
  problem: null,
  problemSince: null,
  unfiledCount: 0,
  lastUnfiledAt: null,
};

const BROKEN: ReplyMailbox = {
  ...READ,
  problem: { code: 'mail.read_refused', message: 'Microsoft 365 did not let the application read the mailbox.' },
  problemSince: '2026-12-14T06:00:00Z',
};

describe('ReplyMailboxState', () => {
  const mailbox = vi.fn<RfqSettingsApi['mailbox']>();
  const checkMailbox = vi.fn<RfqSettingsApi['checkMailbox']>();
  const mailboxLooked = vi.fn<RfqSettingsApi['mailboxLooked']>();
  const notes = { success: vi.fn(), info: vi.fn(), error: vi.fn() };
  let fixture: ComponentFixture<ReplyMailboxState>;

  beforeEach(() => {
    mailbox.mockReset().mockReturnValue(of(READ));
    checkMailbox.mockReset().mockReturnValue(of(READ));
    mailboxLooked.mockReset().mockReturnValue(of(READ));
    Object.values(notes).forEach((note) => note.mockReset());
    TestBed.configureTestingModule({
      providers: [
        { provide: RfqSettingsApi, useValue: { mailbox, checkMailbox, mailboxLooked } },
        { provide: NotificationService, useValue: notes },
      ],
    });
  });

  async function settle() {
    for (let round = 0; round < 4; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
    fixture.detectChanges();
  }

  async function open(state: ReplyMailbox | null = READ, canEdit = true) {
    if (state !== null) {
      mailbox.mockReturnValue(of(state));
    }
    fixture = TestBed.createComponent(ReplyMailboxState);
    fixture.componentRef.setInput('canEdit', canEdit);
    await settle();
    return fixture.nativeElement as HTMLElement;
  }

  const buttons = (element: HTMLElement) => [...element.querySelectorAll('button')].map((button) => textOf(button));

  it('says which mailbox suppliers answer to, and when it was last read', async () => {
    const element = await open();

    expect(textOf(element)).toMatch(/Suppliers answer to quotes@example\.test\. It was last read on 14 Dec 2026, \d\d:15\./);
    expect(element.querySelector('erp-alert')).toBeNull();
    await expectNoAxeViolations(element);
  });

  it('says when it has not been read yet, when it is being read, and when there is none', async () => {
    expect(textOf(await open({ ...READ, lastReadAt: null }))).toContain('Suppliers answer to quotes@example.test. It has not been read yet.');
    expect(textOf(await open({ ...READ, isReading: true }))).toContain('It is being read now.');

    const none = textOf(await open({ ...READ, address: null, lastReadAt: null, problem: { code: 'mail.not_configured', message: 'No mail is set up.' } }));
    expect(none).toContain('No mail is set up. Until it can, answers are not put on a quotation or a proposal by themselves.');
    expect(none).toContain('No mailbox is set up yet.');
    expect(none).not.toContain('It has not been read yet');
  });

  it('says what is wrong, and since when, and still lets it be tried', async () => {
    const element = await open(BROKEN);

    expect(textOf(element)).toContain('The mailbox cannot be read');
    expect(textOf(element)).toContain('Microsoft 365 did not let the application read the mailbox. Until it can, answers are not put on a quotation or a proposal by themselves. It has been so since 14 Dec 2026,');
    expect(buttonByName(element, 'Check now').disabled).toBe(false);
    await expectNoAxeViolations(element);
  });

  it('has it read now, says so while it goes on, and shows how it stands then', async () => {
    const answer = new Subject<ReplyMailbox>();
    checkMailbox.mockReturnValue(answer);
    const element = await open(BROKEN);

    buttonByName(element, 'Check now').click();
    await settle();
    expect(textOf(element)).toContain('It is being read. This can take a minute.');
    // Pressed again it is not asked again.
    buttonByName(element, 'Check now').click();
    expect(checkMailbox).toHaveBeenCalledTimes(1);

    answer.next(READ);
    answer.complete();
    await settle();
    expect(notes.success).toHaveBeenCalledWith('The mailbox has been read.');
    expect(textOf(element)).not.toContain('The mailbox cannot be read');
    expect(textOf(element)).toContain('It was last read on 14 Dec 2026');
  });

  it('praises nothing when it still cannot be read, and says so when much is left to read', async () => {
    checkMailbox.mockReturnValue(of(BROKEN));
    const element = await open();
    buttonByName(element, 'Check now').click();
    await settle();
    expect(notes.success).not.toHaveBeenCalled();
    expect(textOf(element)).toContain('Microsoft 365 did not let the application read the mailbox.');

    checkMailbox.mockReturnValue(of({ ...READ, isReading: true }));
    buttonByName(element, 'Check now').click();
    await settle();
    expect(notes.success).not.toHaveBeenCalled();
    expect(notes.info).toHaveBeenCalledWith('There is much to read. It goes on by itself: look again in a few minutes.');
  });

  it('says why it could not be asked to read', async () => {
    checkMailbox.mockReturnValue(throwError(() => new ApiError(503, 'mail.unavailable', 'The mail service does not answer.')));
    const element = await open();

    buttonByName(element, 'Check now').click();
    await settle();

    expect(notes.error).toHaveBeenCalledWith('The mail service does not answer.');
    expect(buttonByName(element, 'Check now').disabled).toBe(false);
  });

  it('says how many mails need somebody to look, until somebody says they have', async () => {
    const element = await open({ ...READ, unfiledCount: 3, lastUnfiledAt: '2026-12-13T10:00:00Z' });

    expect(textOf(element)).toContain('3 mails need somebody to look');
    expect(textOf(element)).toContain("They may be answers of suppliers or customers, and could not be put on a quotation or a proposal. The last one came on 13 Dec 2026,");
    await expectNoAxeViolations(element);

    buttonByName(element, 'I have looked').click();
    await settle();
    expect(mailboxLooked).toHaveBeenCalledTimes(1);
    expect(textOf(element)).not.toContain('need somebody to look');
  });

  it('counts one as one', async () => {
    const element = await open({ ...READ, unfiledCount: 1, lastUnfiledAt: '2026-12-13T10:00:00Z' });

    expect(textOf(element)).toContain('1 mail needs somebody to look');
    expect(textOf(element)).toContain("It may be an answer of a supplier or a customer, and could not be put on a quotation or a proposal. It came on 13 Dec 2026,");
  });

  it('says that another installation reads it, and has nothing to press', async () => {
    const element = await open({ ...BROKEN, isEnabled: false, unfiledCount: 2 });

    expect(textOf(element)).toContain('The mailbox is not read here');
    expect(textOf(element)).not.toContain('The mailbox cannot be read');
    expect(buttons(element)).toEqual([]);
  });

  it('lets a person who may only look see it all, and press nothing', async () => {
    const element = await open({ ...BROKEN, unfiledCount: 2, lastUnfiledAt: '2026-12-13T10:00:00Z' }, false);

    expect(textOf(element)).toContain('2 mails need somebody to look');
    expect(textOf(element)).toContain('The mailbox cannot be read');
    expect(buttons(element)).toEqual([]);
  });

  it('says when it could not be asked, and asks again', async () => {
    mailbox.mockReturnValueOnce(throwError(() => new ApiError(500, 'internal_error', 'Something went wrong on our side.')));
    const element = await open(null);

    expect(textOf(element)).toContain('How the mailbox stands could not be asked');
    expect(textOf(element)).toContain('Something went wrong on our side.');
    await expectNoAxeViolations(element);

    buttonByName(element, 'Ask again how the mailbox stands').click();
    await settle();
    expect(textOf(element)).toContain('Suppliers answer to quotes@example.test.');
  });
});
