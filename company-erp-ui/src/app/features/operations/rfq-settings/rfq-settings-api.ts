import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';

/**
 * What the working company has chosen about its RFQs: the role that approves them, the role that approves their cost sheets, the words of the email that goes to
 * each supplier, and the roles that are told when a supplier's quotation arrives. `version` is 0 while it has never been chosen.
 */
export interface RfqSettings {
  readonly approverRoleId: number | null;
  /** The name the role had when it was chosen. A role that has been switched off or deleted since keeps the choice as it was. */
  readonly approverRoleName: string | null;
  /** The role that approves cost sheets (docs/adr/0070), and the name it had when it was chosen. Not there at all from a server that knows no cost sheets. */
  readonly costSheetApproverRoleId?: number | null;
  readonly costSheetApproverRoleName?: string | null;
  /** The company's own subject and message of the enquiry email, or null while it uses the standard text. */
  readonly enquirySubject: string | null;
  readonly enquiryBody: string | null;
  /** The standard text, which the company's own replaces: both hold `{number}`, and the message `{replyBy}`. */
  readonly defaultEnquirySubject: string;
  readonly defaultEnquiryBody: string;
  /** The roles that are told when a supplier's quotation arrives, by the names they had when they were chosen. Empty: nobody is told. */
  readonly quotationRoles: readonly RoleChoice[];
  /** What a proposal to a customer starts with (docs/adr/0071). Not there at all from a server that knows no proposals. */
  readonly proposals?: ProposalSettings;
  readonly version: number;
}

export interface ProposalSettingsInput {
  /** Null: a proposal starts without a VAT line. */
  readonly vatPercent: number | null;
  /** The company's own subject and message, or null while it uses the standard text. */
  readonly subject: string | null;
  readonly body: string | null;
}

export interface ProposalSettings extends ProposalSettingsInput {
  readonly defaultSubject: string;
  readonly defaultBody: string;
}

/** A role that can be chosen, to approve RFQs or to be told of quotations: one that is switched on. */
export interface RoleChoice {
  readonly id: number;
  readonly name: string;
}

/**
 * What is saved: the role (or none), the words of the enquiry (null, or blank, is the standard text), and the version the choice was read at. It is all
 * of it at once: a save that leaves the words out puts the standard text back. Only the role that approves cost sheets, the roles that are told and what a proposal
 * starts with may be left out, and then stay as they are.
 */
export interface SaveRfqSettingsInput {
  readonly approverRoleId: number | null;
  readonly enquirySubject: string | null;
  readonly enquiryBody: string | null;
  /** The role that approves cost sheets. Left out: the one chosen stays. 0: nobody does. */
  readonly costSheetApproverRoleId?: number;
  /** The roles to tell when a supplier's quotation arrives: the whole list. Left out: the ones chosen stay. Empty: nobody is told. */
  readonly quotationRoleIds?: readonly number[];
  /** What a proposal starts with. Left out: it stays. */
  readonly proposals?: ProposalSettingsInput;
  readonly version: number;
}

/**
 * How the reading of the mailbox stands that enquiries go out from and suppliers answer to. The mailbox is the organization's: this is the same in every
 * company.
 */
export interface ReplyMailbox {
  /** False where this installation leaves the reading to another one. */
  readonly isEnabled: boolean;
  /** The mailbox, or null while none is set up. */
  readonly address: string | null;
  readonly isReading: boolean;
  /** When it was last read without trouble. */
  readonly lastReadAt: string | null;
  /** What is wrong, in words to act on. */
  readonly problem: { readonly code: string; readonly message: string } | null;
  readonly problemSince: string | null;
  /** How many mails name an RFQ and could not be put on a quotation, since somebody last said that they had looked. */
  readonly unfiledCount: number;
  readonly lastUnfiledAt: string | null;
}

@Service()
export class RfqSettingsApi {
  private readonly http = inject(HttpClient);
  private readonly url = `${API_PREFIX}/operations/rfq-settings`;

  get(): Observable<RfqSettings> {
    return this.http.get<RfqSettings>(this.url);
  }

  /** The roles that can be chosen: those that are switched on, by name. */
  roles(): Observable<readonly RoleChoice[]> {
    return this.http.get<readonly RoleChoice[]>(`${this.url}/roles`);
  }

  save(input: SaveRfqSettingsInput): Observable<RfqSettings> {
    return this.http.put<RfqSettings>(this.url, input);
  }

  mailbox(): Observable<ReplyMailbox> {
    return this.http.get<ReplyMailbox>(`${this.url}/mailbox`);
  }

  /** Has the mailbox read now, and answers how it stands then. It can take most of a minute; a mailbox with much in it is read on after the answer. */
  checkMailbox(): Observable<ReplyMailbox> {
    return this.http.post<ReplyMailbox>(`${this.url}/mailbox/check`, {});
  }

  /** Says that somebody has looked for the mails that could not be put on a quotation: they are counted from none again. */
  mailboxLooked(): Observable<ReplyMailbox> {
    return this.http.post<ReplyMailbox>(`${this.url}/mailbox/looked`, {});
  }
}
