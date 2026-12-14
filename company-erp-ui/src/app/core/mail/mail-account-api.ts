import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import type { Observable } from 'rxjs';
import { API_PREFIX } from '../http/api-paths';

/** Where a person sets up their own mail (Settings, Mail): what a screen links to when mail cannot be sent as them. */
export const MAIL_SETTINGS_ROUTE = '/settings/mail';

/**
 * How the system sends mail as a person, which decides what they have to do: `own` (through a mail server they named themselves: they give its name and the
 * password of their mailbox there), `smtp` (the company's mail server: they give the password of their mailbox), `microsoft365` (prove the address is theirs),
 * `pickup` (a test machine: nothing, the mail is kept in a folder) or `none` (the administrator has not set sending up yet).
 */
export type MailMode = 'own' | 'smtp' | 'microsoft365' | 'pickup' | 'none';

/**
 * The signed-in person's own mail, as `GET /api/v1/me/mail-account` describes it. The password is never sent back, only whether there is one.
 * When mail cannot be sent as them, `problem` says what is missing, in words to act on.
 */
export interface MailAccount {
  /** How the system sends as this person now: `own` when they chose a mail server of their own. */
  readonly mode: MailMode;
  /** How the company sends, whatever the person chose (never `own`): what they would have to do if they used the company's way. */
  readonly organizationMode: Exclude<MailMode, 'own'>;
  readonly address: string | null;
  readonly senderName: string | null;
  readonly username: string | null;
  /** The person chose to send through a mail server of their own. */
  readonly ownServer: boolean;
  /** Where it is: kept while they use the company's way, so that choosing it again does not ask for it again. */
  readonly host: string | null;
  readonly port: number;
  /** Whether the connection to it is secure (STARTTLS). */
  readonly useTls: boolean;
  readonly hasPassword: boolean;
  /** The system sends through a mail server: the person gives the password of their mailbox. */
  readonly needsPassword: boolean;
  /** The system sends through Microsoft 365: the person proves the address is theirs with a code. */
  readonly needsConfirmation: boolean;
  readonly isConfirmed: boolean;
  readonly canSend: boolean;
  readonly problem: string | null;
  /** When the last code was sent, and when it stops working. */
  readonly codeSentAt: string | null;
  readonly codeExpiresAt: string | null;
  /** The address and name the person signs in with, to start the form from. */
  readonly suggestedAddress: string | null;
  readonly suggestedName: string | null;
  /** Null until the person has saved once. */
  readonly version: number | null;
}

/**
 * What is saved. An empty or missing `password` keeps the one that is saved, but only while it still goes to the same place (the company's server, or the same
 * server of their own, port, security and user name): otherwise it has to be typed again. A different `address` has to be confirmed again. The server of their
 * own (`host`, `port`, `useTls`) counts only while `ownServer` is on.
 */
export interface SaveMailAccountInput {
  readonly address: string;
  readonly senderName: string | null;
  readonly username: string | null;
  readonly password: string | null;
  readonly version: number | null;
  readonly ownServer: boolean;
  readonly host: string | null;
  readonly port: number;
  readonly useTls: boolean;
}

/**
 * The signed-in person's own mail account (`/api/v1/me/mail-account`): about them and not about a company, so it reads no working context. Both Settings,
 * Mail and the screens that send mail as the person (an enquiry to a supplier) ask it whether mail can be sent.
 */
@Service()
export class MailAccountApi {
  private readonly http = inject(HttpClient);
  private readonly url = `${API_PREFIX}/me/mail-account`;

  get(): Observable<MailAccount> {
    return this.http.get<MailAccount>(this.url);
  }

  save(input: SaveMailAccountInput): Observable<MailAccount> {
    return this.http.put<MailAccount>(this.url, input);
  }

  /** Emails a six-digit code to the person's own address, only where the address has to be proved. At most one a minute. */
  sendCode(): Observable<void> {
    return this.http.post<void>(`${this.url}/code`, null);
  }

  /** The person types the code they were emailed. Answers with the account, now confirmed. */
  confirm(code: string): Observable<MailAccount> {
    return this.http.post<MailAccount>(`${this.url}/confirm`, { code });
  }

  /** Sends a short email from the person's own account to their own address, and waits to hear what the mail service says. */
  sendTest(): Observable<void> {
    return this.http.post<void>(`${this.url}/test`, null);
  }
}
