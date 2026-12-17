import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';
import type { DashboardSummary } from './dashboard-models';

/** The dashboard's figures, of the company (and, where a list follows it, the branch) the person works in: the interceptor says which. */
@Service()
export class DashboardApi {
  private readonly http = inject(HttpClient);

  summary(): Observable<DashboardSummary> {
    return this.http.get<DashboardSummary>(`${API_PREFIX}/dashboard/summary`);
  }
}
