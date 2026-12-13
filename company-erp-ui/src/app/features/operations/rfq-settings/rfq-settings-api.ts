import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';

/**
 * What the working company has chosen about its RFQs: the role that approves them, and the words of the email that goes to each supplier. `version` is 0
 * while it has never been chosen.
 */
export interface RfqSettings {
  readonly approverRoleId: number | null;
  /** The name the role had when it was chosen. A role that has been switched off or deleted since keeps the choice as it was. */
  readonly approverRoleName: string | null;
  /** The company's own subject and message of the enquiry email, or null while it uses the standard text. */
  readonly enquirySubject: string | null;
  readonly enquiryBody: string | null;
  /** The standard text, which the company's own replaces: both hold `{number}`, and the message `{replyBy}`. */
  readonly defaultEnquirySubject: string;
  readonly defaultEnquiryBody: string;
  readonly version: number;
}

/** A role that can be chosen to approve RFQs: one that is switched on. */
export interface RoleChoice {
  readonly id: number;
  readonly name: string;
}

/**
 * What is saved: the role (or none), the words of the enquiry (null, or blank, is the standard text), and the version the choice was read at. It is all
 * of it at once: a save that leaves the words out puts the standard text back.
 */
export interface SaveRfqSettingsInput {
  readonly approverRoleId: number | null;
  readonly enquirySubject: string | null;
  readonly enquiryBody: string | null;
  readonly version: number;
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
}
