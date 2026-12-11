import { Service } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import { RecordsApi } from '@erp/core/records';
import { map, type Observable } from 'rxjs';
import type { DocumentTypeChoice, StoredFile, TermsText } from '../record-parts/record-rows';
import type { CustomerDetail, CustomerInput, CustomerSummary } from './customer-models';

export interface ScheduleChoice {
  readonly id: number;
  readonly name: string;
}

/** The customers of the company the person is working in, and the choices their form offers. */
@Service()
export class CustomersApi extends RecordsApi<CustomerSummary, CustomerDetail, CustomerInput> {
  constructor() {
    super('customers', 'operations');
  }

  /** Switching a customer off takes a reason, which is kept with it. */
  deactivateFor(id: number, reason: string): Observable<CustomerDetail> {
    return this.http.post<CustomerDetail>(`${this.base}/${id}/deactivate`, { reason });
  }

  /** The highest customer ID among those the person sees, so that they know which comes next. */
  lastCode(): Observable<string | null> {
    return this.list({ page: 1, pageSize: 1, sortBy: 'code', sortDirection: 'desc' }).pipe(map((page) => page.items[0]?.code ?? null));
  }

  /** Sends a file ahead of the customer's own Save, which then names it by the id this answers with. */
  upload(purpose: 'picture' | 'document', file: File): Observable<StoredFile> {
    const form = new FormData();
    form.append('purpose', purpose);
    form.append('file', file);
    return this.http.post<StoredFile>(`${API_PREFIX}/operations/customer-files`, form);
  }

  pictureUrl(customerId: number): string {
    return `${this.base}/${customerId}/picture`;
  }

  documentFileUrl(customerId: number, documentId: number): string {
    return `${this.base}/${customerId}/documents/${documentId}/file`;
  }

  documentTypes(): Observable<readonly DocumentTypeChoice[]> {
    return this.http.get<readonly DocumentTypeChoice[]>(`${API_PREFIX}/operations/document-types/options`);
  }

  paymentSchedules(): Observable<readonly ScheduleChoice[]> {
    return this.http.get<readonly ScheduleChoice[]>(`${API_PREFIX}/operations/payment-schedules/options`);
  }

  /** The terms that can apply to a customer, with their wording. */
  terms(): Observable<readonly TermsText[]> {
    return this.http.get<readonly TermsText[]>(`${API_PREFIX}/operations/terms-and-conditions/options`, { params: { for: 'customer' } });
  }
}
