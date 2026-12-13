import { ApiError } from '../http/api-error';
import { STALE_WORDS, isStaleMail, mailFailureText, needsMailSetup } from './mail-words';

const failure = (status: number, code: string, message = 'The server says so.') => new ApiError(status, code, message);

describe('mailFailureText', () => {
  it.each([
    ['mail.code_wrong', 'That code is not right. Check it and try again.'],
    ['mail.code_expired', 'That code has run out. Ask for a new one.'],
    ['mail.code_missing', 'No code has been sent to you. Ask for one first.'],
    ['mail.code_tries', 'Too many wrong codes. Ask for a new one.'],
    ['mail.code_too_soon', 'A code was sent a moment ago. Wait a minute before asking for another.'],
    ['mail.confirmation_not_needed', 'Your mail does not need to be confirmed.'],
    ['mail.already_confirmed', 'Your address is already confirmed.'],
    ['mail.not_configured', 'The system has no mail service set up yet. Ask an administrator to set it up.'],
    ['mail.secret_unreadable', 'The saved password can no longer be read. Enter it again in Settings, Mail and save.'],
    ['mail.in_progress', 'This is being sent right now. Wait a moment before you ask again.'],
  ])('says %s in its own words, not the server\'s', (code, words) => {
    expect(mailFailureText(failure(422, code))).toBe(words);
  });

  it('says that the person\'s own mail is not ready, and where to put it right', () => {
    expect(mailFailureText(failure(422, 'mail.sender_not_configured'))).toContain('Settings, Mail');
  });

  it('keeps what the mail service said when a delivery failed, because that is what tells the person what to put right', () => {
    expect(mailFailureText(failure(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'))).toBe('The email could not be sent. The mailbox is full.');
    expect(mailFailureText(failure(422, 'mail.delivery_failed', 'The email could not be sent.'))).toBe('The email could not be sent.');
  });

  it('says that the settings changed in another window when the record is out of date, whatever the code', () => {
    expect(mailFailureText(failure(409, 'conflict.stale_record'))).toBe(STALE_WORDS);
    expect(mailFailureText(failure(409, 'something.else'))).toBe(STALE_WORDS);
  });

  it('says what the server said about a code it has no words for', () => {
    expect(mailFailureText(failure(422, 'mail.something_new', 'A new thing happened.'))).toBe('A new thing happened.');
  });

  it('copes with something that is not an ApiError', () => {
    expect(mailFailureText(new Error('boom'))).toEqual(expect.any(String));
  });
});

describe('needsMailSetup', () => {
  it.each(['mail.sender_not_configured', 'mail.not_configured', 'mail.secret_unreadable'])('is true for %s', (code) => {
    expect(needsMailSetup(failure(422, code))).toBe(true);
  });

  it('is false for the others, and for what is not an ApiError', () => {
    expect(needsMailSetup(failure(422, 'mail.delivery_failed'))).toBe(false);
    expect(needsMailSetup(failure(422, 'mail.code_wrong'))).toBe(false);
    expect(needsMailSetup(new Error('x'))).toBe(false);
  });
});

describe('isStaleMail', () => {
  it('is true for a conflict, and false for anything else', () => {
    expect(isStaleMail(failure(409, 'conflict.stale_record'))).toBe(true);
    expect(isStaleMail(failure(422, 'mail.code_wrong'))).toBe(false);
    expect(isStaleMail(undefined)).toBe(false);
  });
});
