import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';

export type MailMethod = 'smtp' | 'microsoft365';

/** The fields a person fills in. */
export interface MailSettings {
  readonly isEnabled: boolean;
  readonly method: MailMethod;
  readonly senderAddress: string | null;
  readonly senderName: string | null;
  readonly host: string | null;
  readonly port: number;
  readonly useTls: boolean;
  readonly username: string | null;
  readonly tenantId: string | null;
  readonly clientId: string | null;
  readonly resetSubject: string;
  readonly resetBody: string;
}

/** What the server holds. It never sends a password or a client secret back, only whether it has one. */
export interface MailConfiguration extends MailSettings {
  readonly hasPassword: boolean;
  readonly hasClientSecret: boolean;
  readonly defaultResetSubject: string;
  readonly defaultResetBody: string;
  readonly version: number | null;
}

export interface MailConfigurationSave extends MailSettings {
  /** Empty keeps the saved one. */
  readonly password: string | null;
  readonly clientSecret: string | null;
  readonly version: number | null;
}

@Injectable({ providedIn: 'root' })
export class MailConfigurationApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${API_PREFIX}/administration/mail-configuration`;

  get(): Observable<MailConfiguration> {
    return this.http.get<MailConfiguration>(this.base);
  }

  save(configuration: MailConfigurationSave): Observable<MailConfiguration> {
    return this.http.put<MailConfiguration>(this.base, configuration);
  }

  sendTest(to: string): Observable<void> {
    return this.http.post<void>(`${this.base}/test`, { to });
  }
}
