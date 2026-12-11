import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';

/** Which Operations lists the working company keeps branch-wise. */
export interface BranchSettings {
  readonly customers: boolean;
  readonly suppliers: boolean;
  readonly paymentSchedules: boolean;
  readonly termsAndConditions: boolean;
  readonly documentTypes: boolean;
  /** 0 while the company has never saved a choice. */
  readonly version: number;
}

@Service()
export class BranchSettingsApi {
  private readonly http = inject(HttpClient);
  private readonly url = `${API_PREFIX}/operations/branch-settings`;

  get(): Observable<BranchSettings> {
    return this.http.get<BranchSettings>(this.url);
  }

  save(settings: BranchSettings): Observable<BranchSettings> {
    return this.http.put<BranchSettings>(this.url, settings);
  }
}
