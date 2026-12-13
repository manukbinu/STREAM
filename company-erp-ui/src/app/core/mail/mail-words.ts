import { ApiError } from '../http/api-error';

/**
 * The codes the server answers with when something about a person's own mail did not work, and what is said for each: in words to act on, in the
 * words of the screens, so that they do not change with the server's wording. A code that is not here is said in the server's own words.
 */
const WORDS: Readonly<Record<string, string>> = {
  'mail.code_wrong': 'That code is not right. Check it and try again.',
  'mail.code_expired': 'That code has run out. Ask for a new one.',
  'mail.code_missing': 'No code has been sent to you. Ask for one first.',
  'mail.code_tries': 'Too many wrong codes. Ask for a new one.',
  'mail.code_too_soon': 'A code was sent a moment ago. Wait a minute before asking for another.',
  'mail.sender_not_configured': 'Your own mail is not ready. Open Settings, Mail, then check your address and, where it is asked for, your password or the code.',
  'mail.not_configured': 'The system has no mail service set up yet. Ask an administrator to set it up.',
  'mail.secret_unreadable': 'The saved password can no longer be read. Enter it again in Settings, Mail and save.',
  'mail.confirmation_not_needed': 'Your mail does not need to be confirmed.',
  'mail.already_confirmed': 'Your address is already confirmed.',
  'mail.in_progress': 'This is being sent right now. Wait a moment before you ask again.',
};

/** What is said when somebody changed the record, or the same person did in another window. */
export const STALE_WORDS = 'Your mail settings were changed in another window. They are shown again as they are saved now: check them and save again.';

/** The codes that say the person's own mail is not ready to send as them: the way on is Settings, Mail (or, for `not_configured`, an administrator). */
const SETUP_CODES: readonly string[] = ['mail.sender_not_configured', 'mail.not_configured', 'mail.secret_unreadable'];

/** Whether the failure says that mail cannot be sent as the person yet, which a link to Settings, Mail helps with. */
export function needsMailSetup(error: unknown): boolean {
  return error instanceof ApiError && SETUP_CODES.includes(error.code);
}

/** Whether the failure says that the account was changed since it was read. */
export function isStaleMail(error: unknown): boolean {
  return error instanceof ApiError && (error.code === 'conflict.stale_record' || error.status === 409);
}

/**
 * What to tell a person who was refused something about their mail, from what the server answered. A delivery that failed keeps what the mail service said
 * (the server leaves every address out of it), because that is what tells the person what to put right.
 */
export function mailFailureText(error: unknown): string {
  const failure = ApiError.from(error);
  if (isStaleMail(failure)) {
    return STALE_WORDS;
  }

  if (failure.code === 'mail.delivery_failed') {
    const reason = failure.message.replace(/^The email could not be sent\.\s*/, '').trim();
    return reason === '' ? 'The email could not be sent.' : `The email could not be sent. ${reason}`;
  }

  return WORDS[failure.code] ?? failure.message;
}
